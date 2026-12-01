using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using SaludConecta.Gateway.Tests.Infrastructure;
using Xunit;

namespace SaludConecta.Gateway.Tests;

public class JwtAuthenticationTests : IClassFixture<GatewayTestFixture>
{
    private readonly GatewayTestFixture _fixture;

    public JwtAuthenticationTests(GatewayTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Theory]
    [InlineData("GET", "/api/v1/me")]
    [InlineData("GET", "/api/v1/me/consents")]
    [InlineData("GET", "/api/v1/patients/search?documentType=DNI&documentNumber=70000001")]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/summary")]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/alerts")]
    [InlineData("POST", "/api/v1/integration-runs")]
    [InlineData("DELETE", "/api/v1/sessions/current")]
    public async Task ProtectedRoutes_WithoutToken_Return401ProblemDetails(string method, string path)
    {
        using var client = _fixture.Factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(401, problem.Status);
        Assert.Equal("Unauthorized", problem.Title);
        Assert.True(problem.Extensions.ContainsKey("correlationId"));
    }

    [Fact]
    public async Task ProtectedRoute_WithMalformedToken_Returns401()
    {
        using var client = _fixture.Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "not-a-valid-jwt");

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task ProtectedRoute_WithExpiredToken_Returns401()
    {
        var expiredToken = _fixture.JwtFactory.CreateToken(
            notBeforeUtc: DateTime.UtcNow.AddMinutes(-20),
            expiresUtc: DateTime.UtcNow.AddMinutes(-10));

        using var client = _fixture.Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", expiredToken);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ProtectedRoute_WithWrongIssuer_Returns401()
    {
        var token = _fixture.JwtFactory.CreateToken(issuer: "other-issuer");

        using var client = _fixture.Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ProtectedRoute_WithWrongAudience_Returns401()
    {
        var token = _fixture.JwtFactory.CreateToken(audience: "other-audience");

        using var client = _fixture.Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ProtectedRoute_WithUnknownSigningKey_Returns401()
    {
        using var rogueFactory = new TestJwtTokenFactory(keyId: "rogue-key");
        var rogueToken = rogueFactory.CreateToken();

        using var client = _fixture.Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", rogueToken);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ProtectedRoute_WithValidJwt_Succeeds()
    {
        var validToken = _fixture.JwtFactory.CreateToken(role: "PATIENT");

        using var client = _fixture.Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/me");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", validToken);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var echo = await response.Content.ReadFromJsonAsync<StubEchoResponse>();
        Assert.NotNull(echo);
        Assert.Equal("iam", echo.Service);
    }
}
