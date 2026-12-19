# System Overview

## 1. Purpose

LearningPlatform is an EdTech platform for students from **Class 5 to Class 12**. At full scale it will hold:

- 1,000+ videos of about 10–12 minutes each, organized by class → subject → chapter → topic → subtopic
- Study notes, PDFs, worked examples and formula sheets
- Question banks (MCQ, CQ), quizzes, tests and examinations
- Student progress, results, mistakes and revision
- Class-wise subscriptions, payments and coupons, plus marketing referral attribution
- SuperAdmin, AcademicAdmin, Marketing and Student panels

The system must be able to scale toward **20,000+ concurrent users**. That capacity is a target that must be **proven with k6 load tests**; we do not assume it.

## 2. High-Level Architecture

```mermaid
flowchart LR
    U[Browser / Mobile Browser] -->|HTTPS| CF[Cloudflare<br/>DNS · CDN · WAF]
    CF --> FE[Next.js<br/>frontend]
    CF --> API[ASP.NET Core API<br/>modular monolith]
    FE -->|Server Components:<br/>internal HTTP| API
    API --> PG[(PostgreSQL)]
    API --> R[(Redis)]
    API -->|enqueue jobs| PG
    W[Worker<br/>Hangfire server] --> PG
    W --> R
    U -->|signed playback URL| CFS[Cloudflare Stream]
    API -->|issue signed token| CFS
```

Key points:

