# Orders API: delegated access with Microsoft Entra ID

A .NET 8 portfolio lab that separates two decisions: **is this access token valid for this API?** and **did the caller receive permission for this operation?** A read-only client can list orders but cannot create one. The default local exercise and CI need neither an Azure subscription nor a tenant secret.

## Contract

- `GET /health` → `200` with `{"status":"healthy"}`; public liveness check.
- `GET /api/orders` → `200` with a JSON array; requires `orders.read`.
- `POST /api/orders` → `201` with the created order; requires `orders.write`. Example body: `{"product":"Monitor","quantity":2}`. The trimmed product must contain 1–120 characters and quantity must be 1–1000; invalid input returns `400`.

Missing or invalid credentials yield `401` with a Bearer challenge. A valid token with insufficient scope yields `403`. Scope names are case-sensitive, space-delimited values, not substrings; `orders.write` does not imply `orders.read`. Orders are shared in process memory and disappear on restart.

```mermaid
sequenceDiagram
    participant C as Client
    participant I as Issuer (local SDK or Entra)
    participant A as Orders API
    C->>I: Obtain an access token for this API
    I-->>C: Signed JWT with delegated scopes
    C->>A: GET /api/orders with Bearer token
    Note over A: Validate signature, issuer, audience and lifetime
    alt Token missing or invalid
        A-->>C: 401 Unauthorized
    else Valid token without orders.read
        A-->>C: 403 Forbidden
    else Valid token with orders.read
        A-->>C: 200 OK, orders array
    end
```

## Architecture and security posture

- Architecture (context, pipeline, trust boundaries, lab vs production): [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md)
- **Dev issuer vs Entra issuer, JWKS discovery, key rotation, common misconfigurations, threat table:** [`docs/JWKS_AND_ISSUERS.md`](docs/JWKS_AND_ISSUERS.md)
- HTTP hardening: `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, CSP, HSTS (outside Development), `Cache-Control: no-store` on `/api/orders`
- Errors: RFC 7807 problem details, including empty `401`/`403` challenges; token-validation details are never returned
- `X-Correlation-ID` accepted (validated) or generated, echoed and added to the log scope

## Run locally (PowerShell, .NET 8 SDK)

From the repository root, mint two short-lived developer tokens in terminal A:

```powershell
$project = 'src/Orders.Api'
$reader = dotnet user-jwts create --project $project --audience orders-api --scope orders.read --valid-for 15m --output token
$writer = dotnet user-jwts create --project $project --audience orders-api --scope orders.write --valid-for 15m --output token
```

`dotnet user-jwts` acts as an offline issuer. It keeps its HS256 signing key in the SDK user-secrets store, outside the repository. The API in `Development` accepts issuer `dotnet-user-jwts` and audience `orders-api`. There is no HTTP token-minting endpoint.

In terminal B, from the same directory:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
dotnet run --project src/Orders.Api --no-launch-profile -- --urls http://127.0.0.1:5080
```

Back in terminal A:

```powershell
$base = 'http://127.0.0.1:5080'
Invoke-RestMethod "$base/health"
Invoke-RestMethod "$base/api/orders" -Method Post -Headers @{Authorization="Bearer $writer"} -ContentType 'application/json' -Body '{"product":"Monitor","quantity":2}'
Invoke-RestMethod "$base/api/orders" -Headers @{Authorization="Bearer $reader"}
```

## Optional: use a real Entra tenant

Register a single-tenant API, request v2 access tokens, and **Expose an API** with delegated scopes `orders.read` and `orders.write`. Give a client registration delegated permission and consent for the scopes it needs. Obtain a user access token for `api://<api-client-id>/orders.read` or `.../orders.write` through that client (for example, authorization code with PKCE). Send the **access token**, not an ID token, to this API.

Set this configuration section, or supply `AzureAd__Authority` and `AzureAd__Audience` through the environment:

```json
{
  "AzureAd": {
    "Authority": "https://login.microsoftonline.com/<tenant-id>/v2.0",
    "Audience": "<api-client-id>"
  }
}
```

The authority identifies the tenant; the audience must match the access token's `aud` claim. This mode uses HTTPS OIDC discovery and published signing keys, accepts RS256, and authorizes delegated `scp` claims; application `roles` do not satisfy these policies. Entra configuration selects a separate authentication scheme even in Development. Partial configuration fails at startup; outside Development there is no local-key fallback. Use HTTPS for deployed traffic.

## Verification and limits

```sh
dotnet test Orders.sln --configuration Release
```

Tests send signed tokens through the real ASP.NET Core bearer middleware. They cover anonymous access, `401` versus `403`, scope boundaries, order creation and validation, and rejection of the wrong issuer, audience, signature or an expired token, plus security headers, `no-store` caching, problem-details challenges and correlation-id echo. An offline RSA test supplies issuer metadata in memory to check the Entra configuration path; it does **not** test live discovery, tenant consent or sign-in. GitHub Actions restores, builds and tests on .NET 8.

This lab demonstrates enterprise identity integration and least-privilege API design. It does not claim a production deployment, durable storage, per-customer order isolation or a compliance certification.

## Portfolio map

This repo is one of ten **portfolio labs for senior cloud / platform roles** (.NET 8, Azure, platform engineering).
Each lab is deliberately scoped and lists its limits; none claims to be a production system.

| Pack | Repo | Focus |
|---|---|---|
| Cloud engineering | [azure-orders-microservice](https://github.com/smarudya/azure-orders-microservice) | Orders API, transactional outbox, Service Bus, problem details |
| Cloud engineering | [dotnet-aci-k8s-lab](https://github.com/smarudya/dotnet-aci-k8s-lab) | Hardened container, Kubernetes probes, HPA, PDB, network policy |
| Cloud engineering | [iac-azure-bicep-terraform](https://github.com/smarudya/iac-azure-bicep-terraform) | Bicep + Terraform, naming and cost-tag conventions, mock-provider tests |
| Cloud engineering | [cloud-observability-demo](https://github.com/smarudya/cloud-observability-demo) | OpenTelemetry, KQL, SLIs/SLOs, burn-rate alerts, incident runbook |
| Cloud engineering | [ai-assist-api-azure](https://github.com/smarudya/ai-assist-api-azure) | Azure OpenAI assist API, per-client rate limits, request size limits |
| Institutional | [entra-oidc-secure-api](https://github.com/smarudya/entra-oidc-secure-api) | Entra ID / OIDC resource server, exact-scope policies, JWKS |
| Institutional | [multi-tenant-saas-dotnet](https://github.com/smarudya/multi-tenant-saas-dotnet) | Tenant isolation, per-tenant quotas and rate limits |
| Institutional | [event-payments-saga](https://github.com/smarudya/event-payments-saga) | Idempotent payments, saga + compensation, outbox, audit |
| Institutional | [gdpr-data-residency-lab](https://github.com/smarudya/gdpr-data-residency-lab) | Fail-closed data residency, PII log redaction |
| Institutional | [platform-golden-path](https://github.com/smarudya/platform-golden-path) | Service template, shared HTTP baseline (ADR-0002), CODEOWNERS |

Every ASP.NET Core API in the portfolio follows the same HTTP baseline: `X-Correlation-ID`, security headers,
RFC 7807 problem details and `/health` + `/ready` probes
([ADR-0002](https://github.com/smarudya/platform-golden-path/blob/main/docs/adr/0002-service-baseline.md)).
