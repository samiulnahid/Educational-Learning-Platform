# LearningPlatform Backend

ASP.NET Core Web API and Worker for the LearningPlatform: Clean Architecture, modular monolith.
Architecture and conventions: [docs/architecture/backend-architecture.md](../docs/architecture/backend-architecture.md).

## Requirements

| Tool | Version | Notes |
|---|---|---|
| .NET SDK | 10.0.1xx | Pinned in `global.json` (`10.0.114`, `rollForward: latestFeature`, so any later 10.0.x SDK also works). Check with `dotnet --version` from `backend/`. |
| Docker | Docker Desktop / Compose v2 | Runs PostgreSQL 18 and Redis 8 locally ([infrastructure/README.md](../infrastructure/README.md)). Also required by `dotnet test`: the integration tests start throwaway containers with Testcontainers. |

Target framework: **net10.0 (.NET 10 LTS)**. It is set once in `Directory.Build.props`, and all eight projects inherit it (no `.csproj` sets its own). See "Upgrading the target framework" below.

Package versions are managed centrally in `Directory.Packages.props`. To add or upgrade a package, change its version there; `.csproj` files reference packages **without** a version.

## Solution Layout

```
backend/
├── LearningPlatform.sln
├── global.json                  # SDK pin
├── nuget.config                 # nuget.org only (ignores machine-wide feeds)
├── Directory.Build.props        # TFM, nullable, implicit usings, warnings-as-errors
├── Directory.Packages.props     # central NuGet versions
├── .config/dotnet-tools.json    # local tools (dotnet-ef)
├── src/
│   ├── LearningPlatform.Domain/          Common/ (Entity, AuditableEntity, IAuditable, SequentialGuid), Platform/ (Language, PlatformSetting), Identity/ (Role, SystemRoles, AccountStatus, Session, RefreshToken, AccountToken, StudentProfile), Audit/ (AuditLog)
│   ├── LearningPlatform.Contracts/       Common/ (PagedResponse, PagingDefaults, ErrorCodes), System/, Platform/
│   ├── LearningPlatform.Application/     Common/ (Abstractions incl. ITransactionRunner, Results, Localization), Platform/Localization, DependencyInjection.cs
│   ├── LearningPlatform.Infrastructure/  Persistence/ (AppDbContext, TransactionRunner, Interceptors, Configurations, Migrations), Identity/ (ApplicationUser), Platform/ (Localization settings store, DataProtection), Caching/ (Redis health check)
│   ├── LearningPlatform.API/             Common/ (error handling, OpenAPI, health, CORS, localization, JSON, middleware), Controllers/V1, Resources/ (ErrorMessages)
│   └── LearningPlatform.Worker/          Background-job host (Hangfire from F3)
└── tests/
    ├── LearningPlatform.UnitTests/         Architecture rules, Domain, Application, Contracts
    └── LearningPlatform.IntegrationTests/  In-memory API host via WebApplicationFactory (+ Testcontainers)
```

Project references (enforced by `tests/LearningPlatform.UnitTests/Architecture`):

| Project | References |
|---|---|
| Domain | – |
| Contracts | – |
| Application | Domain, Contracts |
| Infrastructure | Application, Domain |
| API | Application, Infrastructure, Contracts |
| Worker | Application, Infrastructure |
| UnitTests | Domain, Application, Contracts |
| IntegrationTests | API, Infrastructure, Contracts |

