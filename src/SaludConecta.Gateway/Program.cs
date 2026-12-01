using System.Globalization;
using System.Security.Authentication;
using System.Text.Json;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SaludConecta.Gateway.Configuration;
using SaludConecta.Gateway.Health;
using SaludConecta.Gateway.Middleware;
using SaludConecta.Gateway.Security;
using Yarp.ReverseProxy.Configuration;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(kestrel =>
{
    kestrel.ConfigureHttpsDefaults(https =>
    {
        https.SslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13;
    });
});

builder.Services.AddProblemDetails();

builder.Services.AddHttpClient(DownstreamClusterHealthCheck.HttpClientName, client =>
{
    client.Timeout = TimeSpan.FromSeconds(2);
});

var healthChecks = builder.Services.AddHealthChecks();
foreach (var clusterId in new[] { "iam", "consent", "integration", "consultation", "alerts" })
{
    var id = clusterId;
    healthChecks.Add(new HealthCheckRegistration(
        name: id,
        factory: sp => new DownstreamClusterHealthCheck(
            id,
            sp.GetRequiredService<IProxyConfigProvider>(),
            sp.GetRequiredService<IHttpClientFactory>(),
            sp.GetRequiredService<ILogger<DownstreamClusterHealthCheck>>()),
        failureStatus: HealthStatus.Degraded,
        tags: ["downstream"]));
}

builder.Services.Configure<AuthOptions>(builder.Configuration.GetSection(AuthOptions.SectionName));
builder.Services.AddHttpClient(JwksKeyProvider.HttpClientName, client =>
{
    client.Timeout = TimeSpan.FromSeconds(5);
});
builder.Services.AddSingleton<JwksKeyProvider>();

builder.Services.Configure<CorsOptions>(builder.Configuration.GetSection(CorsOptions.SectionName));
builder.Services.AddCors();
builder.Services.AddOptions<Microsoft.AspNetCore.Cors.Infrastructure.CorsOptions>()
    .Configure<IOptions<CorsOptions>>((options, corsOptionsAccessor) =>
    {
        var origins = corsOptionsAccessor.Value.AllowedOrigins
            .Where(o => !string.IsNullOrWhiteSpace(o))
            .ToArray();

        options.AddPolicy(CorsOptions.PolicyName, policy =>
        {
            if (origins.Length > 0)
            {
                policy.WithOrigins(origins)
                    .AllowAnyMethod()
                    .AllowAnyHeader()
                    .WithExposedHeaders(
                        CorrelationIdAndSecurityHeadersMiddleware.CorrelationIdHeader,
                        "Retry-After");
            }
        });
    });

builder.Services.Configure<RateLimitingOptions>(builder.Configuration.GetSection(RateLimitingOptions.SectionName));
builder.Services.AddRateLimiter();
builder.Services.AddOptions<Microsoft.AspNetCore.RateLimiting.RateLimiterOptions>()
    .Configure<IOptions<RateLimitingOptions>>((options, rateLimitingAccessor) =>
    {
        var rateLimitingOptions = rateLimitingAccessor.Value;
        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.OnRejected = async (context, cancellationToken) =>
        {
            var retryAfterSeconds = rateLimitingOptions.WindowSeconds;
            if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            {
                retryAfterSeconds = Math.Max(1, (int)Math.Ceiling(retryAfter.TotalSeconds));
            }

            context.HttpContext.Response.Headers.RetryAfter = retryAfterSeconds.ToString(CultureInfo.InvariantCulture);
            context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
            context.HttpContext.Response.ContentType = "application/problem+json";

            var problem = new ProblemDetails
            {
                Type = "https://tools.ietf.org/html/rfc6585#section-4",
                Title = "Too Many Requests",
                Status = StatusCodes.Status429TooManyRequests,
                Detail = "Rate limit exceeded. Please try again later.",
                Instance = context.HttpContext.Request.Path.Value
            };
            problem.Extensions["correlationId"] = context.HttpContext.TraceIdentifier;

            await context.HttpContext.Response.WriteAsJsonAsync(
                problem,
                options: null,
                contentType: "application/problem+json",
                cancellationToken: cancellationToken);
        };

        var window = TimeSpan.FromSeconds(Math.Max(1, rateLimitingOptions.WindowSeconds));

        options.AddPolicy(RateLimitingOptions.LoginPolicyName, httpContext =>
        {
            var clientIp = ResolveClientIp(httpContext);
            return RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: $"login:{clientIp}",
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = Math.Max(1, rateLimitingOptions.LoginPermitLimit),
                    Window = window,
                    QueueLimit = 0,
                    AutoReplenishment = true
                });
        });

        options.AddPolicy(RateLimitingOptions.ApiPolicyName, httpContext =>
        {
            var subject = httpContext.User.FindFirst("sub")?.Value;
            var partitionKey = !string.IsNullOrWhiteSpace(subject)
                ? $"user:{subject}"
                : $"ip:{ResolveClientIp(httpContext)}";

            return RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: partitionKey,
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = Math.Max(1, rateLimitingOptions.ApiPermitLimit),
                    Window = window,
                    QueueLimit = 0,
                    AutoReplenishment = true
                });
        });
    });

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer();

builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<AuthOptions>, JwksKeyProvider>((options, authOptionsAccessor, jwksProvider) =>
    {
        var authOptions = authOptionsAccessor.Value;
        options.MapInboundClaims = false;
        options.RequireHttpsMetadata = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = authOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = authOptions.Audience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            ValidateIssuerSigningKey = true,
            IssuerSigningKeyResolver = jwksProvider.ResolveSigningKeys,
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            NameClaimType = "sub",
            RoleClaimType = "role"
        };

        options.Events = new JwtBearerEvents
        {
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/problem+json";

                var problem = new ProblemDetails
                {
                    Type = "https://tools.ietf.org/html/rfc9110#section-15.5.2",
                    Title = "Unauthorized",
                    Status = StatusCodes.Status401Unauthorized,
                    Detail = "A valid bearer token is required to access this resource.",
                    Instance = context.Request.Path.Value
                };
                problem.Extensions["correlationId"] = context.HttpContext.TraceIdentifier;

                await context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json");
            },
            OnForbidden = async context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                context.Response.ContentType = "application/problem+json";

                var problem = new ProblemDetails
                {
                    Type = "https://tools.ietf.org/html/rfc9110#section-15.5.4",
                    Title = "Forbidden",
                    Status = StatusCodes.Status403Forbidden,
                    Detail = "You do not have permission to access this resource.",
                    Instance = context.Request.Path.Value
                };
                problem.Extensions["correlationId"] = context.HttpContext.TraceIdentifier;

                await context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json");
            }
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("authenticated", policy => policy.RequireAuthenticatedUser());
});

builder.Services
    .AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"));

var app = builder.Build();

app.UseMiddleware<CorrelationIdAndSecurityHeadersMiddleware>();

app.UseExceptionHandler(exceptionApp =>
{
    exceptionApp.Run(async context =>
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        context.Response.ContentType = "application/problem+json";

        var problem = new ProblemDetails
        {
            Type = "https://tools.ietf.org/html/rfc9110#section-15.6.1",
            Title = "Internal Server Error",
            Status = StatusCodes.Status500InternalServerError,
            Detail = "An unexpected error occurred while processing the request.",
            Instance = context.Request.Path.Value
        };
        problem.Extensions["correlationId"] = context.TraceIdentifier;

        await context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json");
    });
});

if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing"))
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseMiddleware<InternalRouteBlockingMiddleware>();
app.UseCors(CorsOptions.PolicyName);
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapHealthChecks("/health", new HealthCheckOptions
{
    ResponseWriter = WriteHealthResponseAsync
}).AllowAnonymous();

app.MapReverseProxy();

app.Run();

static string ResolveClientIp(HttpContext context)
{
    var forwardedFor = context.Request.Headers["X-Forwarded-For"].FirstOrDefault();
    if (!string.IsNullOrWhiteSpace(forwardedFor))
    {
        var firstIp = forwardedFor.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(firstIp))
        {
            return firstIp;
        }
    }

    return context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}

static Task WriteHealthResponseAsync(HttpContext context, HealthReport report)
{
    context.Response.ContentType = "application/json";

    var payload = new
    {
        status = report.Status.ToString(),
        totalDurationMs = Math.Round(report.TotalDuration.TotalMilliseconds, 2),
        checks = report.Entries.ToDictionary(
            e => e.Key,
            e => new
            {
                status = e.Value.Status.ToString(),
                durationMs = Math.Round(e.Value.Duration.TotalMilliseconds, 2)
            })
    };

    return context.Response.WriteAsync(JsonSerializer.Serialize(payload));
}

public partial class Program;
