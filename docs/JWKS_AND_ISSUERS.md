# Issuers, signing keys and JWKS — dev vs Entra

The API runs in exactly one of two token-validation modes. Which one is chosen depends only on whether the
`AzureAd` configuration section exists.

| | Development issuer (`dotnet user-jwts`) | Microsoft Entra ID (v2.0) |
|---|---|---|
| Scheme name | `Bearer` | `Entra` |
| Selected when | no `AzureAd` section **and** `ASPNETCORE_ENVIRONMENT=Development` | `AzureAd:Authority` + `AzureAd:Audience` present (any environment) |
| Issuer (`iss`) | `dotnet-user-jwts` | `https://login.microsoftonline.com/<tenant-id>/v2.0` |
| Audience (`aud`) | `orders-api` | the API app registration's client id |
| Algorithm (pinned) | HS256 | RS256 |
| Key material | symmetric key in the SDK **user-secrets** store on the developer machine | asymmetric keys published by Entra at the JWKS endpoint |
| Key discovery | none — key bound from configuration | OIDC discovery document → `jwks_uri` |
| Scope claim | `scp` or `scope` | `scp` only (delegated); app `roles` are rejected by design |
| Outside Development | **refused** — startup throws | required |

## How Entra keys are found (JWKS)

```mermaid
sequenceDiagram
    participant API as Orders API (JwtBearer)
    participant D as Entra discovery
    participant K as Entra JWKS
    API->>D: GET {Authority}/.well-known/openid-configuration
    D-->>API: issuer, jwks_uri, ...
    API->>K: GET jwks_uri (https://login.microsoftonline.com/{tenant}/discovery/v2.0/keys)
    K-->>API: public keys (kid, n, e)
    Note over API: Cached by ConfigurationManager.<br/>Token with unknown kid triggers a rate-limited refresh<br/>(handles Entra key rotation without restart).
    API->>API: validate signature (kid match) + iss + aud + exp/nbf, RS256 only
```

- Discovery and JWKS are fetched over **HTTPS only**; a non-HTTPS `Authority` fails at startup.
- The API never sees a private key and stores no secret in Entra mode.
- Key rotation: Entra rolls signing keys periodically. The handler re-reads metadata on a schedule and when it meets an
  unknown `kid`, so no code or config change is needed. Do **not** pin a single key or certificate thumbprint.

## Common misconfigurations (and the resulting status)

| Symptom | Cause | Fix |
|---|---|---|
| `401`, issuer invalid; `iss` is `https://sts.windows.net/<tid>/` | API registration issues **v1** tokens | Set `"accessTokenAcceptedVersion": 2` in the API app manifest |
| `401`, audience invalid | client requested a token for Microsoft Graph, or sent an **ID token** | request scope `api://<api-client-id>/orders.read`; send the access token |
| `403` with a valid token | token has `scp` without the exact scope, or only app `roles` | grant + consent the delegated scope; scopes are exact, case-sensitive |
| Startup exception outside Development | no `AzureAd` section | supply `AzureAd__Authority` / `AzureAd__Audience` via environment or App Configuration |

## Threats addressed

| Threat | Control |
|---|---|
| `alg: none` / algorithm confusion (RS256 key used as HS256 secret) | `ValidAlgorithms` pinned per mode, `RequireSignedTokens` |
| Token for another API replayed here | `ValidateAudience` |
| Token from another tenant/issuer | `ValidateIssuer` with the tenant-specific authority |
| Expired or long-lived stolen token | `ValidateLifetime`, `RequireExpirationTime`, 30 s clock skew |
| Validation details helping an attacker | `IncludeErrorDetails = false`; 401 body is generic problem details |
| Dev shortcut shipped to prod | local-key scheme is impossible outside Development (startup fails) |
| Browser/proxy caching of authorized data | `Cache-Control: no-store` on `/api/orders` |
