using Microsoft.IdentityModel.Tokens;

namespace Orders.Api;

internal static class Identity
{
    public const string Read = "orders.read";
    public const string Write = "orders.write";

    public static void AddOrdersIdentity(this WebApplicationBuilder builder)
    {
        var azure = builder.Configuration.GetSection("AzureAd");
        var entra = azure.Exists();
        var scheme = entra ? "Entra" : "Bearer";
        if (!entra && !builder.Environment.IsDevelopment())
            throw new InvalidOperationException("Configure AzureAd:Authority and AzureAd:Audience outside Development.");

        var authority = azure["Authority"]?.TrimEnd('/');
        var audience = azure["Audience"];
        if (entra && (!Uri.TryCreate(authority, UriKind.Absolute, out var uri)
                      || uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrWhiteSpace(audience)))
            throw new InvalidOperationException("AzureAd requires an HTTPS Authority and a non-empty Audience.");

        builder.Services.AddAuthentication(scheme).AddJwtBearer(scheme, options =>
        {
            options.MapInboundClaims = false;
            options.IncludeErrorDetails = false;
            if (entra)
            {
                options.Authority = authority;
                options.Audience = audience;
            }
            // In Development the SDK binds issuer, audience and user-secrets keys to "Bearer".
            var validation = options.TokenValidationParameters;
            validation.ValidateIssuer = true;
            validation.ValidateAudience = true;
            validation.ValidateLifetime = true;
            validation.ValidateIssuerSigningKey = true;
            validation.RequireSignedTokens = true;
            validation.RequireExpirationTime = true;
            validation.ClockSkew = TimeSpan.FromSeconds(30);
            validation.ValidAlgorithms = [entra ? SecurityAlgorithms.RsaSha256 : SecurityAlgorithms.HmacSha256];
        });

        builder.Services.AddAuthorization(options =>
        {
            foreach (var scope in new[] { Read, Write })
                options.AddPolicy(scope, policy => policy.RequireAuthenticatedUser().RequireAssertion(context =>
                    context.User.Claims.Any(c => (c.Type == "scp" || (!entra && c.Type == "scope"))
                        && c.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                            .Contains(scope, StringComparer.Ordinal))));
        });
    }
}
