# Frontend Architecture

## 1. Stack

- **Next.js 16** (App Router, Turbopack, Cache Components), **React 19**, **TypeScript 6.0** (`strict: true`)
- **Tailwind CSS v4** (CSS-first configuration, no `tailwind.config`) + **shadcn/ui** (Radix primitives; components copied into the repo and owned by us) + **Lucide** icons
- **Zod** for environment validation now, and form schemas later
- **next-intl** for Bangla/English interface localization (implemented in F4; [localization.md](localization.md))
- **TanStack Query** for client-side server state (mutations, polling, cache invalidation): *added with API integration*
- **React Hook Form** for forms: *added with the first real form (S1)*
- **openapi-typescript** for API types generated from the backend's OpenAPI document: *added with API integration*
- **ESLint** (flat config, `eslint-config-next`) and **Prettier** (+ Tailwind class sorting)
- **Playwright** for end-to-end tests (smoke suite since F2)

Installed versions and commands: [frontend/README.md](../../frontend/README.md). F2 status: `PROJECT_STATUS.md`.

## 2. Folder Structure (`frontend/`)

Items marked *(later)* do not exist yet; they arrive with the step named.

```
frontend/
├── public/
├── src/
│   ├── app/
│   │   ├── [locale]/            # Every page, prerendered once per language (bn, en)
│   │   │   ├── (public)/        # Public website, SEO pages (SSG/ISR/SSR), URLs /bn/..., /en/...
│   │   │   │   ├── page.tsx     # Home
│   │   │   │   ├── about/ classes/ courses/ pricing/ demo-lessons/ contact/   (later, with their modules)
│   │   │   │   └── layout.tsx   # Public header/footer
│   │   │   ├── (auth)/          # login, forgot-password, reset-password; accept-invitation (S1). The F2 register page stops offering sign-up in S1 (invitation-only accounts; superseded 2026-11-19, BV-1: Student self-registration in SZ-09)
│   │   │   ├── student/         # Student panel   -> PanelShell area="student" (URL /student, no prefix)
│   │   │   ├── admin/           # Admin panel     -> PanelShell area="admin"
│   │   │   ├── marketing/       # Marketing panel -> PanelShell area="marketing"
│   │   │   ├── dev/             # Development-only pages (/dev/health)
│   │   │   ├── [...rest]/       # Unknown paths → localized 404
│   │   │   ├── layout.tsx       # The only root layout: <html lang>, fonts, metadata, providers
│   │   │   ├── providers.tsx    # Client provider composition root
│   │   │   └── loading.tsx  error.tsx  not-found.tsx
│   │   ├── sitemap.ts robots.ts # (later) panels already set `robots: noindex` in their layouts
│   │   └── global-error.tsx     # Last-resort boundary, both languages
│   ├── components/
│   │   ├── ui/                  # shadcn/ui primitives (Button, Input, Dialog, Table ...)
│   │   ├── layouts/             # PanelShell, PanelNav, PanelTopbar, PanelBreadcrumbs, Public header/footer, SiteLogo
│   │   └── shared/              # PageHeader, EmptyState, ErrorState, LoadingState, LoadingSkeleton, FormField ...
│   ├── features/                # One folder per business module
│   │   └── <module>/
│   │       ├── api/             # Typed API functions for this module
│   │       ├── hooks/           # TanStack Query hooks (useClasses, useCreateClass)
│   │       ├── components/      # Module-specific UI
│   │       ├── schemas/         # Zod schemas for forms
│   │       └── types.ts         # Module types derived from generated API types
│   │       (small features keep flat files instead: e.g. account/ and roles/ with api.ts, queries.ts, schemas.ts, components/)
│   ├── hooks/                   # Shared hooks used by several features
│   ├── services/                # Cross-feature services that belong to no single module
│   ├── types/                   # Shared types
│   ├── lib/
│   │   ├── api/
│   │   │   ├── client.ts        # createApiClient() core (request policy, at most one retry) + browser client with CSRF and refresh (S1.7a)
│   │   │   ├── server.ts        # Server clients (server-only): anonymous `serverApiClient`; read-only `authenticatedServerApiClient` forwarding `lp_at` with no-store (S1.7a)
│   │   │   ├── errors.ts        # ApiError type and helpers mapping `code` and `errors` to UI
│   │   │   └── schema.ts        # GENERATED from OpenAPI (`npm run api:types`). Do not edit by hand.
│   │   ├── auth/                # roles.ts; S1.7a: constants, csrf (in-memory token), refresh (Web Locks coordinator), browser-auth (request policy), forwarded-cookie; S1.7b: return-to (validated return paths), session.server (getCurrentUser, requirePanel), session-ended
│   │   └── query-client.ts      # TanStack Query defaults (S1.7a)
│   ├── i18n/                    # locales, paths, next-intl request config, named formats, Link helper
│   ├── config/
│   │   ├── site.ts              # Brand name (not translated); site copy lives in the message catalogs
│   │   ├── env.ts               # Zod-validated browser-safe env access
│   │   ├── env.server.ts        # Zod-validated server-only env access
│   │   └── navigation.ts        # Menu definitions per area
│   ├── styles/globals.css       # Tailwind v4 @theme, design tokens (CSS variables), base styles
│   ├── instrumentation.ts       # Startup configuration check (LOCALE_FALLBACK)
│   └── proxy.ts                 # Language routing and the lp_locale cookie (F4); the S1 coarse session redirect is added here. Next 16 renamed middleware.ts to proxy.ts.
├── messages/{bn,en}/            # Message catalogs, one JSON file per namespace
├── tests/e2e/                   # Playwright, in both languages (support/ shared helpers)
├── tests/unit/                  # Logic tests in Node with the Playwright runner (`npm run test:unit`, S1.7a)
└── ...config files
```

`cn()` comes from the `cn` package that shadcn/ui now uses directly, so there is no local `lib/utils.ts`.

## 3. Rendering Strategy

| Area | Strategy |
|---|---|
| Public marketing pages | Static generation with ISR (`revalidate`), using `generateMetadata`, JSON-LD structured data, `sitemap.ts` and `robots.ts` |
| Public catalog (classes, courses, pricing) | Server Components fetching public API endpoints, revalidated on a time interval or on demand |
| Student, Admin and Marketing panels | Dynamic (per-user). Server Components load the first view's data. Client Components handle interaction, filtering and mutations through TanStack Query. |
| Video player | Client Component. Obtains a signed playback token from the API and plays directly from Cloudflare Stream. |

Default to **Server Components**. Add `"use client"` only to the leaf components that need state, effects or browser APIs.

## 4. API Integration

- All HTTP calls go through `lib/api/client.ts` (browser) or `lib/api/server.ts` (server). Components never call `fetch` directly against the API.
- Request and response types come from the **generated** `schema.ts`. When the backend contract changes, run `npm run api:types` (API running) and fix the resulting type errors.
- Endpoint functions take the client as a parameter, so one function serves both sides: `getSystemHealth(serverApiClient)` in Server Components and `getSystemHealth(apiClient)` in the browser. Cross-module endpoints live in `services/` (for example `services/system.ts`); module endpoints live in `features/<module>/api/`.
- `API_INTERNAL_URL` is optional; the server client falls back to `NEXT_PUBLIC_API_BASE_URL`.
- **Server state** (S1.7a) is held by TanStack Query. `app/[locale]/providers.tsx` creates one `QueryClient` per page load with `useState(createQueryClient)`, so it is never shared between requests or users. The defaults (`lib/query-client.ts`):
  - **Queries** retry only transient failures (no response, 5xx), at most twice. A 4xx is final: a `401` has already had its one refresh in the API client.
  - **Mutations** never retry automatically; a state change is sent again only by the user.
  - Server Components still load a page's first data; client components use query hooks for interaction and mutations.