- **One backend deployable (API)** plus **one Worker deployable**. Both are built from the same solution. The backend is a modular monolith, not microservices.
- **Video bytes never pass through the API or the Next.js server.** The API only authorizes the request and issues a short-lived signed Cloudflare Stream token. The browser then streams directly from Cloudflare.
- **The frontend is never a security boundary.** Every protected operation is authorized by the API.
- **Backend project dependencies** follow [Master Instruction](../MASTER_INSTRUCTION.md) §5.1. They add two edges to the dependency-free `LearningPlatform.Contracts` assembly (API → Contracts, Application → Contracts), which holds the public request/response DTOs that the frontend types are generated from. Database access stays inside Infrastructure, behind module-specific interfaces. See [backend-architecture.md §4.1 and §6.1](backend-architecture.md#41-relationship-to-the-master-instruction-and-the-role-of-contracts).

## 3. Platform Zones

*Business Vision Expansion (2026-11-19): the business vision is Master Instruction Part 22. The proposed module boundaries across the zones are in [business-modules.md](business-modules.md).*

| Zone | Name | Scope | Status |
|---|---|---|---|
| 1 | Learning | Academic structure, chapter content, video learning, notes, question bank, quiz, tests, results, revision, student tools, previous exams, learning dashboard | Planned |
| 2 | Security | Users & roles, authentication, sessions, RBAC, class-based access, marketing hierarchy, audit logs, advanced security | Planned |
| 3 | Subscription | Plans, pricing, academic duration, coupons, student subscriptions, payments, access control, renewals, invoices, reports | Planned |
| 4 | Platform Management | Global settings, academic configuration, admin & feature configuration, module activation / feature flags, maintenance mode | Planned (after core zones) |
| 5 | Notification & Communication | In-app, email, SMS, templates, automated reminders, delivery tracking | Planned (after core zones) |
| 6 | Website & CMS | Public page management, dynamic sections, blog, FAQ, SEO, website media | Planned (after core zones) |
| 7 | Marketing & Commission | Referral tracking, commission rules/engine/ledger, approval, payouts, reversals, reports | **Future**: only after Zone 3 is complete and approved |
| 8 | Analytics & Reporting | Learning, academic, revenue, marketing, usage analytics | **Future** |
| 9 | Helpdesk & Support | Tickets, support team, assignment, help center, reports | **Future** |

Zone 7 is not implemented now. Zones 2 and 3 must still **store the data it will need**: the referring marketer, the coupon owner, and immutable payment and subscription transaction records. See [module-roadmap.md](../modules/module-roadmap.md).

## 4. Roles

| Role | Description |
|---|---|
| `SuperAdmin` | Full platform control, including security, subscriptions and configuration |
| `AcademicAdmin` | Manages academic structure and learning content |
| `Marketing` | Refers students and owns coupons. Has a two-level hierarchy. |
| `Student` | Consumes learning content according to their active class subscription |

**Marketing hierarchy rule:** Layer 1 and Layer 2 are **not** separate roles.

```
User.Role = Marketing
MarketingProfile.Layer = 1 | 2
MarketingProfile.ParentMarketingId = null (Layer 1) | <Layer-1 profile id> (Layer 2)
```

Only two levels are supported in the first version. A Layer 2 marketer's parent must be a Layer 1 marketer. The rule is enforced in the application **and** by database constraints ([security-zone.md](../modules/security-zone.md) §6).

**One role per user:**
- Each user has exactly one primary role (`identity.users.role_id`). There is no user-role join table.
- User, Role, Permission and RolePermission are separate concepts and tables.
- The four roles are fixed system roles; custom roles cannot be created.

**Account status:**
- The statuses are `Active`, `Suspended`, `Blocked` and `Disabled`.
- Automatic sign-in lockout is separate from the status.
- Every transition away from `Active` revokes the user's sessions immediately (as built in S1.5: `POST /api/v1/users/{id}/status`, which also invalidates every outstanding reset and invitation link; an expired suspension allows sign-in again while the status stays `Suspended`).

**Who creates accounts (secure email invitations only; S1.4e implements SuperAdmin → AcademicAdmin, the rest follows with S3/S4; *superseded in part 2026-11-19 (BV-1): Students may also self-register*):**
- SuperAdmin invites AcademicAdmin and Marketing Layer 1.
- Marketing Layer 1 invites Layer 2.
- Marketing Layer 1 and Layer 2 invite Students.
- Layer 2 invites no Marketing accounts.
- ~~**No Student self-registration.**~~ **Superseded 2026-11-19 (BV-1):** public Student self-registration is allowed (Student role only, email verification mandatory, risk-based abuse controls, guardian step behind legal gate LG-1); invitations and Admin-created accounts remain. See [student-access-and-registration.md](student-access-and-registration.md).
- SuperAdmin and AcademicAdmin do not invite Students at this stage.

**Class access:**
- SuperAdmin has every class.
- AcademicAdmin and Marketing users only have explicitly assigned classes (after L1).
- **Students (revised 2026-11-19):** only their *approved* classes (possibly several). A declared class grants nothing. Premium content additionally needs an active subscription entitlement for that class (P3), checked independently.

**Language:**
- Every experience is available in Bangla (`bn`) and English (`en`); see [localization.md](localization.md).
- Language never affects authorization, permissions or subscription access.

## 5. Frontend Experiences

| Experience | Route area | Rendering |
|---|---|---|
| Public website | `/`, `/about`, `/classes`, `/courses`, `/pricing`, `/demo-lessons`, `/contact` | SSG/ISR + SSR, with full SEO metadata, sitemap, robots and structured data |
| Student panel | `/student/...` | Authenticated. Server Components for initial data, Client Components for interaction. |
| Admin panel | `/admin/...` | Authenticated. Data tables, filters, forms. Menu shown according to the user's role (SuperAdmin or AcademicAdmin). |
| Marketing panel | `/marketing/...` | Authenticated. Dashboard, students, Layer 2 management, referrals, coupons. |

Menu visibility is a UX convenience only. **Authorization is enforced by the backend.**

## 6. Environment Variable Naming Conventions

| Scope | Convention | Examples |
|---|---|---|
| Backend (.NET) | `Section__SubSection__Key` in PascalCase with a double underscore. This maps directly onto `appsettings.json` sections and the Options pattern. | `ConnectionStrings__Postgres`, `Jwt__SigningKey`, `Video__CloudflareStream__ApiToken`, `Cors__AllowedOrigins__0`; planned: `Auth__Cookies__Domain`, `Auth__Cookies__Secure`, `Localization__DefaultLanguage` (first-start seed for the platform setting), `Bootstrap__SuperAdmin__Email` (bootstrap command only, user-secrets/env); S1.4: `Frontend__BaseUrl` (email links; required, HTTPS outside Development), `Email__Delivery` (`Disabled` or, in Development only, `Development`), `AccountTokens__*` |
| Frontend, server-only | `UPPER_SNAKE_CASE`, no prefix. Readable only on the Next.js server. | `API_INTERNAL_URL` |
| Frontend, browser-exposed | `NEXT_PUBLIC_` + `UPPER_SNAKE_CASE`. Embedded in the JS bundle at build time, so it must never contain a secret. | `NEXT_PUBLIC_API_BASE_URL`, `NEXT_PUBLIC_SITE_URL` |
| Docker / infrastructure | `UPPER_SNAKE_CASE`, prefixed by service | `POSTGRES_DB`, `POSTGRES_USER`, `REDIS_PORT` |
| Built-in platform vars | Keep the vendor's name | `ASPNETCORE_ENVIRONMENT`, `ASPNETCORE_URLS`, `NODE_ENV` |

Rules:

1. `.env.example` is the single documented template. Every new variable is added there, with a comment, in the same change that introduces it.
2. Real `.env` files and production secrets are never committed. In production, secrets come from the hosting platform's secret store.
3. Backend settings must fail fast when required configuration is missing.
   - **Current (F1, F3):** `AddInfrastructure()` checks `ConnectionStrings:Postgres` and `ConnectionStrings:Redis` manually and throws at startup if either is empty, in both the API and the Worker. `Cors:AllowedOrigins` and `Swagger:Enabled` are read directly from configuration and have safe defaults (no origins; Swagger off).
   - **As built in S1.3–S1.4:** `Jwt` and `RateLimiting` (API) and `DataProtection`, `Frontend`, `Email` and `AccountTokens` (API and Worker) are checked when the host starts; an invalid value stops it without echoing secrets.
   - **Rule for new settings sections (from S1 onward, e.g. `Jwt`, `Redis`, `Cloudflare`, `Hangfire`):** bind each one to a strongly-typed `Options` class with `AddOptions<T>().Bind(...).ValidateDataAnnotations()` (or a validator) and `.ValidateOnStart()`.
4. Frontend environment access goes through one typed module (`src/config/env.ts`) that validates the values with Zod. Components do not read `process.env` directly.
5. Environment names: `Development`, `Staging`, `Production`.

## 7. How Next.js and ASP.NET Core Communicate

### 7.1 Transport

- **REST over HTTPS + JSON.** The API is versioned in the URL path (`/api/v1/...`).
- **Production (single host, approved; S2.8 decision G1, confirming S1.7 and S2.7 D-D):** both applications are served from **one public host**:
  - `https://<domain>`: Next.js
  - `https://<domain>/api/...`: ASP.NET Core API (a reverse proxy routes `/api/*` to the API and everything else to Next.js)

  The API's authentication cookies are `Secure`, `HttpOnly` and host-only (no `Domain` attribute), so the browser sends them to the host that serves both the pages and the API, and the Next.js server receives them for server-side reads. The real domain is not decided yet. Deployment details: §7.6.
- During local development, the frontend dev server runs on `http://localhost:15300` (`PORT`), the Playwright e2e server on `http://localhost:15400` (`E2E_PORT`), and the API on `http://localhost:15080`. The defaults are defined in `frontend/scripts/ports.mjs`; see `frontend/README.md` "Ports". The API's CORS policy allows the configured frontend origins **with credentials**, an explicit list with no wildcard. From Step 5 it lists both the dev and the e2e origin.

### 7.2 Two call paths

| Caller | Base URL | Credential handling |
|---|---|---|
| **Next.js Server Components / Route Handlers / Server Actions** | `API_INTERNAL_URL` when set (private network URL inside Docker or hosting), otherwise `NEXT_PUBLIC_API_BASE_URL` | Forward the incoming request's auth cookie (`lp_at`) to the API as a `Cookie` header, plus `Accept-Language`. Server-side calls are reads; state changes go through the browser client with the anti-forgery token |
| **Client Components (browser)** | `NEXT_PUBLIC_API_BASE_URL` | `fetch(..., { credentials: "include" })`. The browser sends the `HttpOnly` cookie automatically, so tokens are never readable from JavaScript. |

### 7.3 Authentication flow (Security Zone S1; full design in [security-zone.md](../modules/security-zone.md) §5)

1. **CSRF token first.** The browser first obtains an anti-forgery token: `GET /api/v1/auth/csrf`. Every state-changing request sends it as `X-CSRF-TOKEN`, and the API also validates `Origin`/`Referer` against the allowed origins. CORS alone is never treated as CSRF protection.
2. **Login.** The user submits credentials to `POST /api/v1/auth/login`. Identity checks the password and the lockout state; failures return one generic error.
3. **Cookies.** The API sets a short-lived **access token** (JWT, 15 min, cookie `lp_at`: `HttpOnly`, `Secure`, `SameSite=Lax`, `Path=/`) and a rotating **refresh token** (opaque, 14 days, cookie `lp_rt`: `HttpOnly`, `Secure`, `SameSite=Strict`, `Path=/api/v1/auth`). The JWT carries the session id (`sid`) and role; permissions are resolved on the server.
4. **Refresh.** When an API call returns `401`, the frontend calls `/api/v1/auth/refresh` once (one refresh at a time across tabs), then retries. Rotation is atomic, and a reused refresh token revokes the session. `409 auth.refresh_in_progress` means another tab just refreshed: retry the original request. If the refresh fails (`401 auth.session_invalid`), the user is redirected to the login page. The CSRF token is fetched again after sign-in and sign-out, and once more on `403 auth.csrf_invalid`. (API implemented in S1.3; frontend in S1.7.)
5. **Sessions.** Sessions are recorded server-side and checked on every request, so revocation (logout, sign out other sessions, admin revoke, status, password or role change) takes effect immediately. As built in S1.6: the session list and revocation endpoints and the password change, which ends every session and issues a new one for the current browser (security-zone §5.10).
6. **2FA.** SuperAdmin sign-in requires a TOTP code (SZ-08).
7. **Route guards.** Next.js `proxy.ts` (Next 16's name for `middleware.ts`) performs only a **coarse** redirect for route areas. Panel layouts confirm the session and role through `GET /api/v1/me`. Real authorization happens in the API.

### 7.4 Contract synchronization

- The API publishes an OpenAPI document (Swagger) per version.
- The frontend generates TypeScript types from that document (`openapi-typescript` → `frontend/src/lib/api/schema.ts`) with `npm run api:types` while the API runs in Development. The generated file is committed, and regeneration is deterministic. The schemas mirror C# nullability, so non-nullable members are required, non-null properties in TypeScript.
- **Rule:** any backend change to a request/response DTO must be followed in the same module by regenerating the frontend types and updating the affected services, hooks, forms and UI. A type error after regeneration is the signal that frontend code needs to change.

### 7.5 Cross-cutting headers

| Header | Direction | Purpose |
|---|---|---|
| `X-Correlation-Id` | request → response | Sent by the frontend server when available. The API accepts it if it is safe (at most 64 characters, `[A-Za-z0-9._-]`), otherwise generates one. It is logged on both sides, echoed in the `X-Correlation-Id` response header (exposed via CORS), and included in every error body as `ProblemDetails.correlationId`. This is separate from `ProblemDetails.traceId`, which is the W3C trace ID. |
| `Idempotency-Key` | request | Required on payment-initiation and other non-repeatable POSTs |
| `Accept-Language` | request | `bn` or `en` (implemented in F4), set explicitly by both API clients from the current interface language. The API echoes the language used in `Content-Language`. Selects the language of API messages (ProblemDetails `title`/`detail`, validation text) and the requested content language. Never used for authorization |
| `X-CSRF-TOKEN` | request | From S1: anti-forgery token on every state-changing request (cookie authentication) |

### 7.6 Production deployment (S2.8 decisions, 2026-11-13; not implemented yet)

**Approved architectural decisions** (owner, 2026-11-13):

- **G1 Single host:** the frontend is served at `https://<domain>` and the API at `https://<domain>/api/...` (same origin; it confirms the S1.7 decision in frontend-architecture §5.1 and S2.7 D-D). The real domain is not decided yet and must not be invented in code or documentation. Cookies stay host-only (`Auth:Cookies:Domain` unset).
- **G3 Trusted proxies:** Cloudflare → origin reverse proxy → API (and Next.js). The origin proxy accepts traffic only from Cloudflare's published address ranges, and **sets (overwrites)** `X-Forwarded-For` from the verified `CF-Connecting-IP` value and `X-Forwarded-Proto` from the TLS state; it never forwards client-supplied forwarding headers. The API trusts only the origin proxy (`ForwardedHeaders:KnownProxies`/`KnownNetworks`; it already uses the last hop only, `ForwardLimit = 1`). Direct access to the origin (bypassing Cloudflare) is blocked or otherwise securely controlled.
- **G4 One HSTS source per response:** `/api/*` responses keep the API's own HSTS (`UseHsts`: `max-age=31536000`, no `includeSubDomains`, no `preload`); the edge supplies the same value for every frontend route. No response may carry two HSTS headers (so the edge must not add HSTS to `/api/*`). The value stays as approved (S2.7 D4).

**Production configuration checklist (G6)**: every value comes from the hosting platform's secret store or environment (never from `appsettings*.json`); `<domain>` is the decided public host.

| Setting | Production value | Notes |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` | Swagger stays off (`appsettings.Production.json`); HSTS active |
| `Cors__AllowedOrigins__0` | `https://<domain>` | The only frontend origin; also the Origin/Referer check's allowed origin. No wildcard, no `http://` |
| `Frontend__BaseUrl` | `https://<domain>` | Account-email links; HTTPS is required outside Development |
| `Auth__Cookies__Secure` | `true` (the default) | The API refuses to start with `false` outside Development |
| `Auth__Cookies__Domain` | unset | Host-only cookies (G1) |
| `ForwardedHeaders__KnownProxies__0` / `ForwardedHeaders__KnownNetworks__0` | the origin reverse proxy's private address or network only | Never Cloudflare's ranges and never a public network (G3) |
| `ConnectionStrings__Postgres`, `ConnectionStrings__Redis`, `Jwt__SigningKey`, `DataProtection__Certificate__*` | production secrets | Secret store only |
| `NEXT_PUBLIC_API_BASE_URL` | `https://<domain>` | Build time (inlined into the browser bundle); also the CSP `connect-src` origin; an invalid value fails the build |
| `NEXT_PUBLIC_SITE_URL` | `https://<domain>` | Metadata base for absolute URLs |
| `API_INTERNAL_URL` | the API's private address (for example inside the hosting network) | Server-only; Next.js Server Components use it to reach the API |
| `LOCALE_FALLBACK` | the initial platform default language (`bn` or `en`) | Server-only; required |
| `FRONTEND_CSP_MODE` | unset (enforce) | Build-time, server-only; `report-only` only as the emergency rollback (rebuild and redeploy) |

**Deployment requirements, not implemented yet** (they belong to the separate **Deployment Readiness** milestone, which needs its own approval): Dockerfiles for the API, Worker and frontend; the origin reverse proxy (routing `/api/*` to ASP.NET Core and everything else to Next.js, Cloudflare-only ingress, the forwarding-header rules of G3, edge HSTS for frontend routes per G4); the staging environment; blocking direct origin access.

**Checks that still require staging or production (Deployment Readiness milestone):** HTTPS at the edge (redirects, TLS, HSTS exactly once with the approved value on frontend and API responses); Cloudflare features that inject scripts or rewrite HTML are off (Rocket Loader, Zaraz, Web Analytics / Browser Insights injection, email obfuscation, Automatic HTTPS Rewrites, Workers, header transforms) and no security header is added, removed, duplicated or rewritten at the edge; the real client IP reaches the API (per-client rate limits, audit and session IPs); every security header exactly once on the representative responses; the deployed enforced CSP and the rollback procedure (on staging only); then the `upgrade-insecure-requests` decision. Production deployment stays unapproved until these checks pass and the owner explicitly approves it.

## 8. Non-Functional Principles

- **Performance:** paginate every list, index according to real query patterns, use Redis only for measured hot paths, and avoid chatty APIs by shaping endpoints around screens where it matters.
- **Security:** secure-by-default authorization, RBAC with permissions, class and ownership scope checks in the API (out-of-scope records return 404), anti-forgery tokens for cookie authentication, append-only redacted audit logs, account lockout, rate limiting on authentication and payment endpoints, mandatory 2FA for SuperAdmin, WAF at Cloudflare.
- **Localization:** Bangla and English throughout; interface text from resources, content in translation tables; see [localization.md](localization.md).
- **Observability:** structured logs (Serilog, JSON), correlation IDs, health checks (`/health/live`, `/health/ready`).
- **Scalability:** a stateless API (no in-memory session state) so instances can scale horizontally behind Cloudflare. Background work runs in the Worker. Video delivery is offloaded to Cloudflare Stream.
