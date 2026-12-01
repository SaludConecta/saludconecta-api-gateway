using Microsoft.Extensions.Diagnostics.HealthChecks;
using Yarp.ReverseProxy.Configuration;

namespace SaludConecta.Gateway.Health;

public sealed class DownstreamClusterHealthCheck : IHealthCheck
{
    public const string HttpClientName = "DownstreamHealthClient";

    private readonly string _clusterId;
    private readonly IProxyConfigProvider _proxyConfigProvider;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<DownstreamClusterHealthCheck> _logger;

    public DownstreamClusterHealthCheck(
        string clusterId,
        IProxyConfigProvider proxyConfigProvider,
        IHttpClientFactory httpClientFactory,
        ILogger<DownstreamClusterHealthCheck> logger)
    {
        _clusterId = clusterId;
        _proxyConfigProvider = proxyConfigProvider;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var cluster = _proxyConfigProvider.GetConfig().Clusters
            .FirstOrDefault(c => string.Equals(c.ClusterId, _clusterId, StringComparison.OrdinalIgnoreCase));

        var destinationAddress = cluster?.Destinations?.Values
            .Select(d => d.Address)
            .FirstOrDefault(a => !string.IsNullOrWhiteSpace(a));

        if (string.IsNullOrWhiteSpace(destinationAddress))
        {
            return HealthCheckResult.Degraded($"No destination configured for cluster '{_clusterId}'.");
        }

        var healthUri = new Uri(new Uri(destinationAddress.TrimEnd('/') + "/"), "health");

        try
        {
            using var client = _httpClientFactory.CreateClient(HttpClientName);
            using var response = await client.GetAsync(healthUri, cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                return HealthCheckResult.Healthy($"Cluster '{_clusterId}' is healthy.");
            }

            _logger.LogWarning(
                "Downstream health check for cluster {ClusterId} returned status {StatusCode}",
                _clusterId,
                (int)response.StatusCode);

            return new HealthCheckResult(
                context.Registration.FailureStatus,
                $"Cluster '{_clusterId}' returned HTTP {(int)response.StatusCode}.");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            _logger.LogWarning(
                "Downstream health check for cluster {ClusterId} failed: {Reason}",
                _clusterId,
                ex.Message);

            return new HealthCheckResult(
                context.Registration.FailureStatus,
                $"Cluster '{_clusterId}' is unreachable.");
        }
    }
}
