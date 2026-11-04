# LearningPlatform frontend

Next.js frontend of the Educational Learning Platform (Class 5–12). It lives in the monorepo next to
the ASP.NET Core API in `../backend`. Architecture and conventions:
[docs/architecture/frontend-architecture.md](../docs/architecture/frontend-architecture.md).

**Status: foundation, API integration and Bangla/English localization (F2, Step 5, F4).** The app
contains the five route areas in both languages, the design system, shared components, the API client
with generated API types, and a development-only API connection check (`/dev/health`). It has no
business features and no real authentication yet.

## Stack

| Concern         | Choice                                                                           |
| --------------- | -------------------------------------------------------------------------------- |
| Framework       | Next.js 16.4 (App Router, Turbopack, Cache Components enabled)                   |
| UI              | React 19.3, TypeScript 6.0 (`strict`, `noUncheckedIndexedAccess`)                |
| Styling         | Tailwind CSS 4.3 (CSS-first config in `src/styles/globals.css`)                  |
| Components      | shadcn/ui (Radix primitives, `radix-nova` style), Lucide icons                   |
| Localization    | next-intl 4 (Bangla `bn`, English `en`); see [Localization](#localization)       |
| Validation      | Zod 4 (environment configuration)                                                |
| Quality         | ESLint 9 flat config (`eslint-config-next`), Prettier 3 + Tailwind class sorting |
| Tests           | Playwright (Chromium, desktop and mobile viewports), in both languages           |
| Package manager | npm                                                                              |

Requires Node.js 20.9 or newer (developed on Node 24).

## Getting started

```bash
cd frontend
npm install
cp ../.env.example .env.local   # then keep only the "Frontend (Next.js)" section
npm run dev                      # http://localhost:15300
```

## Commands

| Command                           | What it does                                                             |
| --------------------------------- | ------------------------------------------------------------------------ |
| `npm run dev`                     | Development server on `PORT` (default 15300)                             |
| `npm run build`                   | Production build                                                         |
| `npm run start`                   | Serve the production build                                               |
| `npm run lint`                    | ESLint                                                                   |
| `npm run typecheck`               | Generates Next.js route types, then `tsc --noEmit`                       |
| `npm run format` / `format:check` | Prettier write / check                                                   |
| `npm run i18n:check`              | Message catalogs: identical keys in `bn`/`en`, named number formats      |
| `npm run test:e2e`                | Builds the app, serves it on `E2E_PORT` (default 15400), runs Playwright |
| `npm run test:e2e:api`            | Frontend ↔ API integration tests; the API must be running                |
| `npm run api:types`               | Regenerates `src/lib/api/schema.ts` from the running API's OpenAPI       |

First time only, before `test:e2e`: `npx playwright install chromium`.

Playwright projects: `desktop` and `mobile` run the page specs (smoke, i18n, content) and `proxy` the
HTTP-level language routing tests (`npm run test:e2e`, no API needed). `integration` runs
`tests/e2e/integration/` (`npm run test:e2e:api`) against the API at `NEXT_PUBLIC_API_BASE_URL`, which
must allow `http://localhost:<E2E_PORT>` in its CORS settings (development default: 15300 and 15400).
The e2e build sets `ENABLE_DEV_PAGES=true` and `LOCALE_FALLBACK=bn`. What each spec covers:
[localization.md §8](../docs/architecture/localization.md#8-testing-and-verification).

### Ports

| Purpose                         | Variable   | Default |
| ------------------------------- | ---------- | ------- |
| Dev server (`npm run dev`)      | `PORT`     | 15300   |
| E2E server (`npm run test:e2e`) | `E2E_PORT` | 15400   |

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
│   │   ├── (auth)/           login, register, forgot-password, reset-password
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
├── features/<module>/        Module code (components, api, hooks, schemas). Now: features/auth,
│                             features/diagnostics (API connection check)
├── hooks/                    Shared React hooks (empty)
├── services/                 Cross-feature API services: system.ts (/api/v1/system/*),
│                             localization.ts (/api/v1/localization)
├── types/                    Shared types (empty)
├── config/                   site.ts (brand name), env.ts, env.server.ts, navigation.ts
├── lib/
│   ├── api/                  client.ts (core + browser client), server.ts, errors.ts,
│   │                         schema.ts (GENERATED by `npm run api:types`)
│   ├── auth/                 roles.ts (role and panel-access definitions)
│   └── format.ts             formatNumber / formatDate (Western digits)
└── styles/globals.css        Design tokens and base styles
messages/{bn,en}/             Message catalogs, one JSON file per namespace (see messages/README.md)
scripts/                      ports.mjs, dev.mjs (npm run dev), api-types.mjs (npm run api:types),
                              check-messages.mjs (npm run i18n:check)
tests/e2e/                    Playwright specs; support/ shared helpers; integration/ needs the API
```

Deviations from the planned structure: environment config lives in `src/config/` (not
`src/lib/config/`), and there is no `lib/utils`: shadcn now uses the `cn` package (by the shadcn
maintainers; replaces `clsx` + `tailwind-merge`) directly, so a local wrapper would only duplicate it.

## Routes

| Route                                                                | Area   | Notes                                                                                                                                               |
| -------------------------------------------------------------------- | ------ | --------------------------------------------------------------------------------------------------------------------------------------------------- |
| `/bn`, `/en`                                                         | Public | Hero, platform introduction (`#about`), benefits (`#benefits`), features (`#features`), call to action. Static copy, no statistics or testimonials. |
| `/{bn,en}/login`, `/register`, `/forgot-password`, `/reset-password` | Auth   | Form UI only, rendered disabled with an "accounts are not available yet" notice                                                                     |
| `/student`, `/admin`, `/marketing`                                   | Panels | No language prefix (cookie language). Shell + dashboard with an empty state. `noindex`. **Not access-protected yet.**                               |
| `/dev/health`                                                        | Dev    | API connection check: server → API and browser → API (CORS). Development only (404 in production builds unless `ENABLE_DEV_PAGES=true`), `noindex`  |
| `/`, `/login` … (no prefix)                                          | –      | 307 to the visitor's language (`/bn/...` or `/en/...`)                                                                                              |
| anything else                                                        | –      | Localized 404                                                                                                                                       |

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
  request carries an `X-Correlation-Id`.
- `lib/api/server.ts`: `serverApiClient` for Server Components (`server-only`; `API_INTERNAL_URL`
  when set, otherwise `NEXT_PUBLIC_API_BASE_URL`).
- Both clients send `Accept-Language` with the current interface language; API errors are shown by
  their stable `code` from `common.apiErrors`.
- `lib/api/errors.ts`: `ApiError` with `status`, `code`, `title`, `detail`, `fieldErrors`,
  `traceId` and `correlationId`, parsed from the API's ProblemDetails. Network failures, timeouts and
  aborts become `ApiError`s with `status: 0` and a `client.*` code. `getUserFacingMessage()` never
  exposes internals.
- Tokens are never stored in `localStorage`; authentication will use HttpOnly cookies set by the API.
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

| Later step                     | Frontend work                                                                                                                                                                                                                                                                                                                            |
| ------------------------------ | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| Deployment step (TBD)          | Frontend Dockerfile, CI running lint/typecheck/build/e2e                                                                                                                                                                                                                                                                                 |
| S1                             | Real login/registration, session handling, the coarse session redirect in the existing `proxy.ts` (at the marked place, keeping its cookie rules), role checks using `lib/auth/roles.ts`, session forwarding in `lib/api/server.ts`, saved language preference, `validation` message namespace, TanStack Query provider, React Hook Form |
| Business modules (L, P, S2–S3) | Module pages under `features/`, their navigation entries, real dashboard content                                                                                                                                                                                                                                                         |
| Later                          | Theme toggle (`next-themes`), sitemap/robots, structured data, CMS-managed public pages, final brand name and copy                                                                                                                                                                                                                       |