- Development-only diagnostics live under `app/dev/` (`/dev/health`). They return 404 in production builds unless `ENABLE_DEV_PAGES=true` is set at build time.
- The error path: the client parses `application/problem+json` into a typed `ApiError { status, code, title, detail, errors, traceId, correlationId }`.
  - Field errors (`errors`) are mapped into React Hook Form with `setError`.
  - Known `code` values map to friendly messages, for example `subscription.required` shows an upgrade prompt.
  - Unknown errors show a generic message plus the `correlationId`, for support. It matches the API's log lines.
- **No fake data.** If a screen needs data, the module implements the real backend endpoint. Demo/seed data comes only from clearly-labelled backend seeders.

## 5. Auth Handling on the Frontend (from S1; design in [security-zone.md](../modules/security-zone.md) §5)

**The backend is the only security boundary.** Everything below is plumbing and user experience. The API authenticates and authorizes every request (session check against PostgreSQL, roles, permissions, CSRF and Origin checks). The frontend never decides what a user may do.

Implemented: the CSRF, refresh and server-forwarding foundation (S1.7a); sign-in, the silent session resume, the proxy redirect, the panel guards, the user menu with sign-out and the saved language preference (S1.7b, see §5.2); forgot password, password reset and invitation acceptance (S1.7c, see §5.3); the Profile › Security pages (S1.7d, see §5.4).

- **Tokens:** they live in `HttpOnly` cookies set by the API (`lp_at`, `lp_rt`). JavaScript never reads them, and they are never in `localStorage`, `sessionStorage`, URLs, logs or response bodies.
- **Request policy (S1.7a):** `createApiClient` accepts a `RequestPolicy` with three hooks:
  - `headers` before each attempt;
  - `succeeded` after a 2xx;
  - `shouldRetry` once after a failure.

  The client itself guarantees **at most two sends per request**: the retry's failure is always thrown. An aborted request is never retried. The browser `apiClient` uses the policy from `lib/auth/browser-auth.ts`. The CSRF and refresh calls go through a second client without it, so they can never recurse.
- **Anti-forgery token (S1.7a, `lib/auth/csrf.ts`):**
  - Fetched from `GET /api/v1/auth/csrf` on first need; concurrent requests share one fetch.
  - Kept **only in memory** (a closure variable); a reload simply fetches a new one. Outside the browser no token is ever fetched or held, because module state on the server would be shared by every request.
  - Sent as `X-CSRF-TOKEN` on `POST`/`PUT`/`PATCH`/`DELETE`, never on reads.
  - The token is bound to the caller, so it is dropped whenever the caller may have changed: after a successful sign-in, sign-out, refresh, password reset, invitation acceptance, password change or `DELETE /me/sessions/{id}`. A fetch that started before the token was dropped is discarded.
  - On `403 auth.csrf_invalid` the token is dropped and the request is sent **once more** with a new token. Other `403`s (`auth.origin_invalid`, forbidden) are never retried.
- **Refresh (S1.7a, `lib/auth/refresh.ts`):** a `401` from any endpoint outside `/api/v1/auth/` triggers one coordinated `POST /api/v1/auth/refresh`, with its own CSRF token. If it succeeds, the original request is sent once more. Auth endpoints never trigger a refresh, so a failed sign-in is never masked.
  - **One refresh at a time per tab:** concurrent `401`s share the running refresh.
  - **Across tabs:** the refresh runs under the Web Lock `lp-auth-refresh` (`navigator.locks`). Without Web Locks, or if the lock manager fails, the in-tab coordination still applies, and a second refresh is never sent when the first one already ran.
  - **`409 auth.refresh_in_progress`:** waits 250 ms, then 750 ms, retrying in between; at most three refresh requests. A refresh rejected with `auth.csrf_invalid` gets one new token.
  - **Outcome** (`refreshed`, `session_invalid` or `failed`): available to callers through `browserAuth.session.refresh()`, which the login page's silent refresh uses (S1.7b). On failure the original `401` is returned to the caller. A query or mutation that ends with that `401` in a panel sends the user to the login page with `resume=0` (S1.7b: `lib/auth/session-ended.ts`, wired into the query client); a failed sign-in (`auth.invalid_credentials`) never does.
