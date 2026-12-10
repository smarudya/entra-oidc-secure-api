using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace Orders.Api.Tests;

public sealed class IdentityModeTests
{
    [Theory]
    [InlineData("Production", null, null)]
    [InlineData("Development", "https://issuer.example.test", null)]
    [InlineData("Development", null, "orders-api")]
    [InlineData("Development", "http://issuer.example.test", "orders-api")]
    public void Missing_or_incomplete_identity_configuration_fails_closed(
        string environment, string? authority, string? audience)
    {
        using var root = new WebApplicationFactory<Program>();
        using var factory = root.WithWebHostBuilder(web =>
        {
            web.UseEnvironment(environment);
            if (authority is not null) web.UseSetting("AzureAd:Authority", authority);
            if (audience is not null) web.UseSetting("AzureAd:Audience", audience);
        });
        var exception = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());
        Assert.Contains("AzureAd", exception.Message);
    }

    [Fact]
    public async Task Entra_mode_accepts_delegated_RSA_token_and_rejects_local_HMAC_token()
    {
        const string authority = "https://issuer.example.test/tenant/v2.0";
        const string audience = "orders-api";
        using var rsa = RSA.Create(2048);
        var key = new RsaSecurityKey(rsa) { KeyId = "test-rsa" };
        var metadata = new OpenIdConnectConfiguration { Issuer = authority };
        metadata.SigningKeys.Add(key);

        using var local = new OrdersHost();
        using var factory = local.WithWebHostBuilder(web => web
            .UseSetting("AzureAd:Authority", authority)
            .UseSetting("AzureAd:Audience", audience)
            .ConfigureServices(services => services.Configure<JwtBearerOptions>("Entra",
                options => options.Configuration = metadata)));
        using var client = factory.CreateClient();
        var token = new JwtSecurityToken(authority, audience, [new Claim("scp", "orders.read")],
            DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(5),
            new SigningCredentials(key, SecurityAlgorithms.RsaSha256));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            new JwtSecurityTokenHandler().WriteToken(token));
        using var granted = await client.GetAsync("/api/orders");
        Assert.Equal(HttpStatusCode.OK, granted.StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            local.Token("orders.read", issuer: authority, audience: audience));
        using var denied = await client.GetAsync("/api/orders");
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
    }
}