These follow [Master Instruction §5.1](../docs/MASTER_INSTRUCTION.md). The only additions are the edges to `Contracts`, the dependency-free assembly of public API DTOs. See [backend-architecture.md §4.1](../docs/architecture/backend-architecture.md#41-relationship-to-the-master-instruction-and-the-role-of-contracts) for the reasons.

## Configuration

Connection strings and secrets are **never** stored in `appsettings*.json`. Provide them through either:

**User secrets (recommended for local development).** Start the Docker services first ([infrastructure/README.md](../infrastructure/README.md)); the values match the root `.env` (`POSTGRES_PASSWORD`, `REDIS_PASSWORD`). Docker PostgreSQL listens on host port **5433**:

```bash
cd backend
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=localhost;Port=5433;Database=learning_platform;Username=lp_app;Password=<POSTGRES_PASSWORD>" --project src/LearningPlatform.API
dotnet user-secrets set "ConnectionStrings:Redis" "localhost:6379,password=<REDIS_PASSWORD>" --project src/LearningPlatform.API
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=localhost;Port=5433;Database=learning_platform;Username=lp_app;Password=<POSTGRES_PASSWORD>" --project src/LearningPlatform.Worker
dotnet user-secrets set "ConnectionStrings:Redis" "localhost:6379,password=<REDIS_PASSWORD>" --project src/LearningPlatform.Worker
```

**Environment variables (containers, CI, production):**

```bash
ConnectionStrings__Postgres="Host=...;Port=5432;Database=...;Username=...;Password=..."
ConnectionStrings__Redis="host:6379,password=...,ssl=true"   # StackExchange.Redis format
ASPNETCORE_ENVIRONMENT=Production      # API
DOTNET_ENVIRONMENT=Production          # Worker
Cors__AllowedOrigins__0=https://www.example.com
```

The API and the Worker **refuse to start** without `ConnectionStrings:Postgres`, `ConnectionStrings:Redis` or a valid Data Protection certificate (below). The API also needs a JWT signing key (below). The API and the Worker have **separate** user-secret stores, so each needs its own values. The VS Code debug configurations and `npm run api` (repository root) read the same user-secrets.

### Data Protection certificate

ASP.NET Core Data Protection keys are stored in `platform.data_protection_keys` and **encrypted at rest with an X.509 certificate** (decision D7, [security-zone.md §5.6](../docs/modules/security-zone.md#56-data-protection-keys-d7)). The API and the Worker load it at startup, share one key ring under the fixed application name `LearningPlatform`, and refuse to start if it is missing, unreadable, without an RSA private key, or outside its validity period. The log shows only its thumbprint and expiry date.

| Setting | Meaning |
|---|---|
| `DataProtection:Certificate:Path` + `DataProtection:Certificate:Password` | A `.pfx` file outside the repository and its password |
| `DataProtection:Certificate:Thumbprint` | Alternative: a certificate in the CurrentUser or LocalMachine "My" store |

**Development: create a local certificate once** (PowerShell, in your own window; tested 2026-11-05). The password is 64 random hex characters: it is never typed or shown, and shells cannot mangle it. Shell history records only `$pw`.

```powershell
# 1. Folder outside the repository, and a random password
$dir = Join-Path $env:USERPROFILE ".learning-platform\dataprotection"
New-Item -ItemType Directory -Force $dir | Out-Null
$bytes = [byte[]]::new(32)
[System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
$pw = -join ($bytes | ForEach-Object { $_.ToString("x2") })

# 2. Create the certificate (RSA 3072, 2 years), export it, remove the store copy
$cert = New-SelfSignedCertificate `
  -Subject "CN=LearningPlatform Data Protection (Development)" `
  -KeyAlgorithm RSA -KeyLength 3072 -HashAlgorithm SHA256 `
  -KeyExportPolicy Exportable -KeyUsage KeyEncipherment, DataEncipherment `
  -NotAfter (Get-Date).AddYears(2) -CertStoreLocation "Cert:\CurrentUser\My"
$pfx = Join-Path $dir "dataprotection-dev.pfx"
Export-PfxCertificate -Cert $cert -FilePath $pfx -Password (ConvertTo-SecureString $pw -AsPlainText -Force) | Out-Null
Remove-Item "Cert:\CurrentUser\My\$($cert.Thumbprint)"

# 3. Store path and password for BOTH projects (from backend/)
foreach ($project in "src/LearningPlatform.API", "src/LearningPlatform.Worker") {
  dotnet user-secrets set "DataProtection:Certificate:Path" $pfx --project $project
  dotnet user-secrets set "DataProtection:Certificate:Password" $pw --project $project
}

# 4. Forget the password in this session
Remove-Variable pw, bytes
```

- Do not pipe JSON into `dotnet user-secrets set` on Windows: the tool re-encodes standard input with a byte-order mark and rejects it. Do not pass a typed password containing `"` as an argument in Windows PowerShell 5.1: it mangles embedded quotes.
- **OpenSSL alternative:** `export PW=$(openssl rand -hex 32)`, then `openssl req -x509 -newkey rsa:3072 -sha256 -days 730 -nodes -keyout dp.key -out dp.crt -subj "/CN=LearningPlatform Data Protection (Development)"`, `openssl pkcs12 -export -inkey dp.key -in dp.crt -out dataprotection-dev.pfx -passout env:PW`, delete `dp.key`, and store the path and `$PW` with the same two `dotnet user-secrets set` commands.
- Never commit certificates, keys or passwords (`*.pfx`, `*.p12`, `*.pem`, `*.key`, `secrets.json` are git-ignored). User secrets are stored unencrypted in `%APPDATA%\Microsoft\UserSecrets\<id>\secrets.json`, readable only by your Windows account.
- **API and Worker share one key ring:** both must use the same database, the same certificate and the fixed application name `LearningPlatform` (set in code), so either can read what the other protected.
- **Certificate rotation:** supported with previous certificates (S1.4a); see "Rotating the Data Protection certificate" below. Renew the certificate before it expires (the log warns 30 days ahead).
- **Production and Staging:** the certificate is supplied by the host (secret store or mounted file), never in the repository or the image.
- **Integration tests** generate a temporary certificate in memory; no developer certificate is needed.

### Rotating the Data Protection certificate (S1.4a)

Data Protection never re-encrypts existing keys, and the key that is active at the moment of the switch stays the default key until it expires (keys live 90 days). A previous certificate therefore stays configured until every key it encrypted has expired.

| Setting | Meaning |
|---|---|
| `DataProtection:Certificate:Path` + `:Password`, or `:Thumbprint` | **Current** certificate: encrypts new keys and decrypts. Must be within its validity period |
| `DataProtection:PreviousCertificates:N:Path` + `:Password`, or `:Thumbprint` (N = 0, 1, …) | **Previous** certificates: only decrypt keys written while they were current. Each must load and have an RSA private key, must not be not-yet-valid, and may not repeat the current certificate or another previous one. An **expired** previous certificate is accepted (and logged), because keys it encrypted remain in use after it expires |

As environment variables: `DataProtection__PreviousCertificates__0__Path`, `DataProtection__PreviousCertificates__0__Password` (or `…__0__Thumbprint`). Any invalid entry stops the API and the Worker at startup; the message names the setting, never the path or the password. The startup log lists the current and previous certificates by thumbprint and expiry only.

**Procedure** (the log warns 30 days before the current certificate expires; rotate before then):

1. Create the new certificate the same way as the first one (RSA, private key, outside the repository; in Production from the host's secret store).
2. **Several instances (Production/Staging): two phases**, so no instance meets a key it cannot read during the rollout.
   - Phase 1: on **every** API and Worker instance, add the new certificate as `PreviousCertificates:0` (shift existing previous entries to 1, 2, …); the old certificate stays current. Restart all instances.
   - Phase 2: on every instance, make the new certificate current and the old one `PreviousCertificates:0`. Restart all instances.
   - **One instance (Development):** do phase 2 directly.
3. Keep the old certificate configured. **Retire it** (remove its `PreviousCertificates` entry) only when every key created before the switch has expired and no long-lived data protected with those keys remains (none exists before SZ-08's authenticator secrets). The key dates (non-secret) are listed by:

   ```sql
   SELECT id,
          (xpath('/key/creationDate/text()', xml::xml))[1]::text AS created,
          (xpath('/key/expirationDate/text()', xml::xml))[1]::text AS expires
   FROM platform.data_protection_keys ORDER BY id;
   ```

   With the default 90-day key lifetime, that is at the latest about 90 days after the switch. Retiring too early makes the old keys unreadable: anti-forgery tokens issued with them fail and are fetched again.
4. Never delete rows from `platform.data_protection_keys` and never change the application name.

**Consistency:** every API and Worker instance needs the same current and previous certificates (same order is not required), the same database and the fixed application name `LearningPlatform` (set in code). The tests (`DataProtectionRotationTests`) verify that the API host and the Worker's composition decrypt each other's data and keys written under an older certificate.

**Production and Staging secrets:** the `.pfx` files (or store certificates) and their passwords come from the hosting environment's secret store or mounted secret files, never from `appsettings*.json`, the image or the repository. Prefer `:Thumbprint` with certificates installed in the machine's store where the platform supports it; otherwise mount the `.pfx` read-only and pass its password as a secret environment variable.

### JWT signing key (S1.3)

The API signs access tokens with HMAC-SHA256 (decision S1-B). The key is a secret: only in user secrets (Development) or the host's secret store / environment (`Jwt__SigningKey`). The API refuses to start without a base64 key of at least 256 bits; the message names the setting, never the value. The Worker and the bootstrap command mode do not need it.

**Development: create it once** (PowerShell, in your own window, from `backend/`). Nothing is printed; shell history records only `$jwtKey`; `dotnet user-secrets set` does not echo the value.

```powershell
$bytes = [byte[]]::new(64)
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$rng.GetBytes($bytes)
$rng.Dispose()
$jwtKey = [Convert]::ToBase64String($bytes)
dotnet user-secrets set "Jwt:SigningKey" $jwtKey --project src/LearningPlatform.API
[Array]::Clear($bytes, 0, $bytes.Length)
Remove-Variable jwtKey, bytes, rng
```

Check that it is stored without showing values: `dotnet user-secrets list --project src/LearningPlatform.API | ForEach-Object { ($_ -split ' = ', 2)[0] }`.

**Rotation:** set the new key as `Jwt:SigningKey` and the old one as `Jwt:PreviousSigningKeys:0` (`Jwt__PreviousSigningKeys__0`) on every API instance. Tokens signed with either are accepted; new tokens use the new key. After at least 15 minutes (the access-token lifetime) remove the previous key. Refresh tokens are opaque and unaffected; sessions continue.

### Authentication, cookies and rate limits (S1.3)

Behavior and rules: [security-zone.md §5.7](../docs/modules/security-zone.md#57-as-implemented-in-s13-authentication-api).

| Setting | Default (`appsettings.json`) | Meaning |
|---|---|---|
| `Jwt:Issuer`, `Jwt:Audience` | `LearningPlatform.API`, `LearningPlatform` | Validated in every token |
| `Jwt:AccessTokenMinutes` | 15 | Access-token (and `lp_at` cookie) lifetime, 1–60 |
| `Jwt:SigningKey`, `Jwt:PreviousSigningKeys:N` | none (secrets) | See above |
| `Auth:RefreshTokenDays` | 14 | Sliding session lifetime, 1–90 |
| `Auth:Refresh:ReuseGraceSeconds` | 10 | Grace period for a just-rotated refresh token (`409`), 0–60 |
| `Auth:Cookies:Secure` | `true` (`false` only in `appsettings.Development.json`) | `Secure` attribute of `lp_at`, `lp_rt`, `lp_csrf`. The API refuses to start with `false` outside Development |
| `Auth:Cookies:Domain` | unset (host-only) | Set to the registrable domain only once the production domain is decided, so `www.` and `api.` share `lp_at` / `lp_rt` |
| `RateLimiting:{Login,LoginEmail,Csrf,Refresh,Logout,Language}` | 10/min, 5 per 5 min, 60/min, 30/min, 20/min, 20/min | `PermitLimit` and `WindowSeconds` per policy; per API instance (account limits: see S1.4c below) |
| `ForwardedHeaders:KnownProxies:N` / `KnownNetworks:N` | none (loopback only) | Trusted reverse proxies (IP addresses / CIDR). Invalid entries stop the API at startup |
| `Cors:AllowedOrigins:N` | Development: `http://localhost:15300`, `http://localhost:15400` | The frontend origins: CORS **and** the Origin/Referer check for every state-changing request. Empty means every POST/PUT/PATCH/DELETE is rejected |

**Session lifecycle:** sign-in creates a session (14 days, sliding) and sets `lp_at` (15 min) and `lp_rt`. The client refreshes with `POST /api/v1/auth/refresh` when it gets a `401`; each refresh rotates `lp_rt` and moves the expiry forward. A refresh token used again outside the 10-second grace rule revokes the whole session. `POST /api/v1/auth/logout` revokes the caller's session and clears both cookies. Every authenticated request is checked against PostgreSQL, so a revocation, a status or role change, or a security-stamp change takes effect on the next request.

**CSRF:** every POST, PUT, PATCH and DELETE needs an allowed `Origin` (or `Referer`) and the token from `GET /api/v1/auth/csrf` in `X-CSRF-TOKEN`. The token is bound to the caller: fetch a new one after sign-in and sign-out, and once more after `403 auth.csrf_invalid`.

**Permissions:** a code-defined catalog (`Application/Identity/Authorization/Permissions.cs`); protect an endpoint with `[RequirePermission(Permissions.UsersRead)]`. SuperAdmin holds every permission; AcademicAdmin, Marketing and Student hold none until SZ-03 (S2). Role policies: `SuperAdminOnly`, `Staff`, `MarketingOnly`, `StudentOnly`. Everything else needs a signed-in session unless it is on the anonymous list (enforced by `AnonymousEndpointAllowlistTests`).

### Account tokens, email and account rate limits (S1.4c foundation)

Used by forgot/reset password (S1.4d) and invitations (S1.4e); endpoints below, design in `docs/modules/security-zone.md` §5.8.

| Setting | Default | Meaning |
|---|---|---|
| `Frontend:BaseUrl` | Development: `http://localhost:15300` (`appsettings.Development.json`, API and Worker); otherwise **required** | Public frontend URL that email links point to. Absolute `http(s)`, no query, fragment or user info; **HTTPS outside Development**. Checked at startup. Links are built only from this value, never from the request's `Host` or forwarded headers |
| `Email:Delivery` | `Disabled` (`Development` in the API's `appsettings.Development.json`) | `Disabled`: no provider, nothing can be sent (`IEmailSender.CanDeliver = false`; sending throws). `Development`: the message, including its one-time link, is written to the API log and not sent; **allowed only in the Development environment** (startup fails otherwise). A real provider and an outbox are deferred |
| `AccountTokens:{PasswordResetMinutes,InvitationDays,EmailVerificationHours}` | 60, 7, 24 | Token lifetimes, each > 0 (email verification is reserved) |
| `RateLimiting:{ForgotPassword,ResetPassword,AcceptInvitation,InvitationCreate}` | 5 per 15 min, 5 per 15 min, 10 per 15 min, 10 per hour | Per client IP. Policies are registered; the endpoints arrive in S1.4d/e |
| `RateLimiting:PasswordChange` | 5 per 15 minutes | Per signed-in user (hashed user id), S1.6c; the Identity lockout still applies |
| `RateLimiting:{ForgotPasswordEmail,InvitationResend}` | 3 per hour, 3 per hour | Per normalized email address / per invitation; keys are kept only as SHA-256 hashes |

All rate limits count **per API instance**: with N instances a client can make up to N times the limit. Account lockout and token single use are enforced in PostgreSQL and are global.

Account-email links: `{Frontend:BaseUrl}/{bn|en}/reset-password#token=…` and `…/accept-invitation#token=…`. The token is in the URL fragment (never sent to a server by browsers) and never appears in API responses. Tokens are 256-bit random values; only their SHA-256 is stored, a new token supersedes the user's earlier unused token of the same purpose, and a token is consumed atomically once. The email language is the user's preference, else the platform default; templates (English and Bangla, text and HTML) are embedded in Infrastructure (`Email/Templates`).

### Student academic browsing cache (C.1b)

Section `StudentAcademicCache`, validated at startup. **Off by default** (`Enabled: false`); enable it only per
environment, after measuring that environment (`tests/perf/README.md`).

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `false` | Only an explicit `true` registers the cache. When off, browsing never touches Redis |
| `TtlSeconds` | `300` | Redis memory cleanup only, never a correctness guarantee (10–3600) |
| `OperationTimeoutMilliseconds` | `250` | The longest wait for one Redis call; beyond it the request reads the database (10–5000) |
| `MaxValueBytes` | `524288` | Larger values are not cached (1024–4194304) |

- **What is cached:** the visible academic rows of a class's subjects, a subject, its chapters, a chapter and its
  topics, at page size 20 only. Never authorization, never "not found". Every hit is checked again against the
  requesting Student's approved classes.
- **Invalidation:** every key includes the generation token in `platform.settings`
  (`academic.student_cache_generation`). Every academic write replaces it inside its own transaction, whether the
  cache is on or off; the API also replaces it at startup.
- **Redis down, slow or returning bad data:** the request reads the database, with the same answers. After the
  first Redis failure in a request, the rest of that request skips Redis (other requests are unaffected). An entry
  that cannot be shown (no text in the request's fallback chain, an unknown subject group) is a miss.
- **Startup rotation failure:** if PostgreSQL is unavailable when the API starts, the startup rotation is skipped (a
  warning is logged). Database changes made outside the API, such as a migration applied with the deployment, may
  then still be answered from older entries until a rotation succeeds (the next academic write, or the manual
  rotation below) or those entries expire (`TtlSeconds`). Recovery: once PostgreSQL is reachable, run the manual rotation, or restart the API.
- **Manual SQL changes to academic data** (outside the API, without a restart) must be followed by a rotation, or
  Students may see the old data until the entries expire. On the affected database only:

  ```sql
  UPDATE platform.settings SET value = to_jsonb(gen_random_uuid()::text), updated_at = now()
  WHERE key = 'academic.student_cache_generation';
  ```

  Deleting the row is also safe (the next request creates a new token). Never delete or flush Redis data to
  "invalidate": it is not needed and not sufficient.

### Production and Staging requirements

- **HTTPS only.** TLS ends at Cloudflare / the reverse proxy; the proxy must send `X-Forwarded-Proto: https` and `X-Forwarded-For`, and the API must trust it: `ForwardedHeaders__KnownProxies__0=<proxy IP>` or `ForwardedHeaders__KnownNetworks__0=<CIDR>`. Without it, the API sees every client as the proxy (one shared rate-limit bucket, wrong IPs in sessions and audit), and Antiforgery refuses to issue its `Secure` cookie on what looks like plain HTTP (`GET /auth/csrf` answers 500).
- **Secure cookies:** keep `Auth:Cookies:Secure=true` (enforced outside Development). Decide `Auth:Cookies:Domain` with the production domain.
- **Explicit origins:** `Cors__AllowedOrigins__N` must list the production frontend origins (no wildcard; the API refuses to start with one).
- **Frontend URL:** `Frontend__BaseUrl=https://<frontend host>` for the API and the Worker (required; HTTPS). Keep `Email:Delivery=Disabled` until a provider exists (`Development` is refused).
- **Secrets from the host:** `Jwt__SigningKey`, `DataProtection__Certificate__*`, connection strings. Never in `appsettings*.json`, the image or the repository.
- **Shared Data Protection:** every API and Worker instance uses the same database and certificate.
- **Migrations:** apply them with a reviewed idempotent script before starting a new version (below); the API never migrates itself.
- **Certificate rotation:** follow "Rotating the Data Protection certificate" (two phases with several instances).
- **Not ready for go-live yet:** SuperAdmin 2FA and security headers (SZ-08) are still missing, and so is a production email provider with an outbox delivered by the Worker (required before password resets and invitations can work in production; until then keep `Email:Delivery=Disabled`, and those endpoints answer `503 auth.email_unavailable`). See [security-zone.md §5.8](../docs/modules/security-zone.md#58-as-implemented-in-s14cs14e-account-tokens-email-password-reset-invitations).

Redis: `AddInfrastructure()` registers **one shared `IConnectionMultiplexer`** (singleton, created on first use, `AbortOnConnectFail = false`). If Redis is down, the app still starts, reports Redis as unhealthy and reconnects automatically. There is no cache abstraction yet; modules add one when they have a measured need (L1 academic tree first).

| Setting | Development | Production |
|---|---|---|
| Swagger UI (`Swagger:Enabled`) | on | off |
| Log format | readable console | compact JSON (one event per line) |
| Log level | Debug | Information (Microsoft: Warning) |
| CORS origins | `http://localhost:15300` (frontend dev), `http://localhost:15400` (frontend e2e) | from `Cors__AllowedOrigins__N` |
| HSTS | off | on |
| `Localization:DefaultLanguage` | `bn` (`appsettings.json`) | `Localization__DefaultLanguage`. Required (`bn` or `en`); seeds the platform default-language setting once and is the fallback while the database cannot be read |
| `Localization:RefreshIntervalSeconds` | 60 | How often the cached language settings are re-read |
| Security cookies (`Auth:Cookies:Secure`) | off (`http://localhost`) | on (required) |
| JWT signing key | user secrets | host secret store / `Jwt__SigningKey` |
| Trusted proxies (`ForwardedHeaders`) | loopback only | the deployment's proxies (required behind a proxy) |

## Build, Test, Run

All commands are run from `backend/`.

```bash
# Restore and build (warnings are treated as errors)
dotnet restore
dotnet build

# Run all tests (Docker must be running: the container tests use Testcontainers)
dotnet test

# Run only unit tests / integration tests
dotnet test tests/LearningPlatform.UnitTests
dotnet test tests/LearningPlatform.IntegrationTests
# (Testcontainers isolation and cleanup: see "Testcontainers isolation" below.)

# Run the API (http://localhost:15080, Swagger at /swagger). Profile "https" adds https://localhost:15443.
dotnet run --project src/LearningPlatform.API --launch-profile http

# Run the Worker
dotnet run --project src/LearningPlatform.Worker
```

### Testcontainers isolation (C.1d)

- **Loopback only (test-only code):** the integration tests' throwaway PostgreSQL and Redis containers are all created
  by `ContainersApiFactory` (`tests/LearningPlatform.IntegrationTests/Infrastructure/`). The factory publishes every
  container port on `127.0.0.1` only, never on all interfaces.
  - Testcontainers 4.16.0's port API has no host-IP parameter, so `WithCreateParameterModifier` sets the host IP in
    the Docker create parameters.
  - Production code, the Compose stack and the Docker daemon settings are not affected.
- **Ryuk:** Testcontainers' own cleanup container (Ryuk) has no host-IP setting in this version, and by default it
  publishes its port on all interfaces.
  - For the approved isolated verification runs (C.1d), Ryuk was disabled for that one run only, in that shell:
    `TESTCONTAINERS_RYUK_DISABLED=true dotnet test tests/LearningPlatform.IntegrationTests`.
  - The variable is **not** configured permanently. Do not persist it (user or system environment,
    `.testcontainers.properties`, runsettings or any repository file) without separate approval.
- **Cleanup when Ryuk is disabled:** each test class's factory removes its own containers when it is disposed, but an
  interrupted run (Ctrl+C, a crash, a closed terminal) can leave containers and their anonymous data volumes behind.
  - Check with `docker ps -a --filter label=org.testcontainers=true`.
  - Remove only those, together with their anonymous volumes. These commands delete only containers labelled
    `org.testcontainers=true` and the anonymous data volumes attached to them (`-v`); they touch no other container
    and no named volume.
    - Bash: `docker ps -aq --filter label=org.testcontainers=true | xargs -r docker rm -f -v`
    - PowerShell: `docker ps -aq --filter label=org.testcontainers=true | ForEach-Object { docker rm -f -v $_ }`
  - **Never** use `docker volume prune`, `docker system prune` or `docker compose down -v`; they can delete the
    project's persistent volumes (`learning-platform_*`).

### First SuperAdmin bootstrap

The first SuperAdmin is created by a one-shot command mode of the API (S1.2; rules in [security-zone.md §9.2](../docs/modules/security-zone.md#92-first-superadmin-bootstrap-d9-s1-d-implemented-in-s12)). It runs once per database: it is refused as soon as any SuperAdmin exists. It needs the migrated database (`npm run db:migrate`) and the usual Data Protection certificate; it does not need the JWT signing key. It never starts the web server.

Configuration keys: `Bootstrap:SuperAdmin:Email`, `Bootstrap:SuperAdmin:FullName`, `Bootstrap:SuperAdmin:Password` (at least 10 characters) and optional `Bootstrap:SuperAdmin:PreferredLanguage` (`bn` or `en`). Prefer environment variables of the current terminal session, so the password is never written to disk (PowerShell, from `backend/`):

```powershell
$env:Bootstrap__SuperAdmin__Email = "admin@your-domain.example"
$env:Bootstrap__SuperAdmin__FullName = "Your Name"
$env:Bootstrap__SuperAdmin__PreferredLanguage = "bn"
# Typed without echo, kept out of the shell history
$secure = Read-Host "SuperAdmin password" -AsSecureString
$env:Bootstrap__SuperAdmin__Password = [Runtime.InteropServices.Marshal]::PtrToStringBSTR([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))

dotnet run --project src/LearningPlatform.API --launch-profile http -- bootstrap-superadmin
$LASTEXITCODE

# Afterwards: remove the values from the session
Remove-Item Env:Bootstrap__SuperAdmin__Password, Env:Bootstrap__SuperAdmin__Email, Env:Bootstrap__SuperAdmin__FullName, Env:Bootstrap__SuperAdmin__PreferredLanguage
Remove-Variable secure
```

The `http` launch profile runs in Development, so the connection strings and the certificate come from user secrets as usual. User secrets also work for the bootstrap keys (`dotnet user-secrets set "Bootstrap:SuperAdmin:Email" "…"`), but then **remove the password right after the run**: `dotnet user-secrets remove "Bootstrap:SuperAdmin:Password"`. Outside Development, set the `Bootstrap__SuperAdmin__*` environment variables on the host for that one run only.

| Exit code | Meaning |
|---|---|
| `0` | SuperAdmin created (account `Active`, email confirmed); audit event `identity.superadmin_bootstrapped` |
| `1` | Unexpected error; nothing was committed (see the log) |
| `2` | Invalid configuration (missing or malformed value, unsupported language) or a password Identity rejects. A rejected password writes the failure event `identity.superadmin_bootstrap_refused` |
| `3` | A SuperAdmin already exists (whatever its status); failure event `identity.superadmin_bootstrap_refused` |

The output shows the email masked (`a***@domain`) and never the password.

### Endpoints available now

| Endpoint | Purpose |
|---|---|
| `GET /health/live` | Process is up. Always 200 while running. |
| `GET /health/ready` | Dependencies are reachable: `postgres` (EF Core `CanConnect`) and `redis` (`PING`). 200 when both are healthy, otherwise 503 with each check's status. |
| `GET /api/v1/system/info` | Versioned API smoke endpoint: name, build version, server time |
| `GET /api/v1/system/health` | Same dependency checks as `/health/ready`, as a typed `HealthReportResponse` for applications (documented in Swagger). Always 200 when the API answers; `status` is `Healthy`, `Degraded` or `Unhealthy`. Sanitized: names, states and durations only. |
| `GET /api/v1/localization` | Platform default language and the enabled languages (`bn`, `en`). Anonymous; read by the frontend's language routing |
| `GET /api/v1/auth/csrf` | Anti-forgery token for `X-CSRF-TOKEN` (and the `lp_csrf` cookie). Anonymous |
| `POST /api/v1/auth/login` | Sign in with email and password; sets `lp_at` and `lp_rt`; returns the signed-in user. Anonymous, Origin + CSRF |
| `POST /api/v1/auth/refresh` | Rotates the refresh token from `lp_rt`; `204` with new cookies, `409` when another tab just refreshed. Anonymous, Origin + CSRF |
| `POST /api/v1/auth/logout` | Revokes the caller's session; always `204`, cookies cleared. Anonymous, Origin + CSRF |
| `POST /api/v1/auth/forgot-password` | `{email}`: always the same `202` (no body); only an eligible account gets a reset email. `503 auth.email_unavailable` while email delivery is disabled. Anonymous, Origin + CSRF; 5 per IP per 15 min, 3 per address per hour |
| `POST /api/v1/auth/accept-invitation` | `{token, password}`: `204`, password set and email confirmed (role unchanged); the user then signs in. Same `400 auth.token_invalid` / `validation.failed` rules as reset. Anonymous, Origin + CSRF; 10 per IP per 15 min |
| `POST /api/v1/users/invitations` | `{email, fullName, preferredLanguage?, type}`: `201` with the invited account and `emailSent`, never the token. S1: SuperAdmin invites `AcademicAdmin` only. Session + `users.invite`, Origin + CSRF; 10 per IP per hour |
| `GET /api/v1/users` | Paged user list (filters `role`, `status`, `invitationPending`; `search` on email and name; whitelisted `sort`). Session + `users.read` (SuperAdmin only in S1) |
| `GET /api/v1/users/{id}` | One account's details; `404` when unknown, deleted or not visible. Session + `users.read` |
| `POST /api/v1/users/{id}/status` | `{status, reason?, suspendedUntil?}`: `200` with the details; a non-active status revokes every session and invalidates every outstanding reset/invitation link at once. `422` for your own account or a SuperAdmin; `403` when a non-SuperAdmin blocks or unblocks. Session + `users.manage-status`, Origin + CSRF. Details: [security-zone.md §5.9](../docs/modules/security-zone.md#59-as-implemented-in-s15-user-management-list-details-status) |
| `POST /api/v1/users/{id}/invitations/resend` | New link for a pending invitation; `202`, `404` when none. Session + `users.invite`, Origin + CSRF; 3 per invitation per hour |
| `POST /api/v1/auth/reset-password` | `{token, newPassword}`: `204`, password replaced, every session revoked, cookies cleared. `400 auth.token_invalid` for any unusable token; `400 validation.failed` (`newPassword`) when the policy rejects the password, and the link stays usable. Anonymous, Origin + CSRF; 5 per IP per 15 min |
| `GET /api/v1/me` | The signed-in user, permissions, languages and session. Requires a session |
| `GET /api/v1/me/sessions` | The signed-in user's active sessions (`isCurrent` marks this one). Requires a session |
| `DELETE /api/v1/me/sessions/{id}` | Ends one of your own sessions (`204`; your current one signs you out); `404` for any other id. Session, Origin + CSRF |
| `POST /api/v1/me/sessions/revoke-others` | Ends your other sessions; `200 {revokedSessions}`. Session, Origin + CSRF |
| `PUT /api/v1/me/password` | `{currentPassword, newPassword}`: `204` with new cookies; every other session ends and reset links are invalidated. `400 auth.password_incorrect` (counts toward lockout), `400 validation.failed`. Session, Origin + CSRF; 5 per user per 15 min |
| `POST /api/v1/users/{id}/sessions/revoke` | Ends every session of an account; `200 {revokedSessions}`. Session + `sessions.manage` (SuperAdmin), Origin + CSRF. Details: [security-zone.md §5.10](../docs/modules/security-zone.md#510-as-implemented-in-s16-sessions-and-account-security) |
| `PUT /api/v1/me/language` | The signed-in user's language (`bn`, `en`, `null`). Requires a session, Origin + CSRF |
| `GET /swagger` | Swagger UI (Development only) |

All three JSON health responses share the `HealthReportResponse` shape (`HealthEndpoints.ToResponse`). Check descriptions, exception messages and connection details are never returned; they stay in the logs.

Full endpoint reference: [docs/api/README.md](../docs/api/README.md).

Quick check:

```bash
curl http://localhost:15080/health/live
curl http://localhost:15080/api/v1/system/health
```

## Cross-cutting Behavior

- **Errors:** every error is RFC 9457 `application/problem+json` with `code`, `traceId` and `correlationId`. Unhandled exceptions go through `GlobalExceptionHandler`. FluentValidation `ValidationException` becomes a 400 with an `errors` map keyed by camelCase field name. Expected failures are returned as `Result`/`Error` and mapped by `ApiControllerBase.Problem(Error)`.
- **Request validation:** `FluentValidationActionFilter` is registered globally. Before an action runs, it validates every argument that has a registered `IValidator<T>` (validators live in Application and are registered by `AddApplication()`). Arguments without a validator are skipped. A failure produces the standard 400 `validation.failed` response above. Use cases do not re-validate request DTOs. Malformed JSON and binding errors also return `validation.failed` (ASP.NET Core model validation).
- **Authentication (S1.3):** JWT from the `lp_at` cookie only, validated with the session in PostgreSQL on every request; secure by default (fallback policy), with the anonymous list in [security-zone.md §7](../docs/modules/security-zone.md#7-authorization-sz-03-sz-04-sz-05). Origin/Referer and anti-forgery checks on every state-changing request.
- **CORS:** only the explicit origins in `Cors:AllowedOrigins`, with credentials. The API refuses to start if an entry is `*`, contains a wildcard, has a path, or isn't an `http(s)` origin. Empty entries are ignored; no origins means no CORS.
- **OpenAPI:** schemas mirror C# nullability (`SupportNonNullableReferenceTypes`, `NonNullableReferenceTypesAsRequired`), so the generated frontend types are exact. After changing a contract, regenerate them: `npm run api:types` (repository root, API running).
- **Versioning:** URL segment (`/api/v1/...`), with `api-supported-versions` reported in response headers. There is one Swagger document per version.
- **Logging:** Serilog, configured from the `Serilog` section of appsettings. Each request is logged once (method and path, never the query string), with its `CorrelationId`. `Microsoft.AspNetCore.Hosting.Diagnostics` is pinned to `Warning` in `appsettings.json` (S1.5a): its "Request starting/finished" lines contain the full URL, query string included, so a user-list search (often an email address) would otherwise be logged whenever framework logging is raised. `LogExposureTests` verifies it.
- **Localization:** the request language is `Accept-Language` (`bn` or `en`), otherwise the platform default language, and it is echoed in `Content-Language`. ProblemDetails `title`/`detail` come from `API/Resources/ErrorMessages.resx` (English) and `ErrorMessages.bn.resx`; error `code`s never change with the language. Incoming JSON strings are normalized to Unicode NFC. Business modules add their own resources from S1. Details: [localization.md §4](../docs/architecture/localization.md#4-backend-aspnet-core).
- **Correlation:** the `X-Correlation-Id` header is accepted (when safe) or generated, then echoed on the response and added to every log line.
- **Persistence:** a single `AppDbContext` (Npgsql, snake_case naming), used only inside Infrastructure. Application talks to the database only through module-specific repository and read-query interfaces implemented in Infrastructure ([Decision I3](../docs/architecture/backend-architecture.md#61-decision-i3-persistence-access-through-module-specific-interfaces-approved-2026-11-03)). `AuditableEntityInterceptor` fills `created_*`/`updated_*`. The migrations history table is `public.__ef_migrations_history`.

## EF Core Migrations

| Migration | Phase | Creates |
|---|---|---|
| `20261104040248_Platform_AddLanguagesAndSettings` | F4.2 | Schema `platform`: `languages` (seeded with `bn`, `en`) and `settings` |
| `20261105013537_Identity_Initial` | S1.1 | Schema `identity`: `roles` (the 4 fixed roles), `users` (Identity + platform columns), `user_claims`, `user_logins`, `user_tokens`, `account_tokens`, `sessions`, `refresh_tokens`, `student_profiles` (basic). Schema `audit`: `audit_logs` with an append-only trigger. `platform.data_protection_keys`. Its Down removes only these objects |
| `20261105062942_Identity_SessionSecurityStamp` | S1.3 | `identity.sessions.security_stamp_hash` (NOT NULL, 32-byte check). Hand-edited Up: existing active sessions are revoked (`security_stamp_migration`) and get the hash of their user's stamp. Down removes only the column and the check. **Required before signing in against a database** |
| `20261111173147_Identity_RolePermissions` | S2.1a | `identity.permissions` (the fixed catalog, seeded with fixed ids and delegability) and `identity.role_permissions` (empty; only AcademicAdmin and Marketing, only delegable permissions, enforced by a check constraint and a composite foreign key). Down drops only these two tables. Not used by authorization until S2.1b |

The API **never applies migrations automatically**, and since S2.1b it **refuses to start** when the permission catalog in `identity.permissions` is missing or differs from the code catalog (an unreachable database only logs a warning). Apply the migrations before starting it. Back up the database first (`pg_dump`, [infrastructure/README.md](../infrastructure/README.md)), then apply them to the local Docker database from the repository root:

```bash
npm run db:migrate
```

The `dotnet ef` tools build the API host, so they need both connection strings (user-secrets or environment variables), just like `dotnet run`. Generated migration files are marked as generated code in `.editorconfig`. The default-language row of `platform.settings` is not part of the migration: the API inserts it once from `Localization:DefaultLanguage` when it is missing.

Adding a migration for a module:

```bash
dotnet tool restore
dotnet ef migrations add <Module>_<Intent> --project src/LearningPlatform.Infrastructure --startup-project src/LearningPlatform.API --output-dir Persistence/Migrations
dotnet ef database update --project src/LearningPlatform.Infrastructure --startup-project src/LearningPlatform.API
# Production: generate a reviewed idempotent script instead of updating directly
dotnet ef migrations script --idempotent --project src/LearningPlatform.Infrastructure --startup-project src/LearningPlatform.API -o migrate.sql
```

## Upgrading the Target Framework

The solution was migrated from net8.0 to **net10.0** in step F1.1. The exact changes are recorded in `PROJECT_STATUS.md`. A future upgrade (for example, to the next LTS) follows the same steps:

1. Install the new SDK and check it with `dotnet --list-sdks`.
2. `global.json`: set `"version"` to the installed SDK.
3. `Directory.Build.props`: set `<TargetFramework>`.
4. `Directory.Packages.props`: move the Microsoft.*, EF Core, Npgsql, EFCore.NamingConventions, Asp.Versioning, Swashbuckle and Serilog packages to their matching stable lines.
5. `.config/dotnet-tools.json`: set `dotnet-ef` to the EF Core version, then run `dotnet tool restore`.
6. Run `dotnet restore`, `dotnet build` (it must report 0 warnings), `dotnet test`, and start the API and the Worker.

Lessons from the .NET 10 migration:

- Swashbuckle 10 uses Microsoft.OpenApi 2.x, where the OpenAPI model types moved from `Microsoft.OpenApi.Models` to `Microsoft.OpenApi`.
- The Asp.Versioning 10 analyzer (AV0016) rejects `AssumeDefaultVersionWhenUnspecified = true` when it has no effect, as with URL-segment versioning. Because warnings are errors, this breaks the build.
- `SequentialGuid.NewGuid()` is still used. `Guid.CreateVersion7()` is now available, and switching to it is an optional follow-up.
