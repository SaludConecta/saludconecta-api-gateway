namespace SaludConecta.Gateway.Configuration;

public sealed class CorsOptions
{
    public const string SectionName = "Cors";
    public const string PolicyName = "WebPortal";

    public string[] AllowedOrigins { get; set; } = ["http://localhost:4200"];
}
