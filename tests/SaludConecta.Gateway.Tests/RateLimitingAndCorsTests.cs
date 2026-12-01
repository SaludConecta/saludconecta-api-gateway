using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using SaludConecta.Gateway.Tests.Infrastructure;
using Xunit;

namespace SaludConecta.Gateway.Tests;

public class RateLimitingAndCorsTests : IClassFixture<GatewayTestFixture>
{
    private readonly GatewayTestFixture _fixture;

    public RateLimitingAndCorsTests(GatewayTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task LoginEndpoint_Enforces10RequestsPerMinutePerIp()
    {
        using var factory = _fixture.CreateFactory();
        using var client = factory.CreateClient();

        for (var i = 0; i < 10; i++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "/api/v1/sessions");
            req.Headers.Add("X-Forwarded-For", "203.0.113.10");
            var res = await client.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        }

        using var blockedReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/sessions");
        blockedReq.Headers.Add("X-Forwarded-For", "203.0.113.10");
        var blockedRes = await client.SendAsync(blockedReq);

        Assert.Equal(HttpStatusCode.TooManyRequests, blockedRes.StatusCode);
        Assert.Equal("application/problem+json", blockedRes.Content.Headers.ContentType?.MediaType);
        Assert.True(blockedRes.Headers.Contains("Retry-After"));

        var problem = await blockedRes.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(429, problem.Status);
        Assert.True(problem.Extensions.ContainsKey("correlationId"));

        // Different IP is not affected
        using var otherIpReq = new HttpRequestMessage(HttpMethod.Post, "/api/v1/sessions");
        otherIpReq.Headers.Add("X-Forwarded-For", "203.0.113.11");
        var otherIpRes = await client.SendAsync(otherIpReq);
        Assert.Equal(HttpStatusCode.OK, otherIpRes.StatusCode);
    }

    [Fact]
    public async Task AuthenticatedEndpoints_RateLimitIsPartitionedByUser()
    {
        using var factory = _fixture.CreateFactory(new Dictionary<string, string?>
        {
            ["RateLimiting:ApiPermitLimit"] = "3",
            ["RateLimiting:WindowSeconds"] = "60"
        });
        using var client = factory.CreateClient();

        var tokenUserA = _fixture.JwtFactory.CreateToken(subject: "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var tokenUserB = _fixture.JwtFactory.CreateToken(subject: "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

        for (var i = 0; i < 3; i++)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenUserA);
            var res = await client.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
        }

        using var blockedA = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        blockedA.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenUserA);
        var blockedRes = await client.SendAsync(blockedA);
        Assert.Equal(HttpStatusCode.TooManyRequests, blockedRes.StatusCode);

        // User B from same IP still has their own quota
        using var reqB = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        reqB.Headers.Authorization = new AuthenticationHeaderValue("Bearer", tokenUserB);
        var resB = await client.SendAsync(reqB);
        Assert.Equal(HttpStatusCode.OK, resB.StatusCode);
    }

    [Fact]
    public async Task Cors_AllowsConfiguredWebPortalOrigin()
    {
        using var factory = _fixture.CreateFactory(new Dictionary<string, string?>
        {
            ["Cors:AllowedOrigins:0"] = "http://localhost:4200"
        });
        using var client = factory.CreateClient();

        using var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/v1/sessions");
        preflight.Headers.Add("Origin", "http://localhost:4200");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        preflight.Headers.Add("Access-Control-Request-Headers", "Authorization, Content-Type");

        var response = await client.SendAsync(preflight);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(response.Headers.TryGetValues("Access-Control-Allow-Origin", out var origins));
        Assert.Contains("http://localhost:4200", origins);
    }

    [Fact]
    public async Task Cors_RejectsDisallowedOrigin()
    {
        using var factory = _fixture.CreateFactory(new Dictionary<string, string?>
        {
            ["Cors:AllowedOrigins:0"] = "http://localhost:4200"
        });
        using var client = factory.CreateClient();

        using var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/v1/sessions");
        preflight.Headers.Add("Origin", "https://evil.example.com");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");

        var response = await client.SendAsync(preflight);

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }
}
