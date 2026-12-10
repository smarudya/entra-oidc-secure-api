# Architecture — entra-oidc-secure-api

> Portfolio lab for senior cloud / platform roles. Demonstrates resource-server design; not a production deployment.

## 1. Context

```mermaid
flowchart LR
    User([user]) --> Client[Client app<br/>SPA / web / CLI]
    Client -->|auth code + PKCE| Entra[(Microsoft Entra ID)]
    Entra -->|access token, scp=orders.read| Client
    Client -->|Bearer token| API[Orders API<br/>resource server]
    API -->|discovery + JWKS over HTTPS| Entra
```

The API is a **resource server** only: it never signs users in, never handles passwords and never mints tokens.

## 2. Components

```mermaid
flowchart TB
    subgraph Pipeline[ASP.NET Core pipeline - in order]
        C[CorrelationIdMiddleware]
        H[Security headers + HSTS non-dev]
        E[ExceptionHandler + StatusCodePages<br/>RFC 7807]
        AuthN[Authentication<br/>JwtBearer: Bearer or Entra scheme]
        AuthZ[Authorization<br/>policies orders.read / orders.write]
        EP[Endpoints /health, /api/orders]
        C --> H --> E --> AuthN --> AuthZ --> EP
    end
```

| File | Responsibility |
|---|---|
| `Identity.cs` | picks the scheme, pins algorithms, validation parameters, exact-scope policies |
| `Program.cs` | pipeline order, endpoints, `no-store` on API responses |
| `Middleware/` | correlation id, security headers (shared pattern across the portfolio) |

## 3. Trust boundaries

| Boundary | What crosses it | Control |
|---|---|---|
| Client → API | bearer access token, JSON body | full JWT validation, exact-scope policy, input validation (400) |
| API → Entra | metadata + public keys | HTTPS-only authority, cached and rotated automatically |
| Developer machine | HS256 dev key | user-secrets store, never in the repo, scheme disabled outside Development |

Details, dev vs Entra comparison and the threat table: [`JWKS_AND_ISSUERS.md`](JWKS_AND_ISSUERS.md).

## 4. Lab vs production

| Area | Lab | Production |
|---|---|---|
| Storage | in-process `ConcurrentQueue` | database with per-user / per-tenant ownership checks |
| Authorization | delegated scopes only | + app roles for daemon clients, resource-level checks |
| Transport | HTTP locally, HSTS when not Development | TLS at the edge (Front Door / APIM), HSTS preload decision |
| Abuse | none | APIM or rate limiting per `oid` (see `multi-tenant-saas-dotnet` for a per-tenant limiter) |
| Observability | correlation id in logs | App Insights, auth failure rate alerts |
