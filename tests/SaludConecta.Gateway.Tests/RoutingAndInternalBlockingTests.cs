using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using SaludConecta.Gateway.Tests.Infrastructure;
using Xunit;

namespace SaludConecta.Gateway.Tests;

public class RoutingAndInternalBlockingTests : IClassFixture<GatewayTestFixture>
{
    private readonly GatewayTestFixture _fixture;

    public RoutingAndInternalBlockingTests(GatewayTestFixture fixture)
    {
        _fixture = fixture;
    }

    [Theory]
    // Public IAM routes
    [InlineData("POST", "/api/v1/patient-accounts", "iam", false)]
    [InlineData("POST", "/api/v1/sessions", "iam", false)]
    [InlineData("POST", "/api/v1/sessions/refresh", "iam", false)]
    // Authenticated IAM routes
    [InlineData("DELETE", "/api/v1/sessions/current", "iam", true)]
    [InlineData("GET", "/api/v1/me", "iam", true)]
    [InlineData("PATCH", "/api/v1/me/contact", "iam", true)]
    [InlineData("POST", "/api/v1/professional-accounts", "iam", true)]
    [InlineData("GET", "/api/v1/professional-accounts", "iam", true)]
    [InlineData("GET", "/api/v1/professional-accounts/11111111-1111-1111-1111-111111111111", "iam", true)]
    [InlineData("PATCH", "/api/v1/professional-accounts/11111111-1111-1111-1111-111111111111/deactivation", "iam", true)]
    [InlineData("GET", "/api/v1/establishments", "iam", true)]
    // Consent routes
    [InlineData("POST", "/api/v1/access-requests", "consent", true)]
    [InlineData("GET", "/api/v1/access-requests", "consent", true)]
    [InlineData("GET", "/api/v1/access-requests/22222222-2222-2222-2222-222222222222", "consent", true)]
    [InlineData("POST", "/api/v1/access-requests/22222222-2222-2222-2222-222222222222/grant", "consent", true)]
    [InlineData("POST", "/api/v1/access-requests/22222222-2222-2222-2222-222222222222/deny", "consent", true)]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/authorization-status", "consent", true)]
    [InlineData("GET", "/api/v1/me/access-requests", "consent", true)]
    [InlineData("GET", "/api/v1/me/consents", "consent", true)]
    [InlineData("GET", "/api/v1/me/consents/44444444-4444-4444-4444-444444444444", "consent", true)]
    [InlineData("GET", "/api/v1/me/consents/44444444-4444-4444-4444-444444444444/history", "consent", true)]
    [InlineData("POST", "/api/v1/consents/44444444-4444-4444-4444-444444444444/revoke", "consent", true)]
    [InlineData("POST", "/api/v1/emergency-accesses", "consent", true)]
    [InlineData("GET", "/api/v1/emergency-accesses", "consent", true)]
    [InlineData("POST", "/api/v1/emergency-accesses/55555555-5555-5555-5555-555555555555/review", "consent", true)]
    [InlineData("GET", "/api/v1/me/access-records", "consent", true)]
    [InlineData("GET", "/api/v1/me/access-records/66666666-6666-6666-6666-666666666666", "consent", true)]
    [InlineData("POST", "/api/v1/me/access-records/66666666-6666-6666-6666-666666666666/verify", "consent", true)]
    [InlineData("POST", "/api/v1/me/consent-events/77777777-7777-7777-7777-777777777777/verify", "consent", true)]
    [InlineData("GET", "/api/v1/notifications", "consent", true)]
    [InlineData("GET", "/api/v1/notifications/unread-count", "consent", true)]
    [InlineData("POST", "/api/v1/notifications/88888888-8888-8888-8888-888888888888/read", "consent", true)]
    [InlineData("PUT", "/api/v1/me/devices/fcm-token-123", "consent", true)]
    [InlineData("DELETE", "/api/v1/me/devices/fcm-token-123", "consent", true)]
    // Integration routes
    [InlineData("POST", "/api/v1/integration-runs", "integration", true)]
    [InlineData("GET", "/api/v1/integration-runs/99999999-9999-9999-9999-999999999999", "integration", true)]
    [InlineData("GET", "/api/v1/integration-runs/99999999-9999-9999-9999-999999999999/sources", "integration", true)]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/integration-status", "integration", true)]
    // Consultation routes
    [InlineData("GET", "/api/v1/patients/search?documentType=DNI&documentNumber=70000001", "consultation", true)]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/summary", "consultation", true)]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/history", "consultation", true)]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/observations", "consultation", true)]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/observations/series?code=4548-4", "consultation", true)]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/documents", "consultation", true)]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/documents/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa", "consultation", true)]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/documents/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/content", "consultation", true)]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/references", "consultation", true)]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/references/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb", "consultation", true)]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/references/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb/counter-reference", "consultation", true)]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/clinical-records/cccccccc-cccc-cccc-cccc-cccccccccccc/provenance", "consultation", true)]
    [InlineData("POST", "/api/v1/clinical-assistant/questions", "consultation", true)]
    [InlineData("GET", "/api/v1/glossary", "consultation", true)]
    // Alerts routes
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/alerts", "alerts", true)]
    [InlineData("GET", "/api/v1/alerts/dddddddd-dddd-dddd-dddd-dddddddddddd", "alerts", true)]
    [InlineData("GET", "/api/v1/alerts/dddddddd-dddd-dddd-dddd-dddddddddddd/evidence", "alerts", true)]
    [InlineData("POST", "/api/v1/alerts/dddddddd-dddd-dddd-dddd-dddddddddddd/reviews", "alerts", true)]
    [InlineData("GET", "/api/v1/alerts/dddddddd-dddd-dddd-dddd-dddddddddddd/reviews", "alerts", true)]
    public async Task Routes_ForwardToExpectedDownstreamCluster(
        string method,
        string pathAndQuery,
        string expectedService,
        bool requiresAuth)
    {
        using var client = _fixture.Factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), pathAndQuery);

        if (requiresAuth)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _fixture.JwtFactory.CreateToken());
        }

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var echo = await response.Content.ReadFromJsonAsync<StubEchoResponse>();
        Assert.NotNull(echo);
        Assert.Equal(expectedService, echo.Service);
        Assert.Equal(method, echo.Method);
        Assert.Equal(pathAndQuery.Split('?')[0], echo.Path);
    }

    [Fact]
    public async Task JwksEndpoint_ForwardsToIamWithoutAuth()
    {
        using var client = _fixture.Factory.CreateClient();

        var response = await client.GetAsync("/.well-known/jwks.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var content = await response.Content.ReadAsStringAsync();
        Assert.Contains("\"keys\"", content);
    }

    [Theory]
    [InlineData("GET", "/internal")]
    [InlineData("GET", "/internal/v1/users/11111111-1111-1111-1111-111111111111")]
    [InlineData("POST", "/internal/v1/authorizations/check")]
    [InlineData("POST", "/internal/v1/access-records")]
    [InlineData("POST", "/internal/v1/service-tokens")]
    [InlineData("GET", "/INTERNAL/v1/patient-accounts")]
    public async Task InternalRoutes_AreBlockedWith404ProblemDetails(string method, string path)
    {
        using var client = _fixture.Factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _fixture.JwtFactory.CreateToken());

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(404, problem.Status);
        Assert.Equal("Not Found", problem.Title);
    }
}
