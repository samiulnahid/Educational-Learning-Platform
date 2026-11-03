# Frontend Architecture

## 1. Stack

- **Next.js** (App Router), **React**, **TypeScript** (`strict: true`)
- **Tailwind CSS** + **shadcn/ui** (components copied into the repo and owned by us)
- **TanStack Query** for client-side server state (mutations, polling, cache invalidation)
- **React Hook Form** + **Zod** for forms and client-side validation
- **openapi-typescript** for API types generated from the backend's OpenAPI document
- **Playwright** for end-to-end tests

## 2. Folder Structure (`frontend/`)

```
frontend/
├── public/
├── src/
│   ├── app/
│   │   ├── (public)/            # Public website, SEO pages (SSG/ISR/SSR)
│   │   │   ├── page.tsx         # Home
│   │   │   ├── about/ classes/ courses/ pricing/ demo-lessons/ contact/
│   │   │   └── layout.tsx       # Public header/footer
│   │   ├── (auth)/              # login, register, forgot-password
│   │   ├── student/             # Student panel  -> StudentShell layout
│   │   ├── admin/               # Admin panel    -> AdminShell layout
│   │   ├── marketing/           # Marketing panel -> MarketingShell layout
│   │   ├── sitemap.ts
│   │   ├── robots.ts
│   │   ├── layout.tsx           # Root: fonts, theme, providers
│   │   ├── not-found.tsx
│   │   └── error.tsx
│   ├── components/
│   │   ├── ui/                  # shadcn/ui primitives (Button, Input, Dialog, Table ...)
│   │   ├── layout/              # Shells, Sidebar, Topbar, Breadcrumbs, PageHeader
│   │   └── shared/              # DataTable, EmptyState, ErrorState, LoadingSkeleton, ConfirmDialog ...
│   ├── features/                # One folder per business module
│   │   └── <module>/
│   │       ├── api/             # Typed API functions for this module
│   │       ├── hooks/           # TanStack Query hooks (useClasses, useCreateClass)
│   │       ├── components/      # Module-specific UI
│   │       ├── schemas/         # Zod schemas for forms
│   │       └── types.ts         # Module types derived from generated API types
│   ├── lib/
│   │   ├── api/
│   │   │   ├── client.ts        # fetch wrapper: base URL, credentials, ProblemDetails parsing, refresh-on-401
│   │   │   ├── server-client.ts # Server Component variant: forwards auth cookie, uses API_INTERNAL_URL
│   │   │   ├── errors.ts        # ApiError type and helpers mapping `code` and `errors` to UI
│   │   │   └── schema.ts        # GENERATED from OpenAPI. Do not edit by hand.
│   │   ├── auth/                # Session helpers, role guards
│   │   └── utils.ts             # cn() and small pure helpers
│   ├── config/
│   │   ├── env.ts               # Zod-validated env access
│   │   └── navigation.ts        # Menu definitions per role/panel
│   ├── styles/globals.css       # Tailwind layers, design tokens (CSS variables)
│   └── middleware.ts            # Coarse route-area guard (redirects only)
├── tests/e2e/                   # Playwright
└── ...config files
```

## 3. Rendering Strategy

| Area | Strategy |
|---|---|
| Public marketing pages | Static generation with ISR (`revalidate`), using `generateMetadata`, JSON-LD structured data, `sitemap.ts` and `robots.ts` |
| Public catalog (classes, courses, pricing) | Server Components fetching public API endpoints, revalidated on a time interval or on demand |
| Student, Admin and Marketing panels | Dynamic (per-user). Server Components load the first view's data. Client Components handle interaction, filtering and mutations through TanStack Query. |
| Video player | Client Component. Obtains a signed playback token from the API and plays directly from Cloudflare Stream. |

Default to **Server Components**. Add `"use client"` only to the leaf components that need state, effects or browser APIs.

## 4. API Integration

- All HTTP calls go through `lib/api/client.ts` (browser) or `lib/api/server-client.ts` (server). Components never call `fetch` directly against the API.
- Request and response types come from the **generated** `schema.ts`. When the backend contract changes, run `npm run api:types` and fix the resulting type errors.
- The error path: the client parses `application/problem+json` into a typed `ApiError { status, code, title, detail, errors, traceId, correlationId }`.
  - Field errors (`errors`) are mapped into React Hook Form with `setError`.
  - Known `code` values map to friendly messages, for example `subscription.required` shows an upgrade prompt.
  - Unknown errors show a generic message plus the `correlationId`, for support. It matches the API's log lines.
- **No fake data.** If a screen needs data, the module implements the real backend endpoint. Demo/seed data comes only from clearly-labelled backend seeders.

## 5. Auth Handling on the Frontend

- Tokens live in `HttpOnly` cookies set by the API. They are never stored in `localStorage` and never readable by JS.
- `middleware.ts` redirects unauthenticated users away from `/student`, `/admin` and `/marketing`, and redirects users whose role claim doesn't match the area. This is a UX convenience, not security.
- Menus are built from `config/navigation.ts`, filtered by role or permission. Hidden menu items are **not** a security measure. The API enforces every rule.

## 6. Design System

- Design tokens (colors, radius, spacing, typography) are CSS variables in `globals.css`, consumed by Tailwind and shadcn/ui. Light mode first; dark mode is supported through the same tokens.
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
