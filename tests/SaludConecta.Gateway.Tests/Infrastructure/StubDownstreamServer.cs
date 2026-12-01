using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace SaludConecta.Gateway.Tests.Infrastructure;

public sealed class StubDownstreamServer : IAsyncDisposable
{
    private readonly WebApplication _app;

    public string ServiceName { get; }
    public string BaseAddress { get; }
    public Func<HttpContext, Task<bool>>? CustomHandler { get; set; }
    public bool IsHealthy { get; set; } = true;

    private StubDownstreamServer(string serviceName, WebApplication app, string baseAddress)
    {
        ServiceName = serviceName;
        _app = app;
        BaseAddress = baseAddress;
    }

    public static async Task<StubDownstreamServer> StartAsync(string serviceName)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));

        var app = builder.Build();
        StubDownstreamServer? holder = null;

        app.Run(async context =>
        {
            if (holder?.CustomHandler is not null && await holder.CustomHandler(context))
            {
                return;
            }

            if (context.Request.Path.Equals("/health", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.StatusCode = holder?.IsHealthy == false
                    ? StatusCodes.Status503ServiceUnavailable
                    : StatusCodes.Status200OK;
                await context.Response.WriteAsJsonAsync(new
                {
                    service = serviceName,
                    status = holder?.IsHealthy == false ? "Unhealthy" : "Healthy"
                });
                return;
            }

            context.Response.StatusCode = StatusCodes.Status200OK;
            await context.Response.WriteAsJsonAsync(new StubEchoResponse(
                Service: serviceName,
                Method: context.Request.Method,
                Path: context.Request.Path.Value ?? string.Empty,
                Query: context.Request.QueryString.Value ?? string.Empty,
                CorrelationId: context.Request.Headers["X-Correlation-Id"].ToString()));
        });

        await app.StartAsync();

        var addresses = app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()!.Addresses;
        var baseAddress = addresses.First();

        holder = new StubDownstreamServer(serviceName, app, baseAddress);
        return holder;
    }

    public async ValueTask DisposeAsync()
    {
        await _app.StopAsync();
        await _app.DisposeAsync();
    }
}

public sealed record StubEchoResponse(
    string Service,
    string Method,
    string Path,
    string Query,
    string CorrelationId);
