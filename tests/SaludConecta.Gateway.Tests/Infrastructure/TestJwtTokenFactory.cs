using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace SaludConecta.Gateway.Tests.Infrastructure;

public sealed class TestJwtTokenFactory : IDisposable
{
    public const string DefaultIssuer = "saludconecta-iam";
    public const string DefaultAudience = "saludconecta-api";

    private readonly RSA _rsa;
    private readonly RsaSecurityKey _signingKey;
    private readonly JsonWebTokenHandler _tokenHandler = new();

    public string KeyId { get; }

    public TestJwtTokenFactory(string keyId = "test-key-1")
    {
        KeyId = keyId;
        _rsa = RSA.Create(2048);
        _signingKey = new RsaSecurityKey(_rsa) { KeyId = keyId };
    }

    public string GetJwksJson()
    {
        var jwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(_signingKey);
        jwk.Kid = KeyId;
        jwk.Use = "sig";
        jwk.Alg = SecurityAlgorithms.RsaSha256;

        var payload = new
        {
            keys = new[]
            {
                new
                {
                    kty = jwk.Kty,
                    use = jwk.Use,
                    alg = jwk.Alg,
                    kid = jwk.Kid,
                    n = jwk.N,
                    e = jwk.E
                }
            }
        };

        return JsonSerializer.Serialize(payload);
    }

    public string CreateToken(
        string subject = "11111111-1111-1111-1111-111111111111",
        string role = "PROFESSIONAL",
        string issuer = DefaultIssuer,
        string audience = DefaultAudience,
        DateTime? expiresUtc = null,
        DateTime? notBeforeUtc = null)
    {
        var now = DateTime.UtcNow;
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            NotBefore = notBeforeUtc ?? now.AddMinutes(-1),
            Expires = expiresUtc ?? now.AddMinutes(10),
            Subject = new ClaimsIdentity(
            [
                new Claim("sub", subject),
                new Claim("role", role),
                new Claim("sid", Guid.NewGuid().ToString())
            ]),
            SigningCredentials = new SigningCredentials(_signingKey, SecurityAlgorithms.RsaSha256)
        };

        return _tokenHandler.CreateToken(descriptor);
    }

    public void Dispose()
    {
        _rsa.Dispose();
    }
}
