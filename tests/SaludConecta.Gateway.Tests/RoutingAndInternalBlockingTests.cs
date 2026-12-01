using System.Net;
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
    // IAM routes
    [InlineData("GET", "/.well-known/jwks.json", "iam")]
    [InlineData("POST", "/api/v1/patient-accounts", "iam")]
    [InlineData("POST", "/api/v1/sessions", "iam")]
    [InlineData("POST", "/api/v1/sessions/refresh", "iam")]
    [InlineData("DELETE", "/api/v1/sessions/current", "iam")]
    [InlineData("GET", "/api/v1/me", "iam")]
    [InlineData("PATCH", "/api/v1/me/contact", "iam")]
    [InlineData("POST", "/api/v1/professional-accounts", "iam")]
    [InlineData("GET", "/api/v1/professional-accounts", "iam")]
    [InlineData("GET", "/api/v1/professional-accounts/11111111-1111-1111-1111-111111111111", "iam")]
    [InlineData("PATCH", "/api/v1/professional-accounts/11111111-1111-1111-1111-111111111111/deactivation", "iam")]
    [InlineData("GET", "/api/v1/establishments", "iam")]
    // Consent routes
    [InlineData("POST", "/api/v1/access-requests", "consent")]
    [InlineData("GET", "/api/v1/access-requests", "consent")]
    [InlineData("GET", "/api/v1/access-requests/22222222-2222-2222-2222-222222222222", "consent")]
    [InlineData("POST", "/api/v1/access-requests/22222222-2222-2222-2222-222222222222/grant", "consent")]
    [InlineData("POST", "/api/v1/access-requests/22222222-2222-2222-2222-222222222222/deny", "consent")]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/authorization-status", "consent")]
    [InlineData("GET", "/api/v1/me/access-requests", "consent")]
    [InlineData("GET", "/api/v1/me/consents", "consent")]
    [InlineData("GET", "/api/v1/me/consents/44444444-4444-4444-4444-444444444444", "consent")]
    [InlineData("GET", "/api/v1/me/consents/44444444-4444-4444-4444-444444444444/history", "consent")]
    [InlineData("POST", "/api/v1/consents/44444444-4444-4444-4444-444444444444/revoke", "consent")]
    [InlineData("POST", "/api/v1/emergency-accesses", "consent")]
    [InlineData("GET", "/api/v1/emergency-accesses", "consent")]
    [InlineData("POST", "/api/v1/emergency-accesses/55555555-5555-5555-5555-555555555555/review", "consent")]
    [InlineData("GET", "/api/v1/me/access-records", "consent")]
    [InlineData("GET", "/api/v1/me/access-records/66666666-6666-6666-6666-666666666666", "consent")]
    [InlineData("POST", "/api/v1/me/access-records/66666666-6666-6666-6666-666666666666/verify", "consent")]
    [InlineData("POST", "/api/v1/me/consent-events/77777777-7777-7777-7777-777777777777/verify", "consent")]
    [InlineData("GET", "/api/v1/notifications", "consent")]
    [InlineData("GET", "/api/v1/notifications/unread-count", "consent")]
    [InlineData("POST", "/api/v1/notifications/88888888-8888-8888-8888-888888888888/read", "consent")]
    [InlineData("PUT", "/api/v1/me/devices/fcm-token-123", "consent")]
    [InlineData("DELETE", "/api/v1/me/devices/fcm-token-123", "consent")]
    // Integration routes
    [InlineData("POST", "/api/v1/integration-runs", "integration")]
    [InlineData("GET", "/api/v1/integration-runs/99999999-9999-9999-9999-999999999999", "integration")]
    [InlineData("GET", "/api/v1/integration-runs/99999999-9999-9999-9999-999999999999/sources", "integration")]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/integration-status", "integration")]
    // Consultation routes
    [InlineData("GET", "/api/v1/patients/search?documentType=DNI&documentNumber=70000001", "consultation")]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/summary", "consultation")]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/history", "consultation")]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/observations", "consultation")]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/observations/series?code=4548-4", "consultation")]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/documents", "consultation")]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/documents/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa", "consultation")]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/documents/aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa/content", "consultation")]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/references", "consultation")]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/references/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb", "consultation")]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/references/bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb/counter-reference", "consultation")]
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/clinical-records/cccccccc-cccc-cccc-cccc-cccccccccccc/provenance", "consultation")]
    [InlineData("POST", "/api/v1/clinical-assistant/questions", "consultation")]
    [InlineData("GET", "/api/v1/glossary", "consultation")]
    // Alerts routes
    [InlineData("GET", "/api/v1/patients/33333333-3333-3333-3333-333333333333/alerts", "alerts")]
    [InlineData("GET", "/api/v1/alerts/dddddddd-dddd-dddd-dddd-dddddddddddd", "alerts")]
    [InlineData("GET", "/api/v1/alerts/dddddddd-dddd-dddd-dddd-dddddddddddd/evidence", "alerts")]
    [InlineData("POST", "/api/v1/alerts/dddddddd-dddd-dddd-dddd-dddddddddddd/reviews", "alerts")]
    [InlineData("GET", "/api/v1/alerts/dddddddd-dddd-dddd-dddd-dddddddddddd/reviews", "alerts")]
    public async Task PublicRoutes_ForwardToExpectedDownstreamCluster(
        string method,
        string pathAndQuery,
        string expectedService)
    {
        using var client = _fixture.Factory.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), pathAndQuery);

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var echo = await response.Content.ReadFromJsonAsync<StubEchoResponse>();
        Assert.NotNull(echo);
        Assert.Equal(expectedService, echo.Service);
        Assert.Equal(method, echo.Method);
        Assert.Equal(pathAndQuery.Split('?')[0], echo.Path);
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

        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);

        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>();
        Assert.NotNull(problem);
        Assert.Equal(404, problem.Status);
        Assert.Equal("Not Found", problem.Title);
    }
}
