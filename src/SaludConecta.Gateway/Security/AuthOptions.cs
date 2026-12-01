namespace SaludConecta.Gateway.Security;

public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    public string Issuer { get; set; } = "saludconecta-iam";
    public string Audience { get; set; } = "saludconecta-api";
    public string JwksUrl { get; set; } = "http://localhost:5101/.well-known/jwks.json";
    public int JwksRefreshMinutes { get; set; } = 15;
}
