using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace SaludConecta.Gateway.Security;

public sealed class JwksKeyProvider
{
    public const string HttpClientName = "JwksClient";

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptions<AuthOptions> _options;
    private readonly ILogger<JwksKeyProvider> _logger;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    private IReadOnlyCollection<SecurityKey> _cachedKeys = [];
    private DateTimeOffset _lastRefreshUtc = DateTimeOffset.MinValue;

    public JwksKeyProvider(
        IHttpClientFactory httpClientFactory,
        IOptions<AuthOptions> options,
        ILogger<JwksKeyProvider> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
        _logger = logger;
    }

    public IEnumerable<SecurityKey> ResolveSigningKeys(
        string token,
        SecurityToken securityToken,
        string kid,
        TokenValidationParameters validationParameters)
    {
        var now = DateTimeOffset.UtcNow;
        var ttl = TimeSpan.FromMinutes(Math.Max(1, _options.Value.JwksRefreshMinutes));
        var keys = _cachedKeys;

        var needsRefresh = keys.Count == 0
            || now - _lastRefreshUtc >= ttl
            || (!string.IsNullOrEmpty(kid)
                && !keys.Any(k => string.Equals(k.KeyId, kid, StringComparison.Ordinal))
                && now - _lastRefreshUtc >= TimeSpan.FromSeconds(30));

        if (needsRefresh)
        {
            keys = RefreshKeysSync();
        }

        if (!string.IsNullOrEmpty(kid))
        {
            var matched = keys.Where(k => string.Equals(k.KeyId, kid, StringComparison.Ordinal)).ToList();
            if (matched.Count > 0)
            {
                return matched;
            }
        }

        return keys;
    }

    private IReadOnlyCollection<SecurityKey> RefreshKeysSync()
    {
        _refreshLock.Wait();
        try
        {
            var jwksUrl = _options.Value.JwksUrl;
            using var client = _httpClientFactory.CreateClient(HttpClientName);
            using var response = client.GetAsync(jwksUrl).GetAwaiter().GetResult();

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Failed to fetch JWKS from {JwksUrl}. Status: {StatusCode}",
                    jwksUrl,
                    (int)response.StatusCode);
                return _cachedKeys;
            }

            var json = response.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            var jwks = new JsonWebKeySet(json);
            var signingKeys = jwks.GetSigningKeys().ToList();

            _cachedKeys = signingKeys;
            _lastRefreshUtc = DateTimeOffset.UtcNow;
            _logger.LogInformation("Refreshed {KeyCount} JWKS signing key(s) from {JwksUrl}", signingKeys.Count, jwksUrl);
            return _cachedKeys;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error fetching JWKS from {JwksUrl}", _options.Value.JwksUrl);
            return _cachedKeys;
        }
        finally
        {
            _refreshLock.Release();
        }
    }
}
