# LearningPlatform frontend

Next.js frontend of the Educational Learning Platform (Class 5–12). It lives in the monorepo next to
the ASP.NET Core API in `../backend`. Architecture and conventions:
[docs/architecture/frontend-architecture.md](../docs/architecture/frontend-architecture.md).

**Status: foundation only (roadmap step F2).** The app contains the five route areas, the design
system, shared components and the API client foundation. It has no business features, no real
authentication and makes no API calls yet.

## Stack

| Concern         | Choice                                                                           |
| --------------- | -------------------------------------------------------------------------------- |
| Framework       | Next.js 16.4 (App Router, Turbopack, Cache Components enabled)                   |
| UI              | React 19.3, TypeScript 6.0 (`strict`, `noUncheckedIndexedAccess`)                |
| Styling         | Tailwind CSS 4.3 (CSS-first config in `src/styles/globals.css`)                  |
| Components      | shadcn/ui (Radix primitives, `radix-nova` style), Lucide icons                   |
| Validation      | Zod 4 (environment configuration)                                                |
| Quality         | ESLint 9 flat config (`eslint-config-next`), Prettier 3 + Tailwind class sorting |
| Tests           | Playwright smoke tests (Chromium, desktop and mobile viewports)                  |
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
| `npm run test:e2e`                | Builds the app, serves it on `E2E_PORT` (default 15400), runs Playwright |

First time only, before `test:e2e`: `npx playwright install chromium`.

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
- If you change the dev port, the API's development CORS list must include the new origin
  (`http://localhost:<port>`), once the frontend calls the API from the browser (Step 5).

## Environment

The root [`.env.example`](../.env.example) is the single template. Next.js reads env files only from
`frontend/`, so copy its **Frontend (Next.js)** section into `frontend/.env.local` (git-ignored).

| Variable                   | Scope       | Purpose                                                                   |
| -------------------------- | ----------- | ------------------------------------------------------------------------- |
| `NEXT_PUBLIC_API_BASE_URL` | Browser     | API URL for Client Components (e.g. `http://localhost:5080`)              |
| `NEXT_PUBLIC_SITE_URL`     | Browser     | Public site origin, used as the metadata base (optional in development)   |
| `API_INTERNAL_URL`         | Server only | API URL for Server Components (private network address in Docker/hosting) |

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
│   ├── (public)/             Public website: layout (header/footer) + home page
│   ├── (auth)/               login, register, forgot-password, reset-password
│   ├── student/ admin/ marketing/   Panels: layout (PanelShell), dashboard, loading, error
│   ├── layout.tsx            Root: fonts, metadata, providers
│   ├── providers.tsx         Client provider composition root (empty for now)
│   ├── loading.tsx error.tsx global-error.tsx not-found.tsx
│   └── icon.svg              App icon
├── components/
│   ├── ui/                   shadcn/ui primitives (owned, generated by the shadcn CLI)
│   ├── shared/               PageHeader, EmptyState, LoadingState, LoadingSkeleton, ErrorState,
│   │                         RouteError, FormField
│   └── layouts/              PublicHeader, PublicMobileNav, PublicFooter, PanelShell, PanelNav,
│                             PanelTopbar, PanelBreadcrumbs, SiteLogo, SkipLink
├── features/<module>/        Module code (components, api, hooks, schemas). Now: features/auth
├── hooks/                    Shared React hooks (empty)
├── services/                 Cross-feature services (empty)
├── types/                    Shared types (empty)
├── config/                   site.ts, env.ts, env.server.ts, navigation.ts
├── lib/
│   ├── api/                  client.ts (core + browser client), server.ts, errors.ts
│   └── auth/                 roles.ts (role and panel-access definitions)
└── styles/globals.css        Design tokens and base styles
tests/e2e/                    Playwright smoke tests
```

Deviations from the planned structure: environment config lives in `src/config/` (not
`src/lib/config/`), and there is no `lib/utils`: shadcn now uses the `cn` package (by the shadcn
maintainers; replaces `clsx` + `tailwind-merge`) directly, so a local wrapper would only duplicate it.

## Routes

| Route                                                        | Area   | Notes                                                                                                                                               |
| ------------------------------------------------------------ | ------ | --------------------------------------------------------------------------------------------------------------------------------------------------- |
| `/`                                                          | Public | Hero, platform introduction (`#about`), benefits (`#benefits`), features (`#features`), call to action. Static copy, no statistics or testimonials. |
| `/login`, `/register`, `/forgot-password`, `/reset-password` | Auth   | Form UI only, rendered disabled with an "Accounts are not available yet" notice                                                                     |
| `/student`, `/admin`, `/marketing`                           | Panels | Shell + dashboard with an empty state. `noindex`. **Not access-protected yet.**                                                                     |
| anything else                                                | –      | Custom 404                                                                                                                                          |

## Design system

Defined in `src/styles/globals.css` with Tailwind v4 `@theme`. Components use semantic utilities
(`bg-primary`, `text-muted-foreground`, `bg-success/10`), never raw colors.

- **Colors** (OKLCH, light in `:root`, dark in `.dark`): `background`/`foreground`, `card`,
  `popover`, `primary` (indigo-blue), `secondary` (blue-grey), `accent` (teal), `muted`, `border`,
  `input`, `ring`, status colors `destructive`, `success`, `warning`, `info` (each with a
  `-foreground`), `sidebar-*`, `chart-1…5`. All text/background pairs meet WCAG AA (4.5:1) in both
  themes. Dark mode activates with the `dark` class on `<html>`; there is no toggle yet.
- **Typography:** Inter (`font-sans`, body) and Plus Jakarta Sans (`font-heading`, `h1`–`h4`),
  loaded with `next/font`. Tailwind's default type scale.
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

## API client

- `lib/api/client.ts`: `createApiClient()` core and `apiClient` for the browser
  (`NEXT_PUBLIC_API_BASE_URL`, `credentials: "include"`). JSON bodies (or `FormData`), query
  parameters, custom headers, `AbortSignal`, Next.js fetch cache options, 204 handling. Every
  request carries an `X-Correlation-Id`.
- `lib/api/server.ts`: `serverApiClient` for Server Components (`API_INTERNAL_URL`, `server-only`).
- `lib/api/errors.ts`: `ApiError` with `status`, `code`, `title`, `detail`, `fieldErrors`,
  `traceId` and `correlationId`, parsed from the API's ProblemDetails. Network failures, timeouts and
  aborts become `ApiError`s with `status: 0` and a `client.*` code. `getUserFacingMessage()` never
  exposes internals.
- Tokens are never stored in `localStorage`; authentication will use HttpOnly cookies set by the API.

## Deferred work

| Later step                     | Frontend work                                                                                                                                                                                                                                           |
| ------------------------------ | ------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| F3 (Docker, PostgreSQL, Redis) | Frontend Dockerfile, CI running lint/typecheck/build/e2e                                                                                                                                                                                                |
| S1 / API integration           | Real login/registration, session handling, route-area guard (`proxy.ts`) and role checks using `lib/auth/roles.ts`, session forwarding in `lib/api/server.ts`, TanStack Query provider, React Hook Form, OpenAPI type generation (`openapi-typescript`) |
| Business modules (L, P, S2–S3) | Module pages under `features/`, their navigation entries, real dashboard content                                                                                                                                                                        |
| Later                          | Theme toggle (`next-themes`), sitemap/robots, structured data, CMS-managed public pages, final brand name and copy                                                                                                                                      |