- **Server Components (S1.7a, `lib/api/server.ts`):** `authenticatedServerApiClient` is for authenticated reads (`getMe(authenticatedServerApiClient)` in the panel layouts' `requirePanel`, S1.7b).
  - **Read-only by type:** it only has `get`. State changes go through the browser client with CSRF.
  - **Only `lp_at` is forwarded,** as `Cookie: lp_at=…`, and only when it is a well-formed compact JWS of at most 4,096 characters (`lib/auth/forwarded-cookie.ts`). This prevents header and cookie injection. A caller's own `Cookie` header is dropped. `lp_rt` is never forwarded: the API scopes it to `/api/v1/auth`, so the Next.js server does not even receive it. `lp_csrf` and `lp_locale` are never forwarded either.
  - **Every call is `cache: "no-store"`,** whatever the caller passes, so one user's response is never stored in the Next.js data cache or served to another request. Responses are API DTOs, never tokens.
  - **Request time only:** each call starts with `await connection()`, which never resolves during a prerender (the build, or Next's runtime prerender for prefetches). So no per-user read, cookie access or per-request value such as the correlation id happens while prerendering.
  - **Anonymous public reads** keep using `serverApiClient`, which forwards no cookies.
  - **Panel guards (S1.7b):** see §5.2.
- **`proxy.ts`** (Next 16's name for `middleware.ts`): the language routing (F4) and, from S1.7b, the coarse session redirect of the role panels (§5.2). This is a UX convenience, not security.
- **Menus** are built from `config/navigation.ts`, filtered by role or permission. Hidden menu items are **not** a security measure. The API enforces every rule.
- **Language** never changes what a user may see; it only changes how it is presented.

### 5.1 Production topology (approved in S1.7; documentation only)

The approved deployment layout (confirmed by S2.8 decision G1, 2026-11-13) serves the frontend and the API from **one public host**: `https://<domain>` and `https://<domain>/api/...`; the domain is not decided yet. Deployment configuration checklist and trusted-proxy rules: [system-overview.md §7.6](system-overview.md#76-production-deployment-s28-decisions-2026-11-13-not-implemented-yet). A reverse proxy in front of both sends `/api/*` to ASP.NET Core, and everything else to Next.js.

- **Cookies stay host-only:** `Auth:Cookies:Domain` is not set, so no parent-domain cookie is ever issued. Because the browser sends `lp_at` to the same host that serves the pages, the Next.js server receives it for server-side reads. Subdomains never see the cookies.
- **`NEXT_PUBLIC_API_BASE_URL` is that public host;** `API_INTERNAL_URL` is the private address the Next.js server uses to reach the API.
- **Local development:** the frontend and the API run on different ports of `localhost`. Cookies are per host, not per port, so the same rules apply without a proxy.
- Nothing in the deployment configuration has been changed; this records the decision for the deployment step.

### 5.2 Sign-in, session resume and panel guards (S1.7b)

All of this decides what is **shown**, never what is **allowed**: the API authorizes every request.

- **Proxy redirect (`proxy.ts`):** a request for `/student`, `/admin` or `/marketing` (with or without a language prefix) **without the `lp_at` cookie** gets `307` to `/{locale}/login?returnTo=<panel path and query>`.
  - **Language:** the prefix, otherwise the cookie, otherwise the platform default (the panel rules: never `Accept-Language`). A prefixed URL also stores its language.
  - **A hint only:** a present `lp_at` passes even when invalid, because the layout asks the API. `/dev` is not a role panel. An over-long query string is dropped, keeping the panel path.
  - **Return path for the server guard:** panel rewrites carry the visible path in the `x-lp-return-to` request header, which the proxy always overwrites; a client cannot set it.
- **Panel guards (`lib/auth/session.server.ts`):** each panel layout calls `requirePanel(area)`.
  - `getCurrentUser()` calls `GET /api/v1/me` through `authenticatedServerApiClient`: only `lp_at` is forwarded, the call is `no-store`, and React `cache` deduplicates it per request.
  - **`401`:** redirect to the login page with the validated return path and `resume=0`. The server cannot refresh, and an access cookie the API rejects means the session ended.
  - **Another role:** redirect to that role's panel home (`/student`, `/admin` for SuperAdmin and AcademicAdmin, `/marketing`).
  - **Other failures** (API down, 5xx): thrown to the route's error boundary, so an outage never looks like a sign-out. An unknown role is a contract error, and errors the same way.
  - **Rendering:** the layouts read cookies, so they render per request inside the `[locale]/loading.tsx` Suspense boundary, as Cache Components requires. The build shows the panels as partial prerenders (a static shell without user data, plus streamed per-request content), and the responses are `private, no-store`. Cache Components stays enabled. Server Components never set cookies.
- **Return paths (`lib/auth/return-to.ts`):** `returnTo` is untrusted. Only same-origin panel paths are accepted: one leading `/`, a panel as the first segment after URL normalization, no backslash, control character or scheme, at most 2,048 characters. The hash is dropped. After sign-in, a return path in another role's panel falls back to the role's home. This prevents open redirects.
- **Login page (`features/auth/components/login-form.tsx`):** a static, prerendered shell. The form reads `returnTo`/`resume` with `useSearchParams` inside a Suspense boundary.
  - **Silent resume:** with a valid `returnTo` and without `resume=0`, the page first runs **one** coordinated refresh (`browserAuth.session.refresh()`), at most once per page load. On success it calls `GET /me` and loads the target; otherwise it shows the form.
  - **Loop prevention:** a resumed target carries the one-time marker `lp_resumed=1`. If the proxy then still finds no `lp_at` (the cookie cannot reach the server), it sends the user to the form with `resume=0` instead of resuming again; with the cookie, it removes the marker with a redirect. A failed refresh never redirects. The result: at most one automatic refresh per visit.
  - **Sign-in:** React Hook Form with a Zod schema whose messages are localized (`auth.validation`). The email format check runs only in the browser, before any request. Then `POST /auth/login`.
    - **Errors:** every API failure `auth.invalid_credentials` is one generic message, exactly like the API, so nothing reveals whether an account exists. `429`, CSRF/Origin and transport failures have their own messages; API field errors are shown on the fields. The password is cleared after a failure.
    - **Success:** the query cache is replaced and `["me"]` seeded. The CSRF token is dropped by the API client. The browser then does a full page load of the landing path in the user's `effectiveLanguage` (`/{language}{path}`: the proxy stores the language and redirects to the unprefixed panel URL), so the server renders with the new cookie.
  - The remember-me checkbox is gone (D-10).
- **User menu (`features/auth/components/user-menu.tsx`, in every panel's top bar):**
  - **Shows** the name, email and role label. User data is marked `translate="no"`. The data comes from `useCurrentUser`, seeded with the server's `GET /me` and refetched when stale.
  - **Sign-out:** `POST /auth/logout`; on success the query cache is cleared and the browser loads `/{locale}/login`. If it fails, a dialog says the user is **still signed in** and offers a retry; the CSRF token is dropped.
  - **Back/forward cache:** a panel restored from it reloads, so "Back" after signing out goes through the session check again.
- **Language (S1-H):** after sign-in, `effectiveLanguage` applies (above). In the panels, the language switcher first saves the choice with `PUT /api/v1/me/language` (with the CSRF token), then loads the page in the new language. Saving is best effort: if it fails, the language still changes for this browser. Public pages do not know the session and keep the F4 behavior.
- **`/register`:** a localized page explaining that accounts are created by invitation (S1-E). It is linked from the login page only. The header, footer, mobile menu and home page no longer link to sign-up; their buttons lead to sign-in.
- **Tests:** the signed-in e2e tests run against a test-only `node:http` stub API (`tests/e2e/support/stub-api.mjs`, started by `playwright.config.ts`; see `frontend/README.md`). It mirrors the cookie, CSRF and Origin contract and logs the requests it receives, including the Next.js server's own `GET /me`.

### 5.3 Forgot password, reset password and invitation acceptance (S1.7c)

The pages call the existing S1.4 endpoints through `services/auth.ts` and the browser `apiClient`: the CSRF token, its single retry on `auth.csrf_invalid`, no refresh for `/api/v1/auth/*`, and the token dropped after a successful reset or acceptance (S1.7a).

- **`/{locale}/forgot-password`** (`forgot-password-form.tsx`): `POST /auth/forgot-password {email}`. The API answers `202` whether or not the address has an account, so **every accepted request shows the same confirmation**; it never says whether an account exists. `503 auth.email_unavailable` (the same for every request while email is off), `429`, CSRF and network failures have their own messages, and the form stays.
- **`/{locale}/reset-password`** and **`/{locale}/accept-invitation`** (one shared `token-password-form.tsx`): a new password and its confirmation. The client mirrors the API's policy (10–512 characters, never trimmed) and the API's field errors are shown on the field.
  - **Reset:** `POST /auth/reset-password {token, newPassword}`. Success (`204`) means the API revoked every session and cleared this browser's cookies. The page clears the query cache and offers **Log in**; it never signs the user in.
  - **Invitation:** `POST /auth/accept-invitation {token, password}`. Success (`204`) creates **no session**; the page offers **Log in**.
  - **`400 auth.token_invalid`** (unknown, expired, used or superseded, never distinguished) shows "this link can't be used". The reset page offers a new link (`/forgot-password`).
  - **A password the API rejects** (`400 validation.failed`) stays on the form with the token kept: the API leaves the token usable in that case.
- **Account tokens** (`features/auth/lib/fragment-token.ts`): email links carry the token in the URL fragment (`#token=…`), which browsers never send to servers or in `Referer` headers.
  - **Reading:** after mounting, the page reads it once. It accepts only base64url of at most 128 characters (the API's bound) and removes **any** fragment from the address bar straight away with `history.replaceState`.
  - **Storage:** the token is kept in a React ref: never in state that renders, the DOM, `localStorage`/`sessionStorage`, a query string or a log. It is sent only in the POST body.
  - **Another link in the same tab:** a fragment-only navigation fires `hashchange`, so the page reads the new token and starts the form over.
  - **Reload:** after the fragment was removed, a reload shows "open the link from your email again", by design.
  - The page shells are static and contain no token. The token pages are `noindex`.
- **Accessibility:** results receive focus and are announced (`role="status"` for confirmations, `role="alert"` for errors). Submitting is blocked while a request runs (a disabled fieldset, plus no second request).
- **`/register`** stays the invitation-only information page; there is no public sign-up. *(Superseded at the design level 2026-11-19 (BV-1): the page becomes Student self-registration in the registration milestone; the implementation is unchanged until then. See [student-access-and-registration.md](student-access-and-registration.md).)* The old "accounts are not available yet" notice (`AuthUnavailableNotice`) is deleted.

### 5.4 Profile › Security (S1.7d)

**Routes:** `/student/security`, `/admin/security`, `/marketing/security`. Each is a small page under its panel layout, so the session and role check of §5.2 applies, and all render the shared `features/account/components/security-page.tsx`.
- **Entry points:** a "Security" item in each panel's navigation (breadcrumbs and `aria-current` follow from it) and a link in the user menu.
- **The user:** the page reuses the layout's `GET /me` through `requirePanel`, deduplicated per request by React `cache`.

**Account summary** (server-rendered): name, email, role and interface language, read-only (editing is deferred). It is the caller's own data in their own `private, no-store` page. Name and email are marked `translate="no"`.

**Sessions** (`sessions-list.tsx`, `GET /api/v1/me/sessions`):
- **Fetched in the browser only** through the authenticated `apiClient` (query key `["me", "sessions"]`), so IP addresses and user agents are **never** in server-rendered HTML, a URL, a log or a shared cache. They are rendered as React text (escaped, never HTML) and marked `translate="no"`.
- **The user agent** is shown raw, clipped to two lines; a toggle (`aria-expanded`) shows the full value. There is no parser.
- **The current session** (the API's `isCurrent`) carries a "This device" badge and **no** end button; the user logs out with the existing Log out action.
- **Labels:** `lastSeenAt` is labelled **"Last sign-in or refresh"**, never "last active"; `expiresAt` is "Expires unless used".
- **Ending another session** (`DELETE /api/v1/me/sessions/{id}`) and **ending all other sessions** (`POST /api/v1/me/sessions/revoke-others`) need a confirmation (AlertDialog). After either, the list reloads from the server.
  - `404 auth.session_not_found` (already ended, unknown or not the user's: never distinguished) gives a notice, not an error.
  - The ended count uses ICU plurals in bn and en.
  - A revoked device is signed out on its next request, because the API checks the session every time.

**Change password** (`change-password-form.tsx`, `PUT /api/v1/me/password`): the current password, then a new one with its confirmation (the API's 10–512 policy, never trimmed, no "must differ" rule).
- **On `204`:** the API has ended every session and set replacement cookies, and the API client dropped the CSRF token. The page invalidates `["me"]`, which also refreshes `["me", "sessions"]`, so the new session id and the list without the other devices come from the server. The user stays signed in here.
- **`400 auth.password_incorrect`:** one generic message on the current-password field, which is cleared.
- **API policy errors:** shown on the new-password field.
- **`429`, CSRF and network failures:** the shared messages.
- **`401`** (the session ended meanwhile) leads to the login page through the S1.7b session-ended handling.

### 5.5 Admin › Roles & Permissions (S2.2)

Design and approved decisions: [security-zone.md §7](../modules/security-zone.md#7-authorization-sz-03-sz-04-sz-05) (S2.1c endpoints, S2.2 decisions D1–D10 and P1–P16 in `PROJECT_STATUS.md`). All of this decides what is **shown**; the API authorizes every request.

- **Route and access:** `/admin/roles` (`app/[locale]/admin/roles/page.tsx`). The page and its metadata call `requirePermission("admin", "roles.manage")` (`lib/auth/session.server.ts`), on the same per-request `GET /me` as the layout.
  - SuperAdmin sees the page and the "Roles & Permissions" menu item (sidebar and mobile drawer: `visibleSections` in `config/navigation.ts`).
  - AcademicAdmin gets the normal localized 404 page, sees no menu item, and the page fetches nothing. Under the streamed panel layout the HTTP status is **200** with `noindex` (measured, decision P1).
  - Student and Marketing are sent to their own panels; visitors without a session to the login page.
- **Data:** `features/roles/` (flat files: `api.ts`, `queries.ts`, `schemas.ts`, `permission-set.ts`, `labels.ts`, `components/`). `GET /roles` and `GET /permissions` are fetched in the browser (decision P2) and checked at runtime with Zod (P9); a malformed answer is `client.invalid_response` and shows the error state. The `PUT` answer is checked the same way.
- **Presentation:** four cards in API order. SuperAdmin: every permission checked and disabled, with the reason (also each checkbox's description). Student: an explanation only. AcademicAdmin and Marketing: one `<fieldset>` per group; labels from the `roles` message catalog, the stable code as a small `translate="no"` identifier; SuperAdmin-only permissions disabled and unchecked with "Super admin only" and an explanation; permissions delegable only to the other role (per-role delegation policy, OB-59, `delegableTo`) disabled and unchecked with "Not for this role" and an explanation (bn and en), and never sent; "Not effective yet" on `users.read`, `users.manage-status` and `marketing.manage` (decision D2).
- **Editing** (`role-permissions-form.tsx`, decisions D5, P3, P6–P8): one independent React Hook Form + Zod form per editable role.
  - **Save** sends the **complete set** in catalog order (`PUT /roles/{id}/permissions`). It is enabled only when the latest roles and catalog loads succeeded, the selection differs from the server's set (order-insensitive) and the card isn't saving. Double submits are ignored; the card is `aria-busy` and says "Saving…". The summary beside Save counts added and removed permissions (ICU plurals). No confirmation dialog.
  - **Reset** restores the latest server state.
  - **After any outcome** the roles are reloaded, plus the catalog after `400`/`422` (decision P8). Success resets the form to the committed set and says the change applies on the role's next request.
  - **Errors:** refusals show the API's localized `detail`; CSRF and Origin failures the shared "verification failed" message (`auth.csrf_invalid` is renewed and retried once by the API client). Network failures, `5xx` and unusable answers are uncertain: the reloaded set decides (equal to the attempt: saved; otherwise the selection is kept for a retry). `401` after the refresh leads to the login page.
  - **Concurrency:** new server data (a reload, a focus refetch) is adopted when there are no unsaved edits; with unsaved edits the selection is kept and a "Changed elsewhere" warning says that saving replaces the server set (last save wins: the API has no version check). A failed reload keeps the cards and pauses saving.
  - **Unsaved edits:** `beforeunload` asks before leaving the page, except when the session ended. In-app links are not intercepted.
- **Accessibility (S2.2d, WCAG 2.2 AA target):** full-strength focus rings on the page's checkboxes and buttons (the default 50 % ring is below 3:1); Save and Reset keep clear of the sticky top bar when focused; a polite status per form announces saving and changes made elsewhere; success and errors move focus to the message; every checkbox has a name and a description; reduced motion is respected globally.
- **Tests:** `tests/unit/roles-permissions.spec.ts`; `tests/e2e/roles-permissions.spec.ts` (access, presentation, states), `roles-permissions-editing.spec.ts` (editing) and `roles-permissions-a11y.spec.ts` (contrast measured from rendered colors in light and dark, focus, target size, announcements, reduced motion, layout at 360/390/768/1024/1280 px in `bn` and `en`), all against the stub API's per-test worlds (`frontend/README.md`). Real-API verification is S2.2e (needs migration M1 locally).

### 5.6 Admin › Audit log (S2.4)

Design and approved decisions: [security-zone.md §9](../modules/security-zone.md#9-audit-write-path-in-s1-viewer-in-sz-07) (S2.3 read API, decisions D1–D6 in `PROJECT_STATUS.md`). Read-only: no edit, delete, export or bulk action exists. All of this decides what is **shown**; the API authorizes every request.

- **Route and access:** `/admin/audit-logs` (`app/[locale]/admin/audit-logs/page.tsx`). The page and its metadata call `requirePermission("admin", "audit.read")`, as Roles & Permissions does. Only SuperAdmin holds `audit.read` (non-delegable). AcademicAdmin gets the normal localized 404 page, sees no "Audit log" menu item, and the page fetches nothing; Student and Marketing are sent to their own panels; visitors without a session to the login page.
- **Data:** `features/audit/` (`api.ts`, `queries.ts`, `schemas.ts`, `labels.ts`, `pagination.ts`, `components/`). `GET /audit-logs` and `GET /audit-logs/{id}` are fetched in the browser and checked at runtime with Zod (as S2.2, P9): a malformed answer, a page larger than requested or another page size is `client.invalid_response` and shows the error state (not retried). Action, outcome, role and entity type stay plain strings, so codes newer than the frontend are shown, not refused. Types come from the generated `schema.ts` (unchanged in S2.4).
- **Filters** (React Hook Form + Zod, mirroring the API's validation, decision D4): action (the 20 known codes, by label), outcome, user id (a GUID, not the nil id), affected item type (`user`, `role`) and id (only with a type, at most 100 characters), and a UTC date range (`from` = start of its UTC day, `to` = end of its UTC day at the API's full precision, `T23:59:59.9999999Z`, inclusive, `from ≤ to`). They apply on submit; invalid input shows the message at the field and sends nothing, including a date the browser could not read (`validity.badInput`, for example one typed only partly), which is never treated as "no filter". Native `<select>`s.
- **List:** newest first, the summary fields only (decision D1): time (UTC, to the second, 24-hour clock, Western digits), action label, outcome badge, actor role and id (no name or email lookups), affected item type and id. A table from 768 px, cards below; each event has a "Details" button whose name says which event it opens.
- **Cursor paging** (decision D3): Previous / Next with the API's opaque `nextCursor`, sent unchanged with the same filters and size; the page keeps the cursors it followed to go back. Page sizes 20 (default), 50 and 100. Changing the filters or the page size starts again at page 1. `400 audit.cursor_invalid` (for example an expired cursor) offers "Go to the first page". After a page change, focus moves to the results heading, and one status element, kept mounted while pages load, announces the page's count.
- **Detail:** a modal side sheet with every approved field (IP address, user agent, correlation id, `changes` and `metadata` pretty-printed as returned, email addresses already masked by the API); missing values say "Not recorded"; `404 audit.log.not_found` says the event was not found; other failures offer a retry. Focus returns to the exact "Details" button that opened it (the clicked element itself, also in browsers that do not focus buttons on click).
- **Labels (decision D5):** the `audit` namespace in `bn` and `en`: all 20 action codes, outcomes, entity types; roles reuse `auth.roles`. A code without a label is shown as itself with `translate="no"` and `lang="en"`. Ids, addresses and JSON are `translate="no"` technical values. "UTC" stays Latin on Bangla pages (allow-listed for this page in the e2e language check).
- **Accessibility (WCAG 2.2 AA target):** full-strength focus rings on the page's own controls (as S2.2d), named regions, form and navigation, field descriptions and errors linked to their controls, polite status messages, a named and described modal dialog, targets of at least 24 × 24 px.
- **Tests:** `tests/unit/audit-log.spec.ts`; `tests/e2e/audit-log.spec.ts` (access, list, every filter and the query it sends, cursor paging, page sizes, detail, loading/empty/error/retry, malformed answers, both languages, layout at 360/390/768/1024/1280 px) and `audit-log-a11y.spec.ts` (keyboard, names, contrast in light and dark, target size, reduced motion), against the stub API's per-test worlds (`frontend/README.md`). The read-only real-API check (decision D6) needs separate approval.

### 5.7 SuperAdmin two-factor authentication (S2.5c)

Design and approved decisions: [security-zone.md §2d](../modules/security-zone.md#2d-s25s28-split-and-s25-decisions-sz-08-approved-2026-11-12-design-only) (S2.5-1 to S2.5-12); backend contract S2.5b (`PROJECT_STATUS.md`). S2.5c is the 2FA frontend that §2d plans as S2.6, pulled forward by the owner's instruction (2026-11-12). **Completed and accepted on 2026-11-13, verified against the test-only stub API only: not verified against the real API or a real SuperAdmin; M2 is not applied to the local database; no real enrollment or rollout.** All of this decides what is **shown**; the API decides every step.

- **Sign-in (`features/auth/components/login-form.tsx`):** `login()` (`services/auth.ts`) returns a `LoginOutcome`: `signedIn` (the `200` `/me` answer, as before) or `twoFactor` (the `202 {step, expiresAt}` answer). The apiClient returns bodies only, so the two are told apart by shape and checked with Zod (`services/two-factor.ts`); anything else is `client.invalid_response`. A `202` is never a session: the query cache is not touched and the user stays on the login page; the form is replaced by the step (`verify` or `setup`) in component state only (never the URL, history or storage). Other roles are unchanged.
- **Verification (`two-factor/two-factor-verify.tsx`):** the 6-digit code (`inputMode="numeric"`, `autoComplete="one-time-code"`, spaces allowed) or, as an alternative, one recovery code (any case, hyphens and spaces allowed, normalized before sending); exactly one is sent to `POST /auth/2fa/verify`. Only the `200` signs in (the same `enter()` path as a password sign-in). `400 auth.two_factor_invalid`: a friendly message, the field cleared and focused again (the API already rotated the challenge cookie). "Cancel and log in again" returns to the form, keeping the email.
- **Ended step (`two-factor-expired.tsx`):** `400 auth.two_factor_challenge_invalid` (expired, used, superseded, locked out; it never says which), or the local countdown running out, shows one message with "Back to log in"; focus moves to it. **Local countdown (review M2, `features/auth/lib/challenge-timer.ts`):** it never compares the API's `expiresAt` with the device's wall clock. It starts when the `202` is received (`performance.now()`, monotonic), is capped at the 5-minute policy, and is therefore never earlier than the API's own expiry; without a monotonic clock, or if already exhausted when shown, nothing ends locally. The API's `challenge_invalid` stays the authority.
- **Enrollment (`two-factor-setup.tsx`):** one explicit button calls `POST /me/2fa/setup` (never automatically: the setup challenge is single use); the secret is shown as a **QR code drawn in the browser** (`qr-code.tsx`, `qrcode-generator` 1.4.4: MIT, no dependencies; the module matrix is rendered by React as one SVG path, black on white with a 4-module quiet zone; no network request, image service, data URL or `innerHTML`) and as the grouped setup key (`translate="no"`). The first code goes to `POST /me/2fa/enable`; the answer's 10 recovery codes are shown once (`recovery-codes-list.tsx`: warning, `translate="no"` list, optional copy to the clipboard by explicit click, a confirmation checkbox before continuing). The secret is dropped as soon as 2FA is on, the codes when the user continues; then the login form returns with "Two-step verification is on" (the API ended every session) for a new sign-in with a code: focus moves to the password field and a live region that is mounted in every state of the login form announces the notice (review L3). A provisioning URI that is not printable ASCII is refused when the answer is parsed (`client.invalid_response`, a localized message) and again by `QrCode` (`QR_SAFE_VALUE`), so a future contract change can never produce a corrupted QR code or show the URI. Next to "Copy the codes" a hint says that copied text can stay in clipboard history or sync, and to clear the clipboard after saving (review L4; the app does not claim to clear it).
- **Recovery-code regeneration (`features/account/components/recovery-codes-form.tsx`):** a "Recovery codes" card on `/admin/security`, rendered only for `role === "SuperAdmin"` (presentation only; the API answers other roles `403`). It explains that new codes invalidate all earlier ones, asks for the current password and a current code, calls `POST /me/2fa/recovery-codes`, and shows the new codes once in the same list component. `auth.password_incorrect` and `auth.two_factor_invalid` have their own messages; the fields are cleared after every attempt.
- **Secrets:** the secret, the `otpauth://` URI, codes and recovery codes exist only in React state and form state. **TanStack Query (review M1):** every mutation that carries a password, a code, a recovery code, the secret or the URI uses `SENSITIVE_MUTATION` (`gcTime: 0`) and is `reset()` as soon as its answer is consumed (the `202` of the sign-in, which also clears the password field; each rejected code; the setup and enable answers; the regeneration answer); unmounting detaches it too. `gcTime: 0` alone is not enough: TanStack keeps a mutation while a mounted observer points at it (verified in `tests/unit/two-factor-corrections.spec.ts`). **Page hide (`features/auth/lib/page-hide.ts`):** on `pagehide` the login form and the recovery-codes card clear the step, the password, the codes and their mutations synchronously (`flushSync`), and again on a `pageshow` from the back/forward cache. Values are never in `localStorage`, `sessionStorage`, script-readable cookies, URLs, history or logs (nothing is logged). The challenge travels only in the HttpOnly `lp_2fa` cookie, which JavaScript never sees. CSRF: all four endpoints are state-changing requests with the token; the client drops its token after a successful verify or enable (the caller changed, `lib/auth/browser-auth.ts`).
- **States:** every request disables its fieldset while pending, and a synchronous guard (`features/auth/lib/submit-guard.ts`, review L1) ignores any further submit or click before React renders that state (verify, setup, enable and regeneration), so a single-use challenge is never sent twice; `429` → "Too many attempts", network/server/CSRF failures → the shared authentication messages (`features/auth/lib/two-factor-error.ts`); backend texts and codes are never shown.
- **Accessibility and layout:** headings receive focus at each stage; errors are `role="alert"`, static warnings `role="note"`, success `role="status"`; focus returns to the field after a rejected code (once the form is enabled again); every control is keyboard reachable; works at 360 px without horizontal scrolling; no animation is added.
- **Texts:** `auth.twoFactor` and `account.recoveryCodes` in `bn` and `en` (Western digits in both). Code fields accept Bengali digits ০–৯, converted to ASCII before validation and sending (review L5). An empty password in the regeneration form says "Enter your current password." (`auth.validation.currentPasswordRequired`); "incorrect" is only the API's answer (review L2). After "I have saved the new codes" focus moves to a short confirmation, also announced by a live region (review L3).
- **Types:** `schema.ts` regenerated from the Development API with unreachable DB/Redis overrides (the isolated procedure); it now contains the four endpoints and their schemas.
- **Tests:** `tests/unit/two-factor.spec.ts` (outcome parsing, answer validation, paths, CSRF token handling, input rules, error mapping, the QR matrix); `tests/e2e/two-factor.spec.ts` (verify with TOTP and recovery code, local and server-side expiry, superseded challenge, `429`, network failure, duplicate submission, lockout, cancel and keyboard, enrollment end to end, 360 px, regeneration and its visibility, no secrets in URL/storage/console/other hosts, no other-language text), both languages, desktop and mobile; `auth.spec.ts` signs SuperAdmin in through the second step. Review corrections: `tests/unit/two-factor-corrections.spec.ts` (the real TanStack mutation lifecycle, the countdown with a shifted wall clock, the guard, all ten Bengali digits, the QR safeguard) and `tests/e2e/two-factor-corrections.spec.ts` (the page's real mutation cache after every flow, a device clock 6 minutes fast and slow, the 5-minute countdown with Playwright's clock, two submissions in one task, empty vs. incorrect password, focus and live regions, the clipboard hint, a non-ASCII URI, pagehide, navigating away and back).

### 5.8 Content Security Policy (S2.7)

Design: security-zone §5.12 and the S2.7 decisions D1–D3 and D-A to D-D (2026-11-13). **Step 3: the policy is ENFORCED in production builds** (accepted 2026-11-13; S2.7 completed 2026-11-13); step 2 (Report-Only) was accepted before it.

- **Production builds (default, D-A):** exactly one `Content-Security-Policy` header with the full policy, `frame-ancestors 'none'` included: `default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self'; font-src 'self'; connect-src 'self' <API origin>; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'; manifest-src 'self'; worker-src 'none'`. **No** `Content-Security-Policy-Report-Only` header. `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff` and `Referrer-Policy: strict-origin-when-cross-origin` stay. No nonce, no `upgrade-insecure-requests`, no wildcard, extra host, `data:` or `'unsafe-eval'`. Static rendering, the prerendered routes and `cacheComponents` are unchanged (header change only).
- **Development server (`next dev`, D-C):** always Report-Only, as in step 2 (the full policy plus `'unsafe-eval'` as Report-Only; only `frame-ancestors 'none'` enforced), whatever `FRONTEND_CSP_MODE` says.
- **Rollback (D-B): `FRONTEND_CSP_MODE`**, a build-time, server-only variable read only by `next.config.ts` (never `NEXT_PUBLIC_`, never in a browser bundle). Unset, empty or `enforce`: enforced. `report-only`: exactly the accepted step 2 headers (the full policy as `Content-Security-Policy-Report-Only`, only `frame-ancestors 'none'` enforced, `X-Frame-Options` unchanged, so framing protection never lapses). Any other value stops the build (`InvalidCspModeError`, which names the variable and the allowed values, never the given value). **Procedure:** rebuild and redeploy with `FRONTEND_CSP_MODE=report-only` (headers are compiled into the build; a restart alone changes nothing); fix the blocked feature in code with a regression test; rebuild without the variable. Never widen the policy or patch headers at the edge (that would duplicate them) without an explicit owner decision.
- **Same-origin deployment (D-D):** the planned production topology serves the frontend and the API on one public host (API under `/api`), so `NEXT_PUBLIC_API_BASE_URL` is that host and `connect-src` is `'self'` plus the same origin. No domain is hard-coded; the configurable, strictly validated API origin stays. Each environment builds with its own value.
- **Accepted residual risks (D1, D2):** `script-src 'unsafe-inline'` means an injected inline script or inline event handler would not be stopped by CSP (static rendering keeps Next.js's inline bootstrap and RSC scripts; protection relies on React's escaping and on no raw-HTML rendering); `style-src 'unsafe-inline'` allows injected inline styles (visual changes, limited CSS-based data leaks; mitigated because images, fonts and connections are restricted to `'self'` and the API origin). The policy still blocks other-origin scripts, `eval`, plugins, `<base>` changes, form posts and requests to other origins, and framing.
- **S2.8 (not done here):** `upgrade-insecure-requests` after HTTPS deployment is verified; the real production response headers through Cloudflare (no script injection or HTML rewriting such as Rocket Loader, Zaraz or Web Analytics auto-injection; no CSP header added at the edge); the real API origin. There is no production violation telemetry (D3: no report endpoint).
- **Tests (step 3):** `tests/unit/next-config.spec.ts` (the real `next.config.ts` default export per phase: no `'unsafe-eval'` in `PHASE_PRODUCTION_BUILD` even with `NODE_ENV=development`, Report-Only with `'unsafe-eval'` on `PHASE_DEVELOPMENT_SERVER`, the rollback headers, invalid `FRONTEND_CSP_MODE` and API URL stopping the build, unchanged rendering settings); `tests/unit/security-headers.spec.ts` (literal enforced and rollback header lists, the switch values); `tests/e2e/csp.spec.ts` (one enforced CSP and no Report-Only header; a `data:` image, `eval`, a request to another origin, an `<object>`, a `<base>`, a form post to another origin and framing by another origin are all **blocked** and reported with disposition `enforce`; every legitimate flow without violations, bn and en, desktop and mobile); `tests/e2e/proxy.spec.ts` (the headers once on pages, redirects, 404, static assets, the icon and a signed-in panel); `tests/e2e-csp-rollback/` with `playwright.csp-rollback.config.ts` (`npm run test:e2e:csp-rollback`: a build with `FRONTEND_CSP_MODE=report-only` sends exactly the step 2 headers, reports without blocking; it shares `.next` with `test:e2e`, so the two never run at the same time).

**Step 2 (Report-Only, accepted 2026-11-13; still the rollback and development behaviour):**

- **Headers (`src/config/security-headers.ts`, used by `next.config.ts` `headers()` for every path; nothing else sets them):** the enforced `Content-Security-Policy: frame-ancestors 'none'` (unchanged since S1.8), `Content-Security-Policy-Report-Only` with the policy below, `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: strict-origin-when-cross-origin`. This is not the API's set: the API answers JSON with `default-src 'none'` (backend `SecurityHeadersMiddleware`).
- **Report-Only policy (production build):** `default-src 'self'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self'; font-src 'self'; connect-src 'self' <API origin>; object-src 'none'; base-uri 'none'; form-action 'self'; manifest-src 'self'; worker-src 'none'`. D1 option B: static rendering is kept, so no nonce; Next.js inlines its bootstrap and RSC-payload scripts in the prerendered HTML, hence `'unsafe-inline'` scripts. D2: inline styles. D3: no `report-uri`/`report-to`; violations are found by browser tests.
- **Left out on purpose:** `frame-ancestors` in Report-Only (browsers ignore it there; it stays in the enforced header; the builder's enforced form adds it). `upgrade-insecure-requests` is in **no** form (review correction M1, owner decision 2026-11-13): HTTPS at the deployment edge and API HSTS instead; reassessed in S2.8 once HTTPS deployment is verified. `base-uri` is `'none'` (Next.js uses no `<base>`).
- **`connect-src`:** `'self'` plus the origin (scheme, host, port; no path) of `NEXT_PUBLIC_API_BASE_URL` as the build sees it: e.g. `http://localhost:15480` for the e2e stub, the local API port in development, the public host in production (the planned one-host topology makes it equal to `'self'`). **Unset** (`undefined` or empty): `connect-src` is `'self'` only (API calls fail anyway, `config/env.ts`). **Set but invalid** (review correction L1): the build fails with `InvalidApiBaseUrlError`. Valid means an absolute `http`/`https` URL without credentials, query or fragment, with a DNS hostname (letters, digits, hyphens, dots, after IDNA) or a bracketed IPv6 address and an optional port; separators, quotes, commas, wildcards, whitespace and control characters are refused anywhere in the value (including `%3B`, which URL parsing would decode into the host). `API_INTERNAL_URL` is server-only and never appears.
- **Development (`next dev`):** adds `'unsafe-eval'` to `script-src` (React and Next.js dev tooling). Decided by the Next.js config **phase** (`PHASE_DEVELOPMENT_SERVER`; `next.config.ts` exports a function of the phase), never by `NODE_ENV` (review correction L2): `next build` and `next start` never get it. `'self'` covers the dev server's same-origin WebSocket.
- **Zod without `new Function` (`src/lib/zod.ts`):** Zod 4 probes, when the first object schema is constructed, whether `new Function` is allowed, and then compiles parsers with it; the browser tests found this as `script-src` `eval` reports on every page with a form or API data. `src/lib/zod.ts` sets `z.config({ jitless: true })` and re-exports `z`; **every module imports `z` from `@/lib/zod`, never from `zod`** (guarded by `tests/unit/zod-jitless.spec.ts`: static, side-effect and dynamic imports and `require` of `zod` or any `zod/*` path outside the entry point; and, everywhere, `zod/compile`, `z.compile`, `z.withParser` and their bracket or destructured forms, because Zod's ahead-of-time compiler uses `new Function` regardless of `jitless`; with regression cases for each rule; it also proves no `Function` call during construction and parsing). Parsing results are unchanged; form validation (`zodResolver`, asynchronous parsing) never used Zod's JIT path.
- **Tests (as of step 2; since step 3 `csp.spec.ts` tests enforcement and the rollback build has its own spec, see the step 3 tests above):** `tests/unit/security-headers.spec.ts` (the literal Report-Only and enforced policies, API origins, every invalid-URL class failing, Report-Only vs. enforced form, no `upgrade-insecure-requests`, the phase-based mode even with `NODE_ENV=development`, each directive and header once, no wildcard/`data:`/nonce/report endpoint); `tests/e2e/csp.spec.ts` (the Report-Only header pinned literally and sent once, the enforced CSP unchanged; positive controls proving the collector sees report-only `img-src` and `script-src` `eval` violations while nothing is blocked; zero violations and zero CSP console messages on public, auth and 404 pages, forgot password, password reset, invitation acceptance, language switching, sign-out, the session-ended login state, 2FA verification, 2FA enrollment with QR and recovery codes, the Admin panel, Roles & Permissions with editing and saving, the Audit log with filters and the detail sheet, the Security pages with the sessions confirmation dialog and recovery-code regeneration, the Student and Marketing panels, `/dev/health`, the localized error page and the built root global-error document, in bn and en, desktop and mobile). **Limitation:** the bilingual `app/global-error.tsx` content renders only after a real root-layout failure, which no test can cause without a hook in application code (none added); the test serves this build's prerendered root-error document (`_global-error.html`, Next.js's own) under the real headers, and the component adds no CSP-relevant resource.

### 5.9 Admin › Academic structure (L1.3)

Binding rules: [academic-structure.md](../modules/academic-structure.md) (lifecycle, Rules A and B, translations, permissions); endpoints: [docs/api/README.md](../api/README.md). NCTB Bangla Version only (the provisional edition `NCTB-BN-INITIAL`). All of this decides what is **shown**; the API authorizes every request.

- **Routes and access:** `/admin/academic` (edition and Classes 5–12), `/admin/academic/classes/{classId}` (its subjects), `/admin/academic/{subjects|chapters|topics|subtopics}/{id}` (one item and its children). Each page and its metadata call `requirePermission("admin", "academic.manage")` (`features/academic/routes.tsx`): without it, the localized 404 page, no menu item ("Academic structure", `config/navigation.ts`) and nothing fetched. Ids that are not GUIDs are the 404 page. `academic.publish` only decides whether Publish and Unpublish are offered (otherwise a note says the permission is needed; archiving a Published item is refused by the API with its own message).
- **Data:** `features/academic/` (`api.ts`, `queries.ts`, `schemas.ts`, `labels.ts`, `routes.tsx`, `components/`). Everything is fetched in the browser with TanStack Query (keys under `["academic"]`; every mutation invalidates them when settled) and checked at runtime with Zod: a malformed answer is `client.invalid_response` and shows the error state. Types come from the regenerated `schema.ts` (L1.3; additions only). Writes carry the opaque `version`; `409 academic.node.version_conflict` asks the user to reload.
- **Pages:** a location trail (breadcrumb from the API's `ancestors`), status, visibility (`Visible`, `NotPublished`, `HiddenByAncestor`, each with a help text) and missing-translation badges, the first published date, the lifecycle actions, subject settings (code; groups only for Classes 9–12; saving waits until the subject's class is known, because the API replaces the whole group set: while the class list loads or after it fails, the form is disabled with a message and a retry, review M1) and one translation form per language. The child list has status, group (Classes 9–12) and missing-language filters, paging (20), and empty, loading and error states with retry.
- **Lifecycle:** Publish, Unpublish, Archive, Restore and Delete. Unpublish, Archive and Delete ask for confirmation. Delete is offered only for a Draft that was never published, and then returns to the parent. Archived items are read-only.
- **Rules A and B in the interface:** under an Archived parent, Add and Change order are not offered and an info message explains why. A higher Archived ancestor is enforced by the API (`422 academic.node.parent_archived`, shown with its own message).
- **Forms** (React Hook Form + Zod, mirroring the API): the Bangla name is required and English optional; text is trimmed and NFC-normalized; a name has at most 200 characters, a description at most 2,000; the subject code is upper-cased and matches `^[A-Z0-9][A-Z0-9-]{0,29}$`. API field errors are shown at their fields. Removing the platform-default (required) translation of a Published item is refused by the API with its message.
- **Reordering:** "Change order" opens a list with Move up and Move down buttons and a position select for each item (keyboard only, no drag). A polite status message announces each move. Save sends the complete order of up to 100 items (`REORDER_PAGE_SIZE`).
- **Labels:** the `academic` namespace in `bn` and `en`, covering classes (পঞ্চম–দ্বাদশ শ্রেণি), the edition, kinds, statuses, visibility, groups, languages, all 21 `academic.*` error codes and the form messages. A Bangla page shows content in Bangla, or in English with a fallback marker when Bangla is missing. The audit log now knows **30** action codes: the 10 `academic.*` actions and the entity types `subject`, `chapter`, `topic`, `subtopic` and `class`, all labelled. Both academic permissions are no longer marked "not effective yet" on Roles & Permissions.
- **Accessibility:** one `h1`; named regions, lists, forms and filters; confirmations in alert dialogs; live status messages; native selects; no horizontal scrolling at 360 px.
- **Tests:** `tests/unit/academic.spec.ts` (schemas, normalization, code pattern, labels, error mapping, hrefs). `tests/e2e/academic.spec.ts` (13 tests, desktop and mobile): access and 404, manage-only, the edition and classes in both languages, subjects with groups, validation and a taken code, the lifecycle, translations and conflicts, the hierarchy with the trail and `HiddenByAncestor`, Rules A and B, keyboard reordering, and Bangla interface with error messages. These run against `tests/e2e/support/stub-academic.mjs`, an in-memory mirror of the contract and rules inside the test-only stub API. **Real API (L1.4, 2026-11-18):** `tests/e2e/integration/real-api-academic.spec.ts` (14 tests) verified the same pages against the real API on disposable infrastructure (see [academic-structure.md §8](../modules/academic-structure.md#8-verification)); it found no product defect. The deferred L1.3 review follow-ups (PROJECT_STATUS) are unchanged.

## 5a. Localization (implemented in F4)

- **Message catalogs:** `next-intl` with `messages/<locale>/<namespace>.json` for `bn` and `en` (six namespaces). No hard-coded interface text: `npm run i18n:check` fails on keys missing in one language, and ESLint `react/jsx-no-literals` rejects JSX text literals in `src/app` and `src/components`.
- **Routing:**
  - Public and auth pages use `/bn/...` and `/en/...` URLs with `hreflang` alternates; unprefixed URLs redirect to the visitor's language.
  - Panels and `/dev` are not prefixed: `proxy.ts` rewrites them internally using the `lp_locale` cookie, then the platform default. From S1, the signed-in user's saved preference comes first.
  - Only page loads write the cookie, never router prefetches ([localization.md §3.2](localization.md#32-cookie-writes-and-router-prefetches-f45-fix)).
- **Language switcher** in the public header, the auth layout and the panel top bar (plain links; works without JavaScript). From S1, signed-in users' choices are also saved via `PUT /api/v1/me/language`.
- **Fonts:** Noto Sans Bengali is the fallback for Bengali glyphs in both font stacks.
- **Numbers and dates:** shared helpers based on `Intl`, with **Western digits** (`numberingSystem: "latn"`), switchable later.
- **API errors:** the UI translates by `ProblemDetails.code`.
- **Content** (from L1) will come from the API in the requested language, with `contentLanguage`/`isFallback`, and fallback content is labelled.
- **Bangla texts** are drafts awaiting native-speaker review.
- Full design, as built: [localization.md](localization.md).

## 6. Design System

- Design tokens (colors, radius, spacing, typography) are CSS variables in `styles/globals.css`, exposed to Tailwind v4 through `@theme`, and consumed by shadcn/ui. Light mode first; dark mode is supported through the same tokens (`.dark` class). Token list and contrast results: [frontend/README.md](../../frontend/README.md#design-system).
- Each panel has its own shell (Public, Student, Admin, Marketing). The shells share primitives but have distinct layouts:
  - **Public:** marketing header and footer, wide hero and content sections.
  - **Student:** a friendly sidebar with progress cues, large readable content, a focused learning view for videos and quizzes.
  - **Admin:** a dense sidebar, data tables with filters, sorting and pagination, form-heavy pages.
  - **Marketing:** a compact dashboard focused on students, referrals and coupons.
- Every data view handles four states explicitly: **loading** (skeleton), **empty** (EmptyState with a call to action), **error** (ErrorState with retry), and **success**.
- Accessibility: semantic HTML, labelled inputs, visible focus rings, `aria-*` on custom widgets, color contrast that meets WCAG AA, and full keyboard navigation for menus, dialogs and tables.
- Responsive breakpoints follow the Tailwind defaults. Sidebars collapse into a sheet or drawer on mobile.

## 7. TypeScript Conventions

| Topic | Rule |
|---|---|
| Compiler | `strict: true`, `noUncheckedIndexedAccess: true`. No `any`; use `unknown` and narrow it. |
| Types vs interfaces | `type` for unions, props and derived types. `interface` only when declaration merging is needed. |
| API types | Derived from generated `schema.ts`. Never redefine response shapes by hand. |
| Naming | `camelCase` for variables and functions, `PascalCase` for types and components, `UPPER_SNAKE_CASE` for true constants. |
| Files | `kebab-case.ts(x)` for files (`class-form.tsx`). Components are named in PascalCase inside the file. |
| Imports | Absolute imports through the `@/` alias. No deep relative chains (`../../../`). |
| Exports | Named exports, except where Next.js requires default exports (`page.tsx`, `layout.tsx`). |
| Enums | Use string literal unions (generated from the API), not TS `enum`. |
| Dates | Received as ISO strings. Format at display time with one shared utility. |
| Lint/format | ESLint (Next.js config + TypeScript rules) and Prettier with the Tailwind plugin. CI fails on lint errors. |

## 8. React Conventions

| Topic | Rule |
|---|---|
| Components | Function components only. Keep each one small and focused. Put props types next to the component. |
| Server vs client | Server Components by default. `"use client"` goes on the smallest leaf possible. Never import server-only modules into client components. |
| Data fetching | Server: `server-client` inside Server Components. Client: TanStack Query hooks from `features/<module>/hooks`. No ad-hoc `useEffect` fetching. |
| Query keys | Centralize them per module (`classKeys.list(filters)`, `classKeys.detail(id)`). Invalidate them precisely after mutations. |
| Forms | React Hook Form + Zod resolver. Disable submit while pending, and show both server field errors and form-level errors. |
| State | Server state lives in TanStack Query. URL state (filters, page, sort) lives in search params. Local UI state uses `useState`. A global client store only if a real need appears. |
| Reuse | Before creating a component, check `components/ui`, `components/shared` and the module's `components`. Do not duplicate. |
| Accessibility | Every interactive element is keyboard-reachable and has an accessible name. |
| Testing | Playwright E2E tests for critical flows (login, view content, take a quiz, subscribe). Component logic is kept in pure functions where possible. |
