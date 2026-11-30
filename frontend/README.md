# LearningPlatform frontend

Next.js frontend of the Educational Learning Platform (Class 5–12). It lives in the monorepo next to
the ASP.NET Core API in `../backend`. Architecture and conventions:
[docs/architecture/frontend-architecture.md](../docs/architecture/frontend-architecture.md).

**Status: foundation, API integration and Bangla/English localization (F2, Step 5, F4); sign-in, session resume, panel guards, sign-out, password reset, invitation acceptance and the Security pages (S1.7a–S1.7d).** The app
contains the five route areas in both languages, the design system, shared components, the API client
with generated API types, and a development-only API connection check (`/dev/health`). Sign-in, the
silent session resume, the panel guards and sign-out work against the authentication API; there are
no business features yet.

## Stack

| Concern         | Choice                                                                                                                       |
| --------------- | ---------------------------------------------------------------------------------------------------------------------------- |
| Framework       | Next.js 16.4 (App Router, Turbopack, Cache Components enabled)                                                               |
| UI              | React 19.3, TypeScript 6.0 (`strict`, `noUncheckedIndexedAccess`)                                                            |
| Styling         | Tailwind CSS 4.3 (CSS-first config in `src/styles/globals.css`)                                                              |
| Components      | shadcn/ui (Radix primitives, `radix-nova` style), Lucide icons                                                               |
| Localization    | next-intl 4 (Bangla `bn`, English `en`); see [Localization](#localization)                                                   |
| Server state    | TanStack Query 5 (S1.7a; provider in `app/[locale]/providers.tsx`)                                                           |
| Forms           | React Hook Form 7 + `@hookform/resolvers` (Zod), installed in S1.7a for S1.7b                                                |
| Validation      | Zod 4 (environment configuration)                                                                                            |
| Quality         | ESLint 9 flat config (`eslint-config-next`), Prettier 3 + Tailwind class sorting                                             |
| Tests           | Playwright (Chromium, desktop and mobile viewports), in both languages; Playwright runner for Node logic tests (`test:unit`) |
| Package manager | npm                                                                                                                          |

Requires Node.js 20.9 or newer (developed on Node 24).

## Getting started

```bash
cd frontend
npm install
cp ../.env.example .env.local   # then keep only the "Frontend (Next.js)" section
npm run dev                      # http://localhost:15300
```

## Commands

| Command                           | What it does                                                              |
| --------------------------------- | ------------------------------------------------------------------------- |
| `npm run dev`                     | Development server on `PORT` (default 15300)                              |
| `npm run build`                   | Production build                                                          |
| `npm run start`                   | Serve the production build                                                |
| `npm run lint`                    | ESLint                                                                    |
| `npm run typecheck`               | Generates Next.js route types, then `tsc --noEmit`                        |
| `npm run format` / `format:check` | Prettier write / check                                                    |
| `npm run i18n:check`              | Message catalogs: identical keys in `bn`/`en`, named number formats       |
| `npm run test:unit`               | Logic tests in Node (no browser, server or API), a few seconds            |
| `npm run test:e2e`                | Starts the test-only stub API, builds the app against it, runs Playwright |
| `npm run test:e2e:api`            | Frontend ↔ real API tests (`playwright.api.config.ts`); API must run      |
| `npm run test:e2e:csp-rollback`   | CSP rollback build (`FRONTEND_CSP_MODE=report-only`); not with `test:e2e` |
| `npm run api:types`               | Regenerates `src/lib/api/schema.ts` from the running API's OpenAPI        |

First time only, before `test:e2e`: `npx playwright install chromium`.

`test:unit` (`playwright.unit.config.ts`, `tests/unit/`) runs logic tests with the Playwright test
runner in Node: the API client's CSRF and refresh handling, the server cookie forwarding and the
TanStack Query defaults, against an in-memory fake `fetch` (`tests/unit/support/fake-api.ts`). No
browser, web server or API is started and nothing leaves the process. The fake API fails a test with
`RunawayRequestError` after 50 requests, so an unbounded retry fails at once instead of hanging.

`npm run test:e2e` (`playwright.config.ts`): projects `desktop` and `mobile` run the page specs
(smoke, i18n, content, authentication) and `proxy` the HTTP-level language routing and session
redirect tests. No real API or database is needed: Playwright first starts the **test-only stub API**
(`tests/e2e/support/stub-api.mjs`, on `STUB_API_PORT`, default 15480), then builds the app with
`NEXT_PUBLIC_API_BASE_URL` pointing at it (environment variables win over `.env.local`).

The stub is a plain `node:http` server with fake in-memory users. It never serves anything but these
tests: it refuses to start without `LP_STUB_API=test-only`, listens on the loopback address only, and
no application code imports it. It mirrors the contract the frontend relies on:

- the HttpOnly `lp_at`, `lp_rt` and `lp_csrf` cookies;
- Origin checks and caller-bound CSRF tokens;
- refresh rotation and the generic `auth.invalid_credentials`;
- `/api/v1/me`, `/api/v1/me/language` and `/api/v1/localization` (platform default `bn`);
- Roles & Permissions (S2.2): `GET /api/v1/roles`, `GET /api/v1/permissions` and
  `PUT /api/v1/roles/{id}/permissions`, mirroring the S2.1c contract, with `/me` permissions per role.
- Audit log (S2.4): `GET /api/v1/audit-logs` and `GET /api/v1/audit-logs/{id}`, mirroring the S2.3
  contract (SuperAdmin only, newest first, the filters and their validation, a filter-bound cursor,
  `404 audit.log.not_found`). Its cursor is a test fake (base64url JSON, not integrity-protected).
- SuperAdmin two-factor authentication (S2.5c): the S2.5b contract. A correct SuperAdmin password
  answers `202 {step, expiresAt}` with only the HttpOnly `lp_2fa` challenge cookie (`Path=/api/v1`,
  `SameSite=Strict`, 5 minutes absolute, no session); `POST /api/v1/auth/2fa/verify`,
  `/api/v1/me/2fa/setup`, `/api/v1/me/2fa/enable` and `/api/v1/me/2fa/recovery-codes`; single-use
  challenges rotated on every step (same expiry), superseded by a newer sign-in; RFC 6238 TOTP
  (SHA-1, 6 digits, 30 s, ±1 step, no replay); 10 one-time recovery codes; lockout after 5 wrong
  codes (then the generic `auth.invalid_credentials`); enabling ends every session. Its secrets and
  codes are fake test data. `POST /__stub/users` takes `twoFactor: true` (an enrolled SuperAdmin; the
  user view returns the fake secret and codes) and `challengeSeconds` (a shorter challenge lifetime);
  requests in the two-factor step are attributed to the challenge's user for the log and faults.
  `tests/e2e/support/totp.ts` computes codes (`nextCode` never reuses a time step).

It deliberately closes the connection for `/api/v1/system/*`, so the `/dev/health` error states stay
covered. Tests create their own users and sessions through its `/__stub/*` control endpoints (which
reject browser requests) with the helpers in `tests/e2e/support/stub.ts`. The stub logs the requests
it receives, including the Next.js server's own `GET /api/v1/me`, so tests can check what the server
forwards.

Role mappings and injected faults live in per-test **worlds** (S2.2): every user belongs to one world
(by default its own), so parallel desktop and mobile tests never share state. Controls under
`/__stub/worlds/{world}/`: `GET`/`PUT roles/{role}` reads and sets mappings, `POST faults` injects a
fault for the next matching request of that world's users (`respond` with a status and body, `drop`
the connection, an `invalid` non-JSON answer, a `delay`, or `commit-drop`: processed, then the answer
is lost). Helpers: `newWorld`, `setRolePermissions`, `rolePermissionsIn`, `injectFault`
(`tests/e2e/support/stub.ts`) and `tests/e2e/support/roles.ts`. Audit events of a world are set
with `PUT audit-logs` (`setAuditLogs`; helpers in `tests/e2e/support/audit.ts`), and the request log
records each request's query string. The academic endpoints (L1.3) are served per world by
`tests/e2e/support/stub-academic.mjs`, an in-memory mirror of the academic contract (the provisional
edition, Classes 5–12, the four levels, translations, the lifecycle with Rules A and B, versions and
the `academic.*` errors); injected faults apply to them too.

