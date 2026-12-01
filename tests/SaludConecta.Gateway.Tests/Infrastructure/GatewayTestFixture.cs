using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace SaludConecta.Gateway.Tests.Infrastructure;

public sealed class GatewayTestFixture : IAsyncLifetime
{
    public TestJwtTokenFactory JwtFactory { get; } = new();
    public StubDownstreamServer Iam { get; private set; } = null!;
    public StubDownstreamServer Consent { get; private set; } = null!;
    public StubDownstreamServer Integration { get; private set; } = null!;
    public StubDownstreamServer Consultation { get; private set; } = null!;
    public StubDownstreamServer Alerts { get; private set; } = null!;

    public WebApplicationFactory<Program> Factory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        Iam = await StubDownstreamServer.StartAsync("iam");
        Iam.CustomHandler = async context =>
        {
            if (context.Request.Path.Equals("/.well-known/jwks.json", StringComparison.OrdinalIgnoreCase)
                && HttpMethods.IsGet(context.Request.Method))
            {
                context.Response.StatusCode = StatusCodes.Status200OK;
                context.Response.ContentType = "application/json";
                await context.Response.WriteAsync(JwtFactory.GetJwksJson());
                return true;
            }

            return false;
        };

        Consent = await StubDownstreamServer.StartAsync("consent");
        Integration = await StubDownstreamServer.StartAsync("integration");
        Consultation = await StubDownstreamServer.StartAsync("consultation");
        Alerts = await StubDownstreamServer.StartAsync("alerts");

        Factory = CreateFactory();
    }

    public WebApplicationFactory<Program> CreateFactory(IDictionary<string, string?>? extraConfig = null)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureAppConfiguration((_, config) =>
            {
                var overrides = new Dictionary<string, string?>
                {
                    ["Auth:Issuer"] = TestJwtTokenFactory.DefaultIssuer,
                    ["Auth:Audience"] = TestJwtTokenFactory.DefaultAudience,
                    ["Auth:JwksUrl"] = $"{Iam.BaseAddress}/.well-known/jwks.json",
                    ["ReverseProxy:Clusters:iam:Destinations:d1:Address"] = Iam.BaseAddress,
                    ["ReverseProxy:Clusters:consent:Destinations:d1:Address"] = Consent.BaseAddress,
                    ["ReverseProxy:Clusters:integration:Destinations:d1:Address"] = Integration.BaseAddress,
                    ["ReverseProxy:Clusters:consultation:Destinations:d1:Address"] = Consultation.BaseAddress,
                    ["ReverseProxy:Clusters:alerts:Destinations:d1:Address"] = Alerts.BaseAddress
                };

                if (extraConfig is not null)
                {
                    foreach (var kvp in extraConfig)
                    {
                        overrides[kvp.Key] = kvp.Value;
                    }
                }

                config.AddInMemoryCollection(overrides);
            });
        });
    }

    public async Task DisposeAsync()
    {
        if (Factory is not null)
        {
            await Factory.DisposeAsync();
        }

        await Iam.DisposeAsync();
        await Consent.DisposeAsync();
        await Integration.DisposeAsync();
        await Consultation.DisposeAsync();
        await Alerts.DisposeAsync();
        JwtFactory.Dispose();
    }
}
