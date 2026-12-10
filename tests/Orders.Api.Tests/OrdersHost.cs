using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;

namespace Orders.Api.Tests;

public sealed class OrdersHost : WebApplicationFactory<Program>
{
    private const string Issuer = "orders-integration-tests";
    private const string Audience = "orders-api";
    private readonly SymmetricSecurityKey _key =
        new(RandomNumberGenerator.GetBytes(32)) { KeyId = Guid.NewGuid().ToString("N") };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        const string prefix = "Authentication:Schemes:Bearer:";
        builder.UseEnvironment("Development")
            .UseSetting(prefix + "ValidIssuer", Issuer)
            .UseSetting(prefix + "ValidAudiences:0", Audience)
            .UseSetting(prefix + "SigningKeys:0:Issuer", Issuer)
            .UseSetting(prefix + "SigningKeys:0:Id", _key.KeyId)
            .UseSetting(prefix + "SigningKeys:0:Value", Convert.ToBase64String(_key.Key));
    }

    public string Token(string scope, string claim = "scp", string issuer = Issuer,
        string audience = Audience, bool expired = false, bool wrongKey = false)
    {
        var now = DateTime.UtcNow;
        var signingKey = wrongKey ? new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(32)) : _key;
        var token = new JwtSecurityToken(issuer, audience, [new Claim(claim, scope)],
            now.AddHours(-2), expired ? now.AddHours(-1) : now.AddMinutes(5),
            new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
