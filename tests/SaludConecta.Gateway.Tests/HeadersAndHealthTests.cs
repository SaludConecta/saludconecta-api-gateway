using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SaludConecta.Gateway.Tests.Infrastructure;
using Xunit;

namespace SaludConecta.Gateway.Tests;

public class HeadersAndHealthTests : IClassFixture<GatewayTestFixture>
{
    private readonly GatewayTestFixture _fixture;

    public HeadersAndHealthTests(GatewayTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task CorrelationId_IsGeneratedAndForwardedWhenAbsent()
    {
        using var client = _fixture.Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _fixture.JwtFactory.CreateToken());

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.TryGetValues("X-Correlation-Id", out var values));
        var correlationId = Assert.Single(values);
        Assert.True(Guid.TryParse(correlationId, out _));

        var echo = await response.Content.ReadFromJsonAsync<StubEchoResponse>();
        Assert.NotNull(echo);
        Assert.Equal(correlationId, echo.CorrelationId);
    }

    [Fact]
    public async Task CorrelationId_IsPropagatedWhenProvidedByClient()
    {
        const string expectedCorrelationId = "corr-test-12345";
        using var client = _fixture.Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _fixture.JwtFactory.CreateToken());
        request.Headers.Add("X-Correlation-Id", expectedCorrelationId);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.TryGetValues("X-Correlation-Id", out var values));
        Assert.Equal(expectedCorrelationId, Assert.Single(values));

        var echo = await response.Content.ReadFromJsonAsync<StubEchoResponse>();
        Assert.NotNull(echo);
        Assert.Equal(expectedCorrelationId, echo.CorrelationId);
    }

    [Theory]
    [InlineData("GET", "/health", false, HttpStatusCode.OK)]
    [InlineData("GET", "/api/v1/me", false, HttpStatusCode.Unauthorized)]
    [InlineData("GET", "/api/v1/me", true, HttpStatusCode.OK)]
    [InlineData("GET", "/internal/v1/users/11111111-1111-1111-1111-111111111111", true, HttpStatusCode.NotFound)]
    public async Task RobotsTagNoIndex_IsPresentOnAllResponses(
        string method,
        string path,
        bool includeAuth,
        HttpStatusCode expectedStatus)
    {
        using var client = _fixture.Factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (includeAuth)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _fixture.JwtFactory.CreateToken());
        }

        var response = await client.SendAsync(request);

        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.True(response.Headers.TryGetValues("X-Robots-Tag", out var values));
        Assert.Equal("noindex", Assert.Single(values));
    }

    [Fact]
    public async Task HealthEndpoint_ReportsHealthyWhenAllDownstreamsAreHealthy()
    {
        using var client = _fixture.Factory.CreateClient();

        var response = await client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(json);

        Assert.Equal("Healthy", doc.RootElement.GetProperty("status").GetString());
        var checks = doc.RootElement.GetProperty("checks");
        foreach (var cluster in new[] { "iam", "consent", "integration", "consultation", "alerts" })
        {
            Assert.Equal("Healthy", checks.GetProperty(cluster).GetProperty("status").GetString());
        }
    }

    [Fact]
    public async Task HealthEndpoint_ReportsDegradedWhenDownstreamIsUnhealthy()
    {
        _fixture.Alerts.IsHealthy = false;
        try
        {
            using var client = _fixture.Factory.CreateClient();

            var response = await client.GetAsync("/health");

            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var json = await response.Content.ReadAsStringAsync();
            using var doc = JsonDocument.Parse(json);

            Assert.Equal("Degraded", doc.RootElement.GetProperty("status").GetString());
            Assert.Equal("Degraded", doc.RootElement.GetProperty("checks").GetProperty("alerts").GetProperty("status").GetString());
            Assert.Equal("Healthy", doc.RootElement.GetProperty("checks").GetProperty("iam").GetProperty("status").GetString());
        }
        finally
        {
            _fixture.Alerts.IsHealthy = true;
        }
    }
}