`npm run test:e2e:csp-rollback` (`playwright.csp-rollback.config.ts`, `tests/e2e-csp-rollback/`, S2.7 step 3) builds
the app with the CSP rollback switch `FRONTEND_CSP_MODE=report-only` (its own ports 15410/15490 and stub API) and
checks that it sends exactly the step 2 headers and reports without blocking. It builds into the same `.next` as
`test:e2e`, so never run the two at the same time. Production builds enforce the CSP by default
([frontend-architecture.md §5.8](../docs/architecture/frontend-architecture.md#58-content-security-policy-s27)).

`npm run test:e2e:api` (`playwright.api.config.ts`, `tests/e2e/integration/`) runs against the real
API at `NEXT_PUBLIC_API_BASE_URL`, one worker at a time (the API's rate limits and TOTP replay protection stay on).
The API must allow `http://localhost:<E2E_PORT>` in its CORS settings (development default: 15300 and 15400).

- Without `LP_IT_ACCOUNTS`: only the anonymous checks run (the API connection page, the API and frontend security
  headers exactly once, the enforced CSP with the real API origin, public pages without CSP violations); the
  authenticated specs are skipped.
- With `LP_IT_ACCOUNTS=<path to a JSON file>` (S2.8): also sign-in, panels and denied access per role, sessions,
  the SuperAdmin second step, Roles & Permissions editing (restored afterwards), the Audit log and the Security page
  (`real-api-*.spec.ts`; format in `tests/e2e/integration/support/real-api.ts`). **Only ever against DISPOSABLE test
  infrastructure** (a throwaway database with fake accounts, a throwaway JWT key and Data Protection certificate),
  never a real or shared database or real people. This is enforced for every authenticated spec: with
  `LP_IT_ACCOUNTS` set, `accounts()` (called before each test's first sign-in or write) **refuses to run** unless
  `LP_IT_DISPOSABLE=1`, `NEXT_PUBLIC_API_BASE_URL` is set explicitly in the environment, is an absolute http(s) URL and
  is not a Development API port (15080 or 15443) on any hostname, and Next.js resolves the same origin for the build
  (`API_INTERNAL_URL` unset or the same origin). Anonymous-only runs (no `LP_IT_ACCOUNTS`) are unchanged and need
  none of this. Student and Marketing accounts cannot be invited yet (S3/S4), so
  disposable test data sets their role after an AcademicAdmin invitation. The local setup is cross-origin; it does
  not prove the production single-host layout.
- L1.4: `real-api-academic.spec.ts` runs Admin › Academic structure against the real API (permissions, classes,
  subjects, the hierarchy, translations, the lifecycle, Rules A and B, reordering, CSRF/Origin, audit labels, both
  languages, CSP). It changes the AcademicAdmin role's stored permissions through the real Roles API and restores
  them afterwards, and creates uniquely named items on every run. The API's sign-in limits are fixed windows (5
  per account per 5 minutes, 10 per IP per minute), so start a complete `test:e2e:api` run more than 5 minutes after
  the previous run ended or after the fake accounts were provisioned: provisioning itself signs the SuperAdmin in,
  and those sign-ins count toward the same per-account limit. A complete run signs each fake account in at most 4
  times (SuperAdmin 4, AcademicAdmin 4, Student 2, Marketing 4; the sessions test in `real-api-roles.spec.ts` uses
  the Marketing account for this reason). The whole suite must stay within the API's existing per-account limit of 5
  sign-ins per 300 seconds: a spec that adds sign-ins must keep every account at or below it, without raising the
  limit.
- S4.2–S4.4 (real class scope): an AcademicAdmin sees only its assigned classes (default deny). As the fake
  SuperAdmin, the academic spec assigns the fake AcademicAdmin Class 9 on the Class access page (`/admin/class-access`),
  approves and revokes a class of the fake Student there, checks each change through the real API, and restores the
  previous classes through the API afterwards, so the disposable test data needs no class-access rows of its own.
- S4.5: the roles spec checks, within its existing sign-ins, that anonymous, Student and Marketing requests to the
  class-access API are refused and the Student's own `studentClassAccess`. The SuperAdmin spec (which runs last,
  because a suspension ends the fake Marketing account's sessions) assigns that account a class on the page, suspends
  and reactivates it through the real API, checks the effective classes and the audit trail, and restores both.
- C0: `real-api-content.spec.ts` (committed in `5bdda6a`) runs Admin › Learning content against the real API:
  permissions and class scope, CSRF/Origin, author ≠ reviewer, revision, supersede, withdrawal, restoration,
  archive rules, the real stale-save `409` and the audit trail. Content rows can never be deleted, so besides the
  shared check above it also checks, in `beforeAll` (the shared `assertDisposableTarget`), that the build's CSP
  `connect-src` contains that origin and no Development API origin. It needs the fake
  SuperAdmin and AcademicAdmin only. One isolated run of this spec alone passed 8 of 8 on 2026-11-29 UTC (2026-11-30
  local time); the complete `test:e2e:api` suite with it passed 50 of 50 on 2026-11-30 (PROJECT_STATUS "C0: Content
  governance").
  The mocked counterpart, `tests/e2e/content-workflow.spec.ts` (stub API, committed in `ce08f44`), is a separate
  test category.
- C.1d: `real-api-student-academic.spec.ts` checks Student academic browsing end to end against the real API, with
  nothing mocked.
  - **Fixture:** the fake SuperAdmin publishes a small test tree through the real admin API and approves one class
    for the fake Student, restoring the Student's previous classes afterwards.
  - **API checks:** approved and published items only, exact counts, the chapter-detail route, `no-store`, the
    translation fallback, paging, and `404` for an unapproved class and its items.
  - **Page checks:** the Student pages in English and Bangla, with topics loaded per chapter.
  - **Access checks:** `403` for AcademicAdmin and Marketing, revoked access, and sign-out.
  - **Sign-in wait:** before its four sign-ins it **waits about 61 seconds**, one fixed window of the API's per-IP
    sign-in limit. The roles spec just before it uses most of a window, and the wait keeps it and the SuperAdmin spec
    after it within the limit. A complete `test:e2e:api` run now takes **about 3.4 minutes** (approximate; it depends
    on the machine and the build).
- Known stub limitation (S4.4, owner decision D-6): the academic stub applies no class scope (any AcademicAdmin
  sees every class). Stub specs therefore make no class-scope security claims; the real-API academic spec checks
  the server's scope (the AcademicAdmin's own class list, and `404` for an unassigned class).

Both e2e builds set `ENABLE_DEV_PAGES=true` and `LOCALE_FALLBACK=bn`. What each spec covers:
[localization.md §8](../docs/architecture/localization.md#8-testing-and-verification).

### Ports

| Purpose                         | Variable        | Default |
| ------------------------------- | --------------- | ------- |
| Dev server (`npm run dev`)      | `PORT`          | 15300   |
| E2E server (`npm run test:e2e`) | `E2E_PORT`      | 15400   |
| Test-only stub API (`test:e2e`) | `STUB_API_PORT` | 15480   |

- The defaults are defined once, in `scripts/ports.mjs`. `scripts/dev.mjs` starts `next dev` with
  them, and `playwright.config.ts` reads `E2E_PORT`. An explicit `npm run dev -- --port <n>` still
  wins.
- Override them in the shell, not in `.env.local`: the port is chosen before Next.js loads env files.
  Bash: `PORT=3000 npm run dev`. PowerShell: `$env:PORT=3000; npm run dev`.
- Why not 3000/3100: on the main development machine, Windows' dynamic port range is 1024–15000,
  and WinNAT/Hyper-V reserves blocks inside it (currently including 3000 and 3100), which fails with
  `EACCES`. 15300 and 15400 are outside that range. Check with
  `netsh int ipv4 show excludedportrange protocol=tcp`. Details: `PROJECT_STATUS.md`, note #12.
- If you change a port, add its origin (`http://localhost:<port>`) to the API's `Cors:AllowedOrigins`
  (development: `appsettings.Development.json`, or `Cors__AllowedOrigins__N`). Otherwise browser
  calls to the API fail with a CORS error.

## Environment

The root [`.env.example`](../.env.example) is the single template. Next.js reads env files only from
`frontend/`, so copy its **Frontend (Next.js)** section into `frontend/.env.local` (git-ignored).

| Variable                   | Scope       | Purpose                                                                                                             |
| -------------------------- | ----------- | ------------------------------------------------------------------------------------------------------------------- |
| `NEXT_PUBLIC_API_BASE_URL` | Browser     | **The** API base URL (`http://localhost:15080` locally). Required for API calls.                                    |
| `NEXT_PUBLIC_SITE_URL`     | Browser     | Public site origin, used as the metadata base (optional in development)                                             |
| `API_INTERNAL_URL`         | Server only | Optional. Private API address for Server Components (e.g. inside Docker); falls back to `NEXT_PUBLIC_API_BASE_URL`  |
| `ENABLE_DEV_PAGES`         | Server only | `true` builds the `/dev/*` pages into a production build (e2e only). Always on in `next dev`                        |
| `LOCALE_FALLBACK`          | Server only | **Required.** `bn` or `en`: language used when the platform default cannot be read from the API. Checked at startup |

- Access goes through `src/config/env.ts` (browser-safe) and `src/config/env.server.ts`
  (`server-only`: importing it into client code fails the build). Components never read
  `process.env` directly.
- Values are validated with Zod **when the API client is first used**, so pages that make no API
  calls work without the variables. A missing or invalid URL fails with a clear message.
- `NEXT_PUBLIC_*` values are embedded in the browser bundle. Never put a secret in one.

## Folder structure

```text
src/
├── app/                      Routes (App Router)
│   ├── [locale]/             Every page, rendered once per language (bn, en)
│   │   ├── (public)/         Public website: layout (header/footer) + home page
│   │   ├── (auth)/           login, register, forgot-password, reset-password, accept-invitation
│   │   ├── student/ admin/ marketing/   Panels: layout (PanelShell), dashboard, loading, error
│   │   ├── dev/              Development-only pages (404 in production builds): health/
│   │   ├── [...rest]/        Unknown paths → localized 404
│   │   ├── layout.tsx        The only root layout: <html lang>, fonts, metadata, providers
│   │   ├── providers.tsx     Client provider composition root (empty for now)
│   │   └── loading.tsx error.tsx not-found.tsx
│   ├── global-error.tsx      Last-resort boundary (both languages, outside the providers)
│   └── icon.svg              App icon
├── components/
│   ├── ui/                   shadcn/ui primitives (owned, generated by the shadcn CLI)
│   ├── shared/               PageHeader, EmptyState, LoadingState, LoadingSkeleton, ErrorState,
│   │                         RouteError, FormField
│   └── layouts/              PublicHeader, PublicMobileNav, PublicFooter, PanelShell, PanelNav,
│                             PanelTopbar, PanelBreadcrumbs, SiteLogo, SkipLink, LanguageSwitcher
├── i18n/                     locales.ts, paths.ts, request.ts (next-intl), server.ts, link.tsx,
│                             formats.ts (named formats, Western digits)
├── proxy.ts                  Language routing and the lp_locale cookie (Next.js 16 middleware)
├── instrumentation.ts        Startup check of LOCALE_FALLBACK (instrumentation-node.ts)
├── features/<module>/        Module code (components, api, hooks, schemas). Now: features/account
│                             (Security page: account summary, sessions, change password), features/auth
│                             (login, forgot-password and token password forms, user menu, schemas,
│                             fragment-token, ["me"] query), features/diagnostics
├── hooks/                    Shared React hooks (empty)
├── services/                 Cross-feature API services: system.ts (/api/v1/system/*),
│                             localization.ts (/api/v1/localization), auth.ts (/api/v1/auth/*),
│                             me.ts (/api/v1/me/*)
├── types/                    Shared types (empty)
├── config/                   site.ts (brand name), env.ts, env.server.ts, navigation.ts
├── lib/
│   ├── api/                  client.ts (core + browser client), server.ts, errors.ts,
│   │                         schema.ts (GENERATED by `npm run api:types`)
│   ├── auth/                 roles.ts (role and panel-access definitions); constants.ts, csrf.ts,
│   │                         refresh.ts, browser-auth.ts, forwarded-cookie.ts (S1.7a); return-to.ts,
│   │                         session.server.ts (getCurrentUser, requirePanel), session-ended.ts (S1.7b)
│   ├── query-client.ts       TanStack Query defaults
│   └── format.ts             formatNumber / formatDate (Western digits)
└── styles/globals.css        Design tokens and base styles
messages/{bn,en}/             Message catalogs, one JSON file per namespace (see messages/README.md)
scripts/                      ports.mjs, dev.mjs (npm run dev), api-types.mjs (npm run api:types),
                              check-messages.mjs (npm run i18n:check)
tests/e2e/                    Playwright specs; support/ helpers and the test-only stub API;
                              integration/ needs the real API
tests/unit/                   Node logic tests (npm run test:unit); support/fake-api.ts
```

Deviations from the planned structure: environment config lives in `src/config/` (not
`src/lib/config/`), and there is no `lib/utils`: shadcn now uses the `cn` package (by the shadcn
maintainers; replaces `clsx` + `tailwind-merge`) directly, so a local wrapper would only duplicate it.

## Routes

| Route                                                         | Area   | Notes                                                                                                                                                                                          |
| ------------------------------------------------------------- | ------ | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| `/bn`, `/en`                                                  | Public | Hero, platform introduction (`#about`), benefits (`#benefits`), features (`#features`), call to action. Static copy, no statistics or testimonials.                                            |
| `/{bn,en}/login`                                              | Auth   | Sign-in (S1.7b). With a panel `returnTo`, first a silent session resume. No remember-me                                                                                                        |
| `/{bn,en}/register`                                           | Auth   | Information page: accounts are created by invitation. Linked from the login page only                                                                                                          |
| `/{bn,en}/forgot-password`                                    | Auth   | Requests a reset link (S1.7c). One generic confirmation, whether or not the address has an account                                                                                             |
| `/{bn,en}/reset-password`, `/accept-invitation`               | Auth   | Email links (`#token=…`, S1.7c): the token is read from the fragment, removed from the address bar at once and kept in memory; sets a password, then offers Log in (never signs in). `noindex` |
| `/student`, `/admin`, `/marketing`                            | Panels | No language prefix (cookie language). Signed in only: the proxy redirects without `lp_at`, the layout checks `GET /me` and the role. User menu with sign-out. `noindex`                        |
| `/student/security`, `/admin/security`, `/marketing/security` | Panels | Profile › Security (S1.7d): read-only account summary, signed-in sessions (fetched in the browser only; this device marked; confirmed endings), password change                                |
| `/dev/health`                                                 | Dev    | API connection check: server → API and browser → API (CORS). Development only (404 in production builds unless `ENABLE_DEV_PAGES=true`), `noindex`                                             |
| `/`, `/login` … (no prefix)                                   | –      | 307 to the visitor's language (`/bn/...` or `/en/...`)                                                                                                                                         |
| anything else                                                 | –      | Localized 404                                                                                                                                                                                  |

## Design system

Defined in `src/styles/globals.css` with Tailwind v4 `@theme`. Components use semantic utilities
(`bg-primary`, `text-muted-foreground`, `bg-success/10`), never raw colors.

- **Colors** (OKLCH, light in `:root`, dark in `.dark`): `background`/`foreground`, `card`,
  `popover`, `primary` (indigo-blue), `secondary` (blue-grey), `accent` (teal), `muted`, `border`,
  `input`, `ring`, status colors `destructive`, `success`, `warning`, `info` (each with a
  `-foreground`), `sidebar-*`, `chart-1…5`. All text/background pairs meet WCAG AA (4.5:1) in both
  themes. Dark mode activates with the `dark` class on `<html>`; there is no toggle yet.
- **Typography:** Inter (`font-sans`, body) and Plus Jakarta Sans (`font-heading`, `h1`–`h4`),
  loaded with `next/font`, with Noto Sans Bengali as the fallback for Bengali glyphs in both stacks
  (taller line height on Bangla pages). Tailwind's default type scale.
- **Radius:** one base `--radius` (0.75rem) with a derived `rounded-sm` … `rounded-4xl` scale.
- **Elevation:** `shadow-card` (resting surfaces), `shadow-raised` (hover/overlays).
- **Layout:** `page-container` utility (max width 80rem, responsive gutters) for public pages; panels
  use `PanelShell` (sidebar from `lg`, drawer below).
- **Accessibility:** skip link, landmark roles and labelled navigation, `aria-current` on the active
  link, visible focus rings, `prefers-reduced-motion` respected, 36–40px default control heights.

## Components

- **`components/ui`** (shadcn/ui): alert, alert-dialog, badge, breadcrumb, button, card, checkbox,
  dialog, dropdown-menu, input, label, select, separator, sheet, skeleton, table, textarea.
  Local changes: `info`/`success`/`warning` variants on Alert and Badge; larger Button sizes.
  Add more with `npx shadcn@latest add <name>`.
- **`components/shared`**: `PageHeader`, `EmptyState`, `LoadingState` (spinner),
  `LoadingSkeleton` (`page` / `cards` / `list`), `ErrorState`, `RouteError` (body of `error.tsx`
  boundaries; logs the error, shows a friendly message and the digest as a reference), `FormField`
  (label, help text and error with ARIA wiring).

## Navigation

All menus are defined in `src/config/navigation.ts`, separately per area (`publicNav`,
`publicAuthLinks`, `panelConfigs.student|admin|marketing`). **Only add a link once its page exists.**
Module pages add their own nav entries.

## Localization

Every page exists in Bangla (`bn`) and English (`en`). Full reference:
[docs/architecture/localization.md](../docs/architecture/localization.md).

- **Text:** all interface text lives in `messages/{bn,en}/<namespace>.json` and is read with
  `useTranslations` / `getTranslations`. ESLint `react/jsx-no-literals` rejects text literals in
  `src/app` and `src/components` (not `components/ui`). Conventions, glossary and review status:
  [messages/README.md](messages/README.md). **The Bangla texts are drafts awaiting native-speaker
  review.**
- **Routing:** public and auth pages carry the language in the URL; panels and `/dev` stay unprefixed
  and take it from the `lp_locale` cookie. `src/proxy.ts` handles redirects, rewrites and the cookie,
  which only page loads write (never router prefetches).
- **Language switcher:** in the public header, the auth layout and the panel top bar; plain links that
  work without JavaScript.
- **Numbers and dates:** Western digits only, through `lib/format.ts` and the named formats in
  `i18n/formats.ts`.

## API client

- `lib/api/client.ts`: `createApiClient()` core and `apiClient` for the browser
  (`NEXT_PUBLIC_API_BASE_URL`, `credentials: "include"`). JSON bodies (or `FormData`), query
  parameters, custom headers, `AbortSignal`, Next.js fetch cache options, 204 handling. Every
  request carries an `X-Correlation-Id` (the same one on its retry). An optional request policy adds
  per-attempt headers and one retry; a request is sent at most twice.
- **Authentication plumbing (S1.7a):** the browser `apiClient` sends the in-memory anti-forgery token
  as `X-CSRF-TOKEN` on state-changing requests (one retry with a new token on `auth.csrf_invalid`),
  and refreshes the session once on a `401` outside `/api/v1/auth/`, coordinated across tabs with
  Web Locks (`browserAuth.session.refresh()` is the silent refresh). Details:
  [frontend-architecture.md §5](../docs/architecture/frontend-architecture.md#5-auth-handling-on-the-frontend-from-s1-design-in-security-zonemd-5).
- `lib/api/server.ts`: `serverApiClient` for anonymous Server Component calls (`server-only`;
  `API_INTERNAL_URL` when set, otherwise `NEXT_PUBLIC_API_BASE_URL`), and the read-only
  `authenticatedServerApiClient`, which forwards only a well-formed `lp_at` cookie and always uses
  `cache: "no-store"`.
- Both clients send `Accept-Language` with the current interface language; API errors are shown by
  their stable `code` from `common.apiErrors`.
- `lib/api/errors.ts`: `ApiError` with `status`, `code`, `title`, `detail`, `fieldErrors`,
  `traceId` and `correlationId`, parsed from the API's ProblemDetails. Network failures, timeouts and
  aborts become `ApiError`s with `status: 0` and a `client.*` code. `getUserFacingMessage()` never
  exposes internals.
- Tokens live only in HttpOnly cookies set by the API: never in `localStorage`, `sessionStorage`,
  URLs or logs, and never readable by JavaScript. The CSRF token is held in memory only.
- **Types:** `lib/api/schema.ts` is generated from the API's OpenAPI document by
  `npm run api:types` (API running in Development) and committed. Never write API response types by
  hand; derive them from `components["schemas"][...]`. Regenerating is deterministic, so a diff means
  the backend contract changed. The file is excluded from Prettier and ESLint.
  `openapi-typescript` 7.13 declares `typescript ^5` as a peer dependency. `package.json` `overrides`
  points it at the project's TypeScript 6.0, and the generated output was verified with it.
- **Services:** one function per endpoint, taking the client as a parameter
  (`getSystemHealth(serverApiClient)` on the server, `getSystemHealth(apiClient)` in the browser), e.g.
  `src/services/system.ts`. Module endpoints go in `features/<module>/api/`.

## Deferred work

| Later step                     | Frontend work                                                                                                                                                                                                                                                                          |
| ------------------------------ | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Deployment step (TBD)          | Frontend Dockerfile, CI running lint/typecheck/build/e2e                                                                                                                                                                                                                               |
| S1 (S1.7e–S1.7f)               | Further signed-in tests, final S1.7 documentation and verification. Done: S1.7a (client foundation), S1.7b (sign-in, resume, guards, user menu, saved language), S1.7c (forgot/reset password, invitation acceptance), S1.7d (Profile › Security). Admin › Users is excluded from S1.7 |
| Business modules (L, P, S2–S3) | Module pages under `features/`, their navigation entries, real dashboard content                                                                                                                                                                                                       |
| Later                          | Theme toggle (`next-themes`), sitemap/robots, structured data, CMS-managed public pages, final brand name and copy                                                                                                                                                                     |
