using ChannelManagement.Api.Configuration;
using ChannelManagement.Api.Sagas;
using ChannelManagement.Api.GraphQL;
//Libraries
using Microsoft.AspNetCore.Authentication.JwtBearer;
using ChannelManagement.Api.Services;
using Microsoft.IdentityModel.Tokens;
using ChannelManagement.Api.Context;
using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Resources;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using System.Text;

//References
using ChannelManagement.Api.Messaging.Requests;
using ChannelManagement.Api.Messaging;


var builder = WebApplication.CreateBuilder(args);

// One line per log message, written to the container's stdout.
builder.Logging.AddSimpleConsole(options => options.SingleLine = true);

// A configured Vault is authoritative: failure stops startup, with no secret fallback.
if (builder.Configuration.GetValue<bool>("Vault:Enabled"))
{
    using var vault = new HttpClient
    {
        BaseAddress = new Uri(builder.Configuration["VAULT_ADDR"] ?? "http://localhost:8200"),
        Timeout = TimeSpan.FromSeconds(5)
    };
    var connection = await VaultSecrets.ReadConnectionStringAsync(vault,
        builder.Configuration["VAULT_TOKEN"] ?? "");
    builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["ConnectionStrings:DefaultConnection"] = connection
    });
}

// Add services to the container.
builder.Services.AddDbContext<ChannelDbContext>(options =>
{
    if (builder.Configuration["Database:Provider"] == "InMemory")
    {
        options.UseInMemoryDatabase("BizcordChannels");
    }
    else
    {
        options.UseSqlServer(
            builder.Configuration.GetConnectionString("DefaultConnection"),
            sql =>
            {
                sql.EnableRetryOnFailure(
                    maxRetryCount: 5,
                    maxRetryDelay: TimeSpan.FromSeconds(10),
                    errorNumbersToAdd: null);

                sql.CommandTimeout(5);
            });
    }
});

builder.Services.AddScoped<ChannelService>();
builder.Services.AddScoped<ISagaStateRepository, WorkspaceDeletionStateRepository>();
builder.Services.AddScoped<WorkspaceDeletionSagaOrchestrator>();
builder.Services.AddScoped<ArchiveChannelsHandler>();
builder.Services.AddHostedService<WorkspaceDeletionWorker>();
builder.Services.AddGraphQLServer().AddQueryType<ChannelQuery>();

//Authentication (JWT, same validation as the API gateway)_______________________________
// Tokens are issued by the gateway and signed with a shared key. The service validates
// them itself, so requests that bypass the gateway (direct calls on the service port)
// are rejected too.
var signingKey = builder.Configuration["AuthenticationProviderKey"]
    ?? throw new InvalidOperationException("AuthenticationProviderKey is required.");

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;                   // keep "sub" and "role" claim names as-is
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = false,                         // gateway tokens have no issuer...
            ValidateAudience = false,                       // ...and no audience
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
            NameClaimType = "sub",
            RoleClaimType = "role",
            ClockSkew = TimeSpan.Zero                       // must match the gateway
        };
    });
builder.Services.AddAuthorization();
//_______________________________________________________________________________________

builder.Services.AddSwaggerGen();
builder.Services.AddControllers();
builder.Services.AddHealthChecks();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddHostedService<ChannelQueryResponder>();

//RabbitMQ_______________________________________________________________________________
var rabbitMq = builder.Configuration.GetConnectionString("RabbitMq")
    ?? throw new InvalidOperationException("Missing ConnectionStrings:RabbitMq");

builder.Services.AddMessageClient(rabbitMq);
//_______________________________________________________________________________________


var serviceName = builder.Configuration["OpenTelemetry:ServiceName"]
    ?? "Bizcord.ChannelManagementService";

builder.Services.AddOpenTelemetry()
    .ConfigureResource(resource => resource.AddService(serviceName))
    .WithTracing(tracing => tracing
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddOtlpExporter())
    .WithMetrics(metrics => metrics
        .AddAspNetCoreInstrumentation()
        .AddHttpClientInstrumentation()
        .AddRuntimeInstrumentation()
        .AddPrometheusExporter());

var app = builder.Build();

app.MapPrometheusScrapingEndpoint("/metrics");
app.MapHealthChecks("/health");

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGraphQL("/graphql").RequireAuthorization();

app.Run();

public partial class Program { }
