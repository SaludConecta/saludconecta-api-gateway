using Microsoft.AspNetCore.Mvc;

namespace SaludConecta.Gateway.Middleware;

public sealed class InternalRouteBlockingMiddleware
{
    private static readonly PathString InternalPrefix = new("/internal");

    private readonly RequestDelegate _next;
    private readonly ILogger<InternalRouteBlockingMiddleware> _logger;

    public InternalRouteBlockingMiddleware(
        RequestDelegate next,
        ILogger<InternalRouteBlockingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments(InternalPrefix, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogWarning(
                "Blocked external access to internal path {Method} {Path}",
                context.Request.Method,
                context.Request.Path.Value);

            context.Response.StatusCode = StatusCodes.Status404NotFound;
            context.Response.ContentType = "application/problem+json";

            var problem = new ProblemDetails
            {
                Type = "https://tools.ietf.org/html/rfc9110#section-15.5.5",
                Title = "Not Found",
                Status = StatusCodes.Status404NotFound,
                Detail = "The requested resource was not found.",
                Instance = context.Request.Path.Value
            };
            problem.Extensions["correlationId"] = context.TraceIdentifier;

            await context.Response.WriteAsJsonAsync(problem, options: null, contentType: "application/problem+json");
            return;
        }

        await _next(context);
    }
}
