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
│   │   │   ├── client.ts        # createApiClient() core + browser client: base URL, credentials, ProblemDetails parsing
│   │   │   ├── server.ts        # Server Component client: API_INTERNAL_URL (server-only); forwards the session from S1
│   │   │   ├── errors.ts        # ApiError type and helpers mapping `code` and `errors` to UI
│   │   │   └── schema.ts        # GENERATED from OpenAPI (`npm run api:types`). Do not edit by hand.
│   │   └── auth/                # roles.ts now; session helpers and role guards from S1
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
- Development-only diagnostics live under `app/dev/` (`/dev/health`). They return 404 in production builds unless `ENABLE_DEV_PAGES=true` is set at build time.
- The error path: the client parses `application/problem+json` into a typed `ApiError { status, code, title, detail, errors, traceId, correlationId }`.
  - Field errors (`errors`) are mapped into React Hook Form with `setError`.
  - Known `code` values map to friendly messages, for example `subscription.required` shows an upgrade prompt.
  - Unknown errors show a generic message plus the `correlationId`, for support. It matches the API's log lines.
- **No fake data.** If a screen needs data, the module implements the real backend endpoint. Demo/seed data comes only from clearly-labelled backend seeders.

## 5. Auth Handling on the Frontend (from S1; design in [security-zone.md](../modules/security-zone.md) §5)

- **Tokens:** they live in `HttpOnly` cookies set by the API (`lp_at`, `lp_rt`). They are never stored in `localStorage` and never readable by JS.
- **Anti-forgery token:** the browser client fetches it from `GET /api/v1/auth/csrf`, keeps it in memory, sends it as `X-CSRF-TOKEN` on every state-changing request, and fetches a new one after sign-in and sign-out.
- **Refresh:** on `401`, the browser client calls `POST /api/v1/auth/refresh` **once**, serialized across tabs with the Web Locks API, then retries. On `409 auth.refresh_in_progress` it waits and retries. If the refresh fails, it redirects to the login page.
- **Server Components** forward the `lp_at` cookie and `Accept-Language` through `serverApiClient`. Panel layouts call `GET /api/v1/me` and redirect when there is no valid session or the role doesn't match the area. A 401 during server rendering triggers a client-side refresh, then a re-render.
- **`proxy.ts`** (Next 16's name for `middleware.ts`): a coarse redirect only (no session cookie → login page), plus the public-area locale redirect. This is a UX convenience, not security.
- **Menus** are built from `config/navigation.ts`, filtered by role or permission. Hidden menu items are **not** a security measure. The API enforces every rule.
- **Language** never changes what a user may see; it only changes how it is presented.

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
