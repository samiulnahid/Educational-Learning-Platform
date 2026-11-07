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
│   │   │   ├── (auth)/          # login, forgot-password, reset-password; accept-invitation (S1). The F2 register page stops offering sign-up in S1 (invitation-only accounts)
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

The preferred deployment serves the frontend and the API from **one public host**. A reverse proxy in front of both sends `/api/*` to ASP.NET Core, and everything else to Next.js.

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
- **`/register`** stays the invitation-only information page; there is no public sign-up. The old "accounts are not available yet" notice (`AuthUnavailableNotice`) is deleted.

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
