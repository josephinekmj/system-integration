using System.Net;
using ChannelManagement.Api.Configuration;

namespace UnitTests;

public class VaultSecretsTests
{
    private sealed class Handler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Assert.Equal("/v1/secret/data/channelmanagement", request.RequestUri!.AbsolutePath);
            Assert.Equal("test-token", request.Headers.GetValues("X-Vault-Token").Single());
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }

    [Fact]
    public async Task ReadsKvV2Value()
    {
        using var client = Client(HttpStatusCode.OK, "{\"data\":{\"data\":{\"DefaultConnection\":\"test-connection\"}}}");
        Assert.Equal("test-connection", await VaultSecrets.ReadConnectionStringAsync(client, "test-token"));
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden, "{}")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "{}")]
    [InlineData(HttpStatusCode.OK, "{\"data\":{\"data\":{}}}")]
    [InlineData(HttpStatusCode.OK, "{\"data\":{\"data\":{\"DefaultConnection\":\"\"}}}")]
    public async Task RejectsDeniedSealedOrMissingSecret(HttpStatusCode status, string body)
    {
        using var client = Client(status, body);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            () => VaultSecrets.ReadConnectionStringAsync(client, "test-token"));
        Assert.DoesNotContain("test-token", error.Message);
    }

    [Fact]
    public async Task RejectsMissingToken()
    {
        using var client = Client(HttpStatusCode.OK, "{}");
        await Assert.ThrowsAsync<InvalidOperationException>(() => VaultSecrets.ReadConnectionStringAsync(client, ""));
    }

    private static HttpClient Client(HttpStatusCode status, string body) =>
        new(new Handler(status, body)) { BaseAddress = new Uri("http://vault:8200") };
}
