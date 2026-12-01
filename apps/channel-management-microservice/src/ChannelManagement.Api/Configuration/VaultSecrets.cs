using System.Net;
using System.Text.Json;

namespace ChannelManagement.Api.Configuration;

public static class VaultSecrets
{
    public static async Task<string> ReadConnectionStringAsync(HttpClient client, string token,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token))
            throw new InvalidOperationException("VAULT_TOKEN is required when Vault is enabled.");
        using var request = new HttpRequestMessage(HttpMethod.Get, "v1/secret/data/channelmanagement");
        request.Headers.Add("X-Vault-Token", token);
        using var response = await client.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Forbidden)
            throw new InvalidOperationException("Vault denied access: check token, TTL and policy.");
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"Vault unavailable (HTTP {(int)response.StatusCode}). Check seal status.");
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        if (!document.RootElement.TryGetProperty("data", out var outer) ||
            !outer.TryGetProperty("data", out var data) ||
            !data.TryGetProperty("DefaultConnection", out var value) ||
            value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
            throw new InvalidOperationException("Vault secret DefaultConnection is missing or empty.");
        return value.GetString()!;
    }
}
