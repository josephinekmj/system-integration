using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using ChannelManagement.Api.Context;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;

namespace UnitTests;

public class GraphQLHttpTests
{
    private const string Key = "OnlyForIsolatedTests-NotARealSecret-123456789";
    private sealed class Factory : WebApplicationFactory<Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting("AuthenticationProviderKey", Key);
            builder.UseSetting("Database:Provider", "InMemory");
            builder.UseSetting("ConnectionStrings:RabbitMq", "host=localhost");
            builder.ConfigureServices(services => services.RemoveAll<IHostedService>());
        }
    }

    private static string Token(string role) => new JwtSecurityTokenHandler().WriteToken(
        new JwtSecurityToken(claims: [new Claim("sub", "test-user"), new Claim("role", role)],
            expires: DateTime.UtcNow.AddMinutes(5), signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(Key)), SecurityAlgorithms.HmacSha256)));

    [Fact]
    public async Task GraphQL_RejectsAnonymousCaller()
    {
        await using var factory = new Factory(); using var client = factory.CreateClient();
        var response = await client.PostAsJsonAsync("/graphql", new { query = "{ channels { id title } }" });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GraphQL_ExecutesTailoredQuery_WithValidToken()
    {
        await using var factory = new Factory(); using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", Token("member"));
        var response = await client.PostAsJsonAsync("/graphql", new { query = "{ channels { id title } }" });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"channels\"", body); Assert.DoesNotContain("\"errors\"", body);
    }

    [Fact]
    public async Task SagaEndpoint_RejectsMember_RequiresAdmin()
    {
        await using var factory = new Factory(); using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", Token("member"));
        var response = await client.PostAsJsonAsync("/api/workspace-deletions", new { SagaId = Guid.NewGuid(), WorkspaceId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
