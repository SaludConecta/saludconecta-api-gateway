namespace SaludConecta.Gateway.Middleware;

public sealed class CorrelationIdAndSecurityHeadersMiddleware
{
    public const string CorrelationIdHeader = "X-Correlation-Id";
    public const string RobotsTagHeader = "X-Robots-Tag";
    public const string RobotsTagValue = "noindex";

    private readonly RequestDelegate _next;
    private readonly ILogger<CorrelationIdAndSecurityHeadersMiddleware> _logger;

    public CorrelationIdAndSecurityHeadersMiddleware(
        RequestDelegate next,
        ILogger<CorrelationIdAndSecurityHeadersMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = ResolveOrCreateCorrelationId(context.Request.Headers);

        context.TraceIdentifier = correlationId;
        context.Request.Headers[CorrelationIdHeader] = correlationId;

        context.Response.OnStarting(() =>
        {
            context.Response.Headers[CorrelationIdHeader] = correlationId;
            context.Response.Headers[RobotsTagHeader] = RobotsTagValue;
            return Task.CompletedTask;
        });

        using (_logger.BeginScope(new Dictionary<string, object>
        {
            ["correlationId"] = correlationId
        }))
        {
            await _next(context);
        }
    }

    private static string ResolveOrCreateCorrelationId(IHeaderDictionary headers)
    {
        var incoming = headers[CorrelationIdHeader].FirstOrDefault()?.Trim();
        if (!string.IsNullOrWhiteSpace(incoming)
            && incoming.Length <= 128
            && incoming.All(c => c >= 0x21 && c <= 0x7E))
        {
            return incoming;
        }

        return Guid.NewGuid().ToString("D");
    }
}
