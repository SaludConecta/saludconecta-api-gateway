namespace SaludConecta.Gateway.Configuration;

public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";
    public const string LoginPolicyName = "login";
    public const string ApiPolicyName = "api";

    public int LoginPermitLimit { get; set; } = 10;
    public int ApiPermitLimit { get; set; } = 120;
    public int WindowSeconds { get; set; } = 60;
}
