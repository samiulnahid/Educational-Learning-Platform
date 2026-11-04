# Project Status

_Last updated: 2026-11-04_

## Status Summary

This file records the **actual** state of the project, not the empty-folder template in Master Instruction §1.3 (see "Master Instruction saved" below).

| Area (Master Instruction §1.3 / Part 17) | Status |
|---|---|
| Project | Educational Learning Platform (`LearningPlatform`) |
| Master Instruction | Created and verified: `docs/MASTER_INSTRUCTION.md` |
| Current phase | **Phase 0: Foundation.** F0–F3, Step 5 and S1-00 (architecture) are done and approved. **F4 Localization Foundation completed (F4.1–F4.6, 2026-11-04):** all six phases reviewed, approved and committed locally. S1 has **not** started. Next: the S1-00 readiness audit, after explicit approval. |
| Monorepo foundation (F0) | **Completed.** `frontend/`, `backend/`, `database/`, `infrastructure/`, `docs/`, root files and architecture docs exist. |
| Backend foundation (F1) | **Completed.** 8 projects, Clean Architecture references, DI, EF Core + Npgsql wiring, error handling, logging, versioning, Swagger, health checks. |
| .NET 10 migration (F1.1) | **Completed.** net10.0, SDK 10.0.114 |
| Frontend | **Foundation (F2) + API integration (Step 5).** Next.js 16.4 + React 19.3 + TypeScript 6.0 + Tailwind 4.3 + shadcn/ui. Public home page, auth page UI (disabled), Student/Admin/Marketing panel shells, design system, shared states. API client with generated OpenAPI types (`npm run api:types`), `services/system.ts`, development-only `/dev/health` page that calls the API from the server and from the browser. **Bangla/English (F4):** `next-intl`, `/bn` and `/en` public/auth URLs, unprefixed panels (`lp_locale` cookie, written by page loads only), language switcher, all interface text in `messages/{bn,en}` (6 namespaces, 171 keys); reference: `docs/architecture/localization.md`. **Bilingual (F4.3–F4.4):** `next-intl`, `/bn` and `/en` public/auth URLs, unprefixed panels (cookie `lp_locale`), language switcher, and all interface text in `messages/{bn,en}` (6 namespaces, 171 keys). Bangla texts are drafts pending native-speaker review. No business features, no real auth. See `frontend/README.md`. |
| Database | **PostgreSQL 18.6 runs in Docker** (host port 5433), the only local database for this project. The API connects to it, and `/health/ready` checks it. **First migration (F4.2):** `20261104040248_Platform_AddLanguagesAndSettings` (`platform.languages`, `platform.settings`). It is applied with `npm run db:migrate`. |
| Infrastructure | **Local Docker Compose (F3):** `infrastructure/docker/compose.yaml` with PostgreSQL 18.6, Redis 8.10.3 and optional pgAdmin 9.19 (`tools` profile), bound to 127.0.0.1, named volumes. Redis is wired into the backend (shared connection + readiness check). **Not yet:** Dockerfiles (API, Worker, frontend), Hangfire, CI. See `infrastructure/README.md`. |
| API | Platform endpoints only, on **http://localhost:15080**: `/health/live`, `/health/ready`, `GET /api/v1/system/info`, `GET /api/v1/system/health` (typed, sanitized), `GET /api/v1/localization` (F4), Swagger (Development). Request localization (`Accept-Language` → platform default, `Content-Language`), localized ProblemDetails, NFC input. Global FluentValidation action filter; CORS restricted to explicit origins (dev 15300, e2e 15400). See `docs/api/README.md`. |
| Business modules | **Not started.** Approved order (F4 done): S1 (SZ-01/02/06) → S2 (SZ-03/07/08) → L1 (LZ-01) → S4 (SZ-04) → S3 (SZ-05) → remaining L → P. See `docs/modules/module-roadmap.md`. |
| Tests | F4.5, 2026-11-04: backend `npm run test:backend` **84 passed** (37 unit + 47 integration, Testcontainers included). Frontend `npm run test:e2e` **120 passed, 3 skipped by design** (desktop, mobile, proxy) in each of 5 consecutive runs; `npm run test:e2e:api` **5 passed**. The formerly intermittent switcher test is fixed (root cause in `proxy.ts`, see "F4.5" below). |
| Source control | Branch `main`. Remote `origin` = `https://github.com/samiulnahid/Educational-Learning-Platform.git`. `origin/main` is at `c2fbb63` (Step 5). **Checkpoint 2026-11-04:** local `main` is **5 commits ahead**, all approved and committed, **not pushed** (push pending, not yet authorized): `16b5abf` S1-00 docs, `a72c130` F4.1 route moves, `7604ebe` F4.1–F4.4, `dd37f37` F4.5 (proxy fix + bilingual tests), `4803974` F4.6 (documentation). Working tree clean after `4803974`, apart from this checkpoint update of `PROJECT_STATUS.md` (uncommitted). |
| F2 (Frontend Foundation, "Step 3") | **Done and reviewed (2026-11-03).** Commit `aa188bd feat(frontend): implement F2 frontend foundation`, pushed. Details in "F2: Frontend Foundation" below. |
| Step 5 (Frontend ↔ backend integration) | **Implemented, verified and approved (2026-11-04).** Committed as `c2fbb63 feat(integration): connect Next.js frontend with ASP.NET Core API` and pushed. Details in "Step 5: Frontend and Backend Integration" below. |
| F3 (Local Infrastructure, "Step 4") | **Implemented, verified and reviewed (2026-11-03).** Committed (`813a068`) and pushed. Approved scope: Compose (PostgreSQL, Redis, optional pgAdmin), backend Redis support, Testcontainers tests, docs. Out of scope by decision: Dockerfiles, frontend standalone output, CI, Hangfire, migrations. Details in "F3: Local Infrastructure" below. |
| Project root | `D:\My Dream\Educational-Learning-Platform` (renamed 2026-11-03, see below) |
| Known issues | Panels are reachable without login until authentication exists. Localization limitations (draft Bangla texts pending native-speaker review, the 404/`/dev/health`/panel title gaps, e2e coverage gaps): `docs/architecture/localization.md` §9. Windows reserves TCP port blocks below 15000 on this machine, so all app ports are above 15000 (note #12); the Docker ports 5433/6379/5050 are below it and could be reserved after a reboot (override in `.env`). |
| Next step | **S1-00 readiness audit** (not yet performed; read-only), only after explicit approval; then S1 implementation after approval. Approved order: **F4 (done) → S1 → S2 → L1 → S4 → S3 → remaining Learning modules → Subscription modules.** Pushing the 5 local commits needs separate approval. |

### Folder rename (2026-11-03): completed

- The root folder was renamed outside VS Code from `D:\My Dream\Lreaning Platform` to `D:\My Dream\Educational-Learning-Platform`. (An earlier attempt from inside the session failed with "Access to the path is denied", because VS Code held files open.)
- **Verified after the rename:**
  - git: branch `main`, HEAD `cff27ca`, one commit, `git fsck --full` clean. The uncommitted `CLAUDE.md` and `PROJECT_STATUS.md` changes were preserved.
  - `dotnet restore`: succeeded. `dotnet build --no-incremental`: **0 warnings, 0 errors**; all outputs are under the new path in `bin/Debug/net10.0/`. No old-path references remain in `obj/`.
  - `dotnet test`: **21/21 unit + 7/7 integration passed**.
  - Folder-name references updated in `CLAUDE.md` §1, the structure tree and note #8. No other tracked file referenced the old name.
- **GitHub: done.** The tracked files were checked for secrets before the first push (none found; `.env.example` holds placeholders only). `origin` is `https://github.com/samiulnahid/Educational-Learning-Platform.git`, and `main` is pushed (`cff27ca`, then `30f27d1`).

### Completed / in progress / pending

| Completed | In progress | Pending |
|---|---|---|
| F0, F1, F1.1 (approved), Master Instruction, foundation audit and reconciliation (docs D1–D6, Decision I3, git init), folder rename, GitHub remote, F2 (reviewed), F3 (reviewed), Step 5, S1-00 (architecture), F4 (F4.1–F4.6) | – | Deferred from F3: Dockerfiles (API, Worker, frontend), CI, Hangfire. Modules: S1–S3, L1–L9, P1–P5; Zones 4–6 later; Zones 7–9 future only |

## Completed Steps

| Step | Description | Status | Date |
|---|---|---|---|
| F0 | Monorepo folder structure, root files, architecture and convention docs, module roadmap | Done | 2026-11-03 |
| F1 | ASP.NET Core solution with 8 projects, cross-cutting API setup, EF Core/PostgreSQL wiring, tests | Done | 2026-11-03 |
| Audit | Context recovery and foundation audit (new session); `CLAUDE.md` created | Done | 2026-11-03 |
| F1.1 | Migrate the backend from net8.0 to net10.0 (.NET 10 LTS) | **Done and approved** (final verification below) | 2026-11-03 |
| Doc | Original Master Instruction saved verbatim as `docs/MASTER_INSTRUCTION.md`; `CLAUDE.md` references it as the primary specification | Done (verified) | 2026-11-03 |
| Recon | Foundation audit and reconciliation: documentation fixes D1–D6, Decision I3 (persistence via module-specific interfaces), git initialized | Done | 2026-11-03 |
| F2 | Frontend foundation ("Step 3"): Next.js app, design system, 5 route areas, shared components, API client foundation, Playwright smoke tests | **Done, verified and reviewed** | 2026-11-03 |
| Step 5 | Frontend ↔ backend integration: API on 15080, CORS, validation filter, `/api/v1/system/health`, generated API types, `/dev/health`, root scripts, `.vscode/` | **Done, verified and approved** | 2026-11-04 |
| F3 | Local infrastructure ("Step 4"): Docker Compose (PostgreSQL 18, Redis 8, optional pgAdmin), Redis connection + readiness check, Testcontainers integration tests | **Done, verified and reviewed** | 2026-11-03 |
| S1-00 | Security Zone and localization architecture (docs only) | **Approved** | 2026-11-04 |
| F4.1–F4.3 | Localization PoC, backend localization (first migration), frontend i18n infrastructure | **Approved** | 2026-11-04 |
| F4.4 | All interface text in Bangla and English, lint rule, content tests | **Completed and approved** | 2026-11-04 |
| F4.5 | Full tests in both languages; proxy fix for the language-cookie race | **Completed and approved** (committed `dd37f37`) | 2026-11-04 |
| F4.6 | Documentation and status for F4 | **Completed and approved** (committed `4803974`) | 2026-11-04 |

### F4: Localization Foundation (completed 2026-11-04)

| Phase | Scope | Status |
|---|---|---|
| F4.1 | Proof of concept: `[locale]` root layout, static rendering under Cache Components, locale-level loading boundary (so the 404 HTML has the correct `lang` and `noindex`) | Approved |
| F4.2 | Backend: `platform.languages`/`platform.settings`, first migration, request localization, localized ProblemDetails, NFC input, `GET /api/v1/localization` | Approved |
| F4.3 | Frontend infrastructure: `next-intl`, `proxy.ts` language routing, `lp_locale` cookie, switcher, SEO alternates, Bengali font, Western-digit formats, `i18n:check` | Approved |
| F4.4 | Interface text in both languages (below) | **Completed and approved** |
| F4.5 | Full tests in both languages, plus the approved `proxy.ts` cookie-race fix (below) | **Completed and approved** |
| F4.6 | Documentation and status (below) | **Completed and approved** |

#### F4.4: interface text (completed and approved 2026-11-04, after a correction pass)

- **Messages:** 6 namespaces (`common` 34, `navigation` 22, `public` 43, `auth` 37, `panels` 9, `dev` 26 = **171 keys**), identical in `bn` and `en`. There is no `validation` namespace (decision D3: deferred to S1). **All Bangla texts are drafts pending native-speaker review** (`frontend/messages/README.md`, with a glossary).
- **Coverage:** every page, layout, error/loading/empty state, the 404 page text, metadata (titles, description, `og:description`; for the 404 title see the known issues below), accessibility labels (skip link, navigation, breadcrumb, drawer close buttons), the mobile navigation and `/dev/health` (technical names unchanged, decision D5). Class labels: `5ম শ্রেণি` … `12শ শ্রেণি` (decision D2). `global-error.tsx` imports both catalogs and shows both languages. `siteConfig.description` was removed (it is now `common.site.description`).
- **UI primitives (decision D4):** `Dialog`/`Sheet` require `closeLabel` when they show a close button. `Breadcrumb` requires `aria-label`, and `BreadcrumbEllipsis` requires `label`. They are not coupled to next-intl.
- **Enforcement (decision D6):**
  - ESLint `react/jsx-no-literals` is enabled for `src/app` and `src/components`, excluding `src/components/ui`, exactly the approved scope. The rule ships with `eslint-config-next`, so there is no new dependency. `src/features` is not covered. The allow-list contains punctuation and `404` only.
  - New `tests/e2e/i18n-content.spec.ts` runs on every public, auth, panel, dev and 404 page **in both languages**. It checks that no text of the other language is left (no English on Bangla pages, no Bangla on English pages). The check covers visible and screen-reader text, `aria-label`/`title`/`alt`/`placeholder`, the document title, the meta description, `og:description`, and open mobile drawers.
  - The same spec checks the localized title, description and `og:description` of every page in both languages, Bangla and English class labels, and 390px layouts.
  - Allowed Latin text on Bangla pages: the brand names on every page; `MCQ` on `/bn` only; `API`, `CORS`, `UTC`, `Next.js` and `ms` on `/dev/health` only.
- **Inventory (reconciled 2026-11-04):** the planning inventory listed **36 files** (not 37), all changed in F4.4:
  - **Home:** `(public)/page.tsx`.
  - **Public layout:** `public-header`, `public-mobile-nav`, `public-footer`, `config/navigation.ts`, `config/site.ts`, `skip-link`.
  - **Auth:** the four auth pages, `(auth)/layout.tsx`, `auth-unavailable-notice`.
  - **Panels:** `page`/`layout`/`error` of `student`/`admin`/`marketing` (9 files), plus `panel-topbar`, `panel-nav`, `panel-breadcrumbs`.
  - **Shared states and UI:** `loading-state`, `loading-skeleton`, `error-state`, `ui/dialog`, `ui/sheet`, `ui/breadcrumb`.
  - **Dev:** `dev/health/page.tsx`, `dev/layout.tsx`, `api-check-result`, `browser-api-check`.
  - **Global error:** `global-error.tsx`.

  **Additional F4.4 files:**
  - Code: `panel-shell.tsx`, the root `[locale]/layout.tsx` (metadata), `i18n/request.ts`, `eslint.config.mjs`.
  - The four `loading.tsx` files (`[locale]`, `student`, `admin`, `marketing`).
  - The message catalogs, `messages/README.md` and `tests/e2e/i18n-content.spec.ts`.
  - Test updates: `smoke.spec.ts`, `i18n.spec.ts`, `integration/api-connection.spec.ts`.

  **Changed in F4.3, not in F4.4:** `site-logo.tsx`, `route-error.tsx`, `not-found.tsx`, `(public)/layout.tsx`. **Deleted in F4.1:** `src/app/loading.tsx`. F4.4 deleted no files.
- **Build fix found during verification:** translated labels in `loading.tsx` made every page fail static prerendering, because `loading.tsx` has no `params` and next-intl then read the request. The four `loading.tsx` files are now Client Components. `i18n/request.ts` also prefers an explicit `getTranslations({ locale })` locale. The static rendering profile is unchanged.
- **Final verification (after the correction pass):**
  - **Static checks:** `format:check`, `lint`, `typecheck` and `i18n:check` (171 keys) passed.
  - **Build:** the production build (`next build`) passed. Public, auth and panel pages are ○ static; `/dev/health` and the catch-all 404 are ◐ partial, as before.
  - **Full E2E:** `test:e2e` 85 passed, 1 skipped (by design).
  - **API integration:** `test:e2e:api` was last verified with 3 passed, with the API and Docker PostgreSQL/Redis running. It was **not re-run during the correction pass**, which did not change it.
  - **Dev mode** (bn/en, 1280px and 390px, 72 page loads): no console or hydration errors, correct `lang`, no Bengali digits, no horizontal overflow.
- **Intermittent F4.3 language-switcher test** (record as of F4.4; **root cause found and fixed in F4.5**, see "F4.5" below):
  - Test: `i18n.spec.ts` "panel: switches language but keeps the unprefixed URL". In 2 of 6 full runs, `/admin` still rendered in Bangla after switching to English.
  - Run history: **4 passes out of 6 full runs** (1 run before the two failures, 3 after them), plus 10/10 in isolation. The full run after the correction pass also passed.
  - **Cause unknown. F4.4 has not been ruled out as a contributing factor**: it changed the panel pages and made `loading.tsx` a Client Component. A `net::ERR_NETWORK_CHANGED` event happened on this machine during the same session, but it is not linked to the failures.
  - At the end of F4.4: not fixed; to be investigated.
- **Known, pre-existing (not changed by F4.4):**
  - The 404 page's document title is the site name in both languages. `not-found.tsx` exports `generateMetadata` (`common.notFound.metaTitle`), but it is not applied to the 404 rendered by the catch-all route. The page text is translated. This is an F4.3 gap; a fix needs approval.
  - `/dev/health` titles have no `| Educational Learning Platform` suffix, because the dev layout's plain-string title replaces the root title template.
  - Panel dashboard titles are `Dashboard | Educational Learning Platform`, without the panel name: by Next.js rules, a layout's `title.template` does not apply to the `page.tsx` in its own segment. This was the same before F4.4.
  - In dev mode, the catch-all 404 route logs a Next.js "Could not validate `instant`" diagnostic (approved F4.1 design, dev only).
- **Not changed in F4.4:** F4.4 introduced **no backend, database, migration, Docker, authentication or API-contract changes**, and no routing, proxy or cookie-configuration changes. The staged F4.1 renames and all other existing changes are preserved. Nothing committed or pushed. (Later committed locally as approved: see the Source control row.)

#### F4.5: full tests in both languages (completed and approved 2026-11-04)

- **Baseline (before any change):** `npm run check`, `npm run test:backend` (84 passed), `test:e2e` (85 passed, 1 skipped) and `test:e2e:api` (3 passed) all passed.
- **Language-cookie race, fixed (approved change in `frontend/src/proxy.ts`):**
  - **Root cause.** The proxy set `lp_locale` on every request to a prefixed path, background router prefetches included. A prefetch of `/bn` started before a switch to English finished after it and set the cookie back to `bn`; the next panel then rendered in Bangla, and the router re-requested it about 50 times.
  - **Evidence.** The switcher test failed 4 of 40 times when repeated 20× per project under load. All 4 traces show the same sequence.
  - **Fix.** The cookie is written only for page loads. Next.js strips its router headers (`rsc`, `next-router-prefetch`) before the proxy runs, so the proxy uses standard browser signals: `Sec-Fetch-Mode` (`navigate` = page load), and without it the `Accept` header (`text/html` with q > 0 = page load; router fetches send `*/*`). Redirects, rewrites, cookie attributes and language priority are unchanged.
  - **Regression tests** in `proxy.spec.ts`: page loads with and without Fetch Metadata still set the cookie; router fetches (`next-router-prefetch`, `rsc`, and older-browser `Accept: */*`) never set or overwrite it.
  - **After the fix:** the same repeated switcher test passed 40/40 three times, and every full E2E run passed.
- **New coverage:**
  - **Smoke tests in both languages** (`smoke.spec.ts`), with expected texts from the catalogs:
    - home sections; header navigation, and on mobile the drawer navigation and its close button;
    - disabled auth forms (submit buttons inside their labelled forms);
    - panel navigation `aria-current`, breadcrumbs (panel link and current page) and the panel drawer;
    - the 404 page and its home link.
  - **English anchors:** a small set of literal English assertions guards the catalogs against accidental changes.
  - **`/dev/health` error states in both languages** (`i18n-content.spec.ts`): the real `ErrorState` reached through real network failures, without the API. Checked: the server and browser error titles, the translated message, the error code and support reference marked `translate="no"`, retry, and no text of the other language. These tests skip themselves when the API is reachable.
  - **API integration in both languages** (`integration/api-connection.spec.ts`): the success state in Bangla and English (labels, `সচল`/Healthy badges, dependency list, CORS, no text of the other language), and the proxy's platform default matching `GET /api/v1/localization` (read-only).
  - **Bengali font** (`i18n.spec.ts`): Bangla headings use `Noto Sans Bengali`, and the font face is actually loaded.
  - **Drawer interactions** run with browser-error and hydration tracking in both languages.
- **Shared helpers:** `tests/e2e/support/i18n.ts` (catalogs, locale cookie, error tracking) and `tests/e2e/support/page-texts.ts` (page-text collection and the per-page allow-list), used by the content, smoke, i18n and integration specs.
- **Final verification:**
  - **Static checks:** `npm run check` passed (backend build with 0 warnings, then format, i18n, lint, typecheck).
  - **Backend:** `npm run test:backend` 84 passed.
  - **Switcher test:** 40/40 passed (20× per project under load).
  - **Full E2E:** `test:e2e` 120 passed, 3 skipped (by design) in each of 5 consecutive runs. The 3 skips: the desktop-only link crawl on mobile, and the mobile-only drawer-close test on desktop (bn, en).
  - **API integration:** `test:e2e:api` 5 passed.
  - **Build:** the production build passed with the same static profile.
- **Remaining limitations:**
  - **Older browsers** (no Fetch Metadata) are covered only by simulated proxy requests; Playwright's browsers all send Fetch Metadata.
  - **Non-browser clients** without `text/html` no longer receive the language cookie (deliberate).
  - **Not covered by e2e:** route-level `error.tsx` boundaries and `global-error.tsx` (no fault-injection page, decision D3); `loading.tsx` labels (too short-lived to assert).
  - **Unchanged known issues:** the 404 title, the `/dev/health` title and the panel titles (see F4.4); the Bangla texts still need native-speaker review.
- **Not changed in F4.5:** backend, database, migrations, Docker, authentication, API contracts and all other application code; the only application change is the approved `proxy.ts` fix. Nothing committed or pushed.

#### F4.6: documentation and status (completed and approved 2026-11-04)

- **Approach (decisions D1–D5):**
  - `docs/architecture/localization.md` is the single detailed reference, describing the implementation as built: routing and cookie (§3.1), the cookie-race fix and browser compatibility (§3.2), testing (§8) and known limitations (§9). Other documents summarize and link.
  - **Resources (D2):** the shared `ErrorMessages` resource is documented as built; module resources follow from S1.
  - No separate F4 module document (D3).
- **Updated:**
  - **Reference and READMEs:** `localization.md`, `frontend/README.md`, `backend/README.md`, root `README.md`, `docs/api/README.md` (`GET /api/v1/localization`, language conventions), `infrastructure/README.md` (`npm run db:migrate` after a reset).
  - **Other docs:** `frontend-architecture.md`, `backend-architecture.md` §7.9, `system-overview.md`, `database-design-principles.md`, `module-roadmap.md` (Phase 0 and F4 marked as done), `frontend/messages/README.md` (adding texts; corrected allow-list location).
  - **`CLAUDE.md`:** the stack row says "implemented in F4" (D4).
  - **This file:** the F4 status, plus corrected F3/Step 5 push status (both commits are on `origin/main`).
- **Corrected contradictions:**
  - "No migrations exist yet" (`backend/README.md`);
  - per-module `.en.resx` resources and per-locale fonts (the plan, not the build);
  - the pre-`[locale]` folder trees;
  - `proxy.ts` "(later, S1)";
  - the allow-list location in `messages/README.md`.
- **Verification:**
  - `npm run check` passed (backend build with 0 warnings, then format, i18n, lint, typecheck).
  - The relative-link and anchor check of all 17 Markdown files passed (74 links, none broken; the checker was confirmed to detect a broken anchor).
  - The final scan for "from F4", "added in F4", "no migrations", plan-era font and folder statements found nothing outside dated history entries of this file.
- **Not changed:** application code, tests, configuration, database, migrations, infrastructure and `MASTER_INSTRUCTION.md`. Known issues are carried over unchanged (`localization.md` §9). Nothing committed or pushed.

### S1-00: Security Zone and localization architecture (approved 2026-11-04)

Assessment and planning only. No code, configuration, schema or package changes.

**Sources:**
- Master Instruction Zone 2, Parts 8 and 15, and the **new Part 21 (Bangla and English)**, added on the project owner's instruction.
- The architecture docs.
- The owner's decisions of 2026-11-04.

The SZ-/LZ- codes, the four account statuses, SuperAdmin 2FA and bilingual support were not in the repository before. They are now documented as approved requirements.

**Decisions (full table and rules: `docs/modules/security-zone.md` §2):**

| # | Decision | Final |
|---|---|---|
| D1 | SZ-01 + SZ-02 | One milestone S1, separate code boundaries |
| D2 | Identity | ASP.NET Core Identity isolated in Infrastructure (`IdentityUserContext`, no Identity role tables) |
| D3 | Roles | One primary role per user: `users.role_id`; User, Role, Permission and RolePermission are separate; four fixed roles |
| D4 | Class | No Class entity in Security; assignments reference `academic.classes` after L1 |
| D5 | Login | Email; phone/SMS out of scope |
| D6 | Email | `IEmailSender`; Development logs links server-side only; no production provider yet |
| D7 | Data Protection | Keys in PostgreSQL, **encrypted at rest with an X.509 certificate** (approved 2026-11-04). Production/Staging: certificate from the hosting environment, and the API refuses to start outside Development if it is missing or invalid. Development: local development certificate (option b). References and passwords only in User Secrets or environment configuration; nothing committed; one fixed application name for API and Worker; no extra package. See `security-zone.md` §5.6 |
| D8 | SuperAdmin 2FA | Mandatory TOTP + recovery codes (SZ-08) |
| D9 | Bootstrap | One-time command, env/user-secrets, refuses if a SuperAdmin exists, no credential logging |
| D10 | Test cleanup | Respawn (tests only) |
| D11 | Account creation (corrected 2026-11-04) | Email invitations only. SuperAdmin → AcademicAdmin, Marketing L1; L1 → L2, Student; L2 → Student; L2 invites no Marketing accounts. **No Student self-registration**; SuperAdmin and AcademicAdmin do not invite Students at this stage |
| D12 | Roles | No custom roles |
| D13 | Class access | Explicit assignments for AcademicAdmin/Marketing; SuperAdmin all; after L1 |
| D14 | Rate limiting | Per instance + database lockout (limitation documented) |
| D15 | Defaults | Password ≥ 10, no composition rules; 5 failures → 15 min; access 15 min; refresh 14 days; audit retention pending |
| D16 | Packages | Only per phase (security-zone.md §11) |
| D17 | `IAppDbContext` | Keep the name; fix its comment; transaction abstraction for atomic multi-writes |
| D18 | Phone/SMS | Out of scope |

**Other approved answers:**
- Reset, verification and invitation tokens are stored hashed, expire, are single-use and are consumed atomically.
- Account statuses: Active, Suspended, Blocked, Disabled (lockout is separate).
- F4 comes before S1.
- `next-intl`, with `/bn` and `/en` public URLs; panels use the user's preference.
- The audit write path is built in S1; SZ-07 adds the viewer.
- Western digits initially.
- Roadmap codes are kept, with SZ/LZ mapped onto them. **New S4 = SZ-04** (approved as a separate milestone), because class scope needs the canonical Class entity from L1.
- **Approved sequence:** F4 → S1 → S2 → L1 → S4 → S3 → remaining Learning modules → Subscription modules.
- Content is publishable once the platform-default language exists.
- Invitations, never temporary passwords.
- AcademicAdmin does not manage Students initially.
- Master Instruction Part 21 added.

**Documentation updated:**
- `docs/MASTER_INSTRUCTION.md` (Part 21 appended)
- `CLAUDE.md` (§3 stack rows, §4a security rules, §4b localization rules, §7 order)
- `docs/modules/module-roadmap.md`
- **new** `docs/modules/security-zone.md`
- **new** `docs/architecture/localization.md`
- `docs/architecture/system-overview.md`, `backend-architecture.md`, `frontend-architecture.md`, `database-design-principles.md`
- this file.

### Step 5: Frontend and Backend Integration (2026-11-03)

**Approved decisions:**
- API on `http://localhost:15080`; the HTTPS profile on 15443 is kept.
- New `GET /api/v1/system/health` with a shared `HealthReportResponse`; `/health/live` and `/health/ready` stay as they are.
- `openapi-typescript` is a dev dependency; `schema.ts` is generated and committed.
- Root `.vscode/` replaces `LearningPlatform.code-workspace` (deleted after migration).
- Root `package.json` with no dependencies.
- API user-secrets were set from the local `.env`.

**Backend**
- `launchSettings.json`: http 15080, https 15443/15080.
- `appsettings.Development.json`: `Cors:AllowedOrigins` = 15300 + 15400.
- `CorsExtensions`: validates origins at startup (no `*`, no wildcards, no paths, http(s) only) and ignores empty entries.
- `FluentValidationActionFilter` (new, global): validates arguments that have a registered `IValidator<T>` and reuses the existing `ValidationException` → 400 `validation.failed` format.
- Contracts: `HealthReportResponse`, `HealthCheckResponse`, `HealthState`.
- `HealthEndpoints.ToResponse`: one sanitizing mapper, shared by `/health/*` and the new `SystemController.GetHealth`.
- `ConfigureSwaggerOptions`: nullability-aware schemas (`SupportNonNullableReferenceTypes`, `NonNullableReferenceTypesAsRequired`).
- No migrations, no business modules, no authentication.

**Frontend**
- `env.server.ts`: `API_INTERNAL_URL` optional, falls back to `NEXT_PUBLIC_API_BASE_URL`; adds `areDevPagesEnabled()`.
- `server.ts` uses the resolved URL.
- `scripts/api-types.mjs` + `npm run api:types`: generates `src/lib/api/schema.ts`. Reproducible: two consecutive generations are byte-identical.
- `services/system.ts`: types derived from the schema.
- `app/dev/layout.tsx` + `app/dev/health/page.tsx`: server check through `connection()` + `Suspense`.
- `features/diagnostics/components/` (`ApiCheckResult`, `BrowserApiCheck`).
- Playwright projects `desktop`/`mobile` (smoke) and `integration` (`tests/e2e/integration/api-connection.spec.ts`); the e2e build sets `ENABLE_DEV_PAGES=true`.
- `openapi-typescript` 7.13 declares a `typescript ^5` peer dependency. A targeted `overrides` entry points it at TypeScript 6.0.3: no `--force`/`--legacy-peer-deps`, output verified. It brings 2 more moderate dev-only `minimatch` audit findings (via `@redocly/openapi-core`); `npm audit --omit=dev`: 0.

**Developer experience**
- Root `package.json`: `infra:*`, `api`, `worker`, `web`, `api:types`, `build`, `check`, `test*`.
- `.vscode/`: settings (migrated), extensions (migrated), tasks (calling the root scripts; "Dev: full stack"), launch (API, Worker, Next.js server, Chrome, compound "Full stack").
- `LearningPlatform.code-workspace` deleted after checking that every setting and recommendation was migrated.

**Local machine setup (not in git):**
- API user-secrets `ConnectionStrings:Postgres`/`:Redis`, set from the root `.env` without printing values (stored in `%APPDATA%\Microsoft\UserSecrets`).
- `frontend/.env.local` with `NEXT_PUBLIC_API_BASE_URL=http://localhost:15080`.
- The Worker has no user-secrets yet (approval covered the API only).
- The local root `.env` still contains the old frontend/CORS/`ASPNETCORE_URLS` values from the earlier template. Nothing reads them (Compose uses only the Docker variables), but it no longer matches `.env.example`.

**Verification** (2026-11-03)

| Check | Result |
|---|---|
| `dotnet build` | 0 warnings, 0 errors |
| `dotnet test` | **21/21 unit + 29/29 integration** (new: CORS 11, validation 4, system health 5) |
| API on 15080 against Docker | Swagger UI 200; `/swagger/v1/swagger.json` lists `/api/v1/system/info` and `/api/v1/system/health`; `/health/live`, `/health/ready`, `/api/v1/system/health` all Healthy; responses contain only `status`, `totalDurationMs`, `checks[name,status,durationMs]` |
| CORS (curl preflight) | `localhost:15300` and `localhost:15400`: `Access-Control-Allow-Origin` + `Allow-Credentials: true`; `localhost:3000`, `127.0.0.1:15300`, `https://evil.example`: no CORS headers. `X-Correlation-Id` exposed. |
| Unhealthy and sanitized responses | Integration tests: unreachable dependencies give `/api/v1/system/health` 200 + `Unhealthy`, `/health/ready` 503; no host, password or exception text in the body |
| Generated types | `npm run api:types` from bash and PowerShell; every property required and non-null as in C#; consecutive generations identical |
| Frontend checks | `format:check`, `lint`, `typecheck`: pass |
| E2E | Smoke **21 passed, 1 skipped**; integration (server → API and browser → API through CORS on 15400) **1 passed** |
| Dev server (root `npm run web`) | `/dev/health` on 15300 at 1440 px and 390 px: both server and browser checks Healthy, browser response `ACAO=http://localhost:15300`, 0 console errors |
| Normal production build | `/` 200, `/dev/health` **404** |
| Root scripts | `infra:ps` (PowerShell and bash), `api:types` (PowerShell), `check` (PowerShell, exit 0), `test:backend` (bash, 50 passed), `web`, `api` |
| VS Code | Both `.vscode` files parse; every task, `preLaunchTask` and compound reference resolves, as does every `npm run` script used by the tasks. Launch `program` DLLs exist after build, and the `http` profile resolves to 15080. Background-task patterns match the real output (`Now listening on`, `Ready in`). Not run inside VS Code itself (F5 can't be pressed from this session). |

**Final review (2026-11-03)**
- **Fixed:** `/dev/health` read `process.env.NEXT_PUBLIC_API_BASE_URL` directly. It now uses the new non-throwing `getConfiguredApiBaseUrl()` in `config/env.ts`; no `process.env` reads remain outside `src/config/`.
- **Security:**
  - CORS is limited to explicit origins.
  - The validation filter reuses the standard 400 format.
  - Errors are ProblemDetails (404/405/500 checked) with no internal details.
  - Health responses are sanitized.
  - Anonymous endpoints are unchanged except the new `GET /api/v1/system/health`, which is anonymous like `/health/*`.
  - Production mode (checked on a scratch port): Swagger 404, no CORS origins, health still public and sanitized.
- **`minimatch` audit:** GHSA-g3hv-75wg-m249 (moderate ReDoS via glob patterns) affects every `minimatch` < 11.0.1.
  - Chain: `openapi-typescript@7.13.0` → `@redocly/openapi-core@1.34.23` → `minimatch@5.1.9` (exact pin). The same advisory already covered ESLint's `minimatch` 3.1.5/10.2.6.
  - No compatible fix exists: 5.x ends at 5.1.9, and Redocly calls `require("minimatch")(…)`, which 11.x no longer supports. npm's suggested fix is a major ESLint downgrade.
  - Not applied. Dev/build tooling only, fed our own OpenAPI document and config. `npm audit --omit=dev`: 0.
- **Local `.env`** (git-ignored) still had the old values: `ASPNETCORE_URLS`, `Cors__AllowedOrigins__0`, `Jwt__Issuer`, `NEXT_PUBLIC_API_BASE_URL`, `NEXT_PUBLIC_SITE_URL`, plus an obsolete `API_INTERNAL_URL`, and no `Cors__AllowedOrigins__1`. None of these values are read by anything (Compose uses only the Docker variables). Update instructions were given to the user; credentials untouched.
- **User-secrets:** the API has `ConnectionStrings:Postgres` and `:Redis`; the Worker has none yet.
- **VS Code:** configuration statically verified; the user manually verified the "Dev: full stack" task and the "Full stack (API + frontend)" debug configuration (2026-11-04).

### Development ports (2026-11-03, approved; between F3 and Step 5)

| Purpose | Default | Override | Defined in |
|---|---|---|---|
| Frontend dev server (`npm run dev`) | **15300** | `PORT` (shell env) or `npm run dev -- --port <n>` | `frontend/scripts/ports.mjs` (launcher `scripts/dev.mjs`) |
| Frontend e2e server (`npm run test:e2e`) | **15400** | `E2E_PORT` (shell env) | `frontend/scripts/ports.mjs` (read by `playwright.config.ts`) |
| API | 5080 → **15080** in Step 5 (HTTPS profile 15443) | `launchSettings.json` / `ASPNETCORE_URLS` | see Step 5 |

- **Why:** see note #12. Windows networking was deliberately left unchanged.
- **Changed files:**
  - Code and config: `frontend/scripts/ports.mjs` (new), `frontend/scripts/dev.mjs` (new), `frontend/package.json` (`dev` script), `frontend/playwright.config.ts`.
  - `.env.example`: `NEXT_PUBLIC_SITE_URL=http://localhost:15300`.
  - Docs: `frontend/README.md` ("Ports"), `docs/architecture/system-overview.md` §7.1, `infrastructure/README.md` troubleshooting.
- **Verified:**
  - `npm run dev`: listens on 15300, HTTP 200. `PORT=15350 npm run dev`: listens on 15350, HTTP 200. Next 16 allows only one `next dev` per project folder.
  - `npm run test:e2e`: 21 passed, 1 skipped, on 15400 with no wrapper. `E2E_PORT=15450` desktop run: 11 passed. An invalid `E2E_PORT` fails with a clear message.
  - `format:check`, `lint`, `typecheck`: pass.
- **Backend CORS changes for Step 5: done in Step 5** (see below). Original plan:
  1. `backend/src/LearningPlatform.API/appsettings.Development.json`: change `Cors:AllowedOrigins` from `["http://localhost:3000"]` to `["http://localhost:15300", "http://localhost:15400"]`.
  2. `.env.example`: change `Cors__AllowedOrigins__0=http://localhost:3000` to `http://localhost:15300` and add `Cors__AllowedOrigins__1=http://localhost:15400`. Developers on other ports override these indexed variables.
  3. Keep an explicit origin list with credentials: no `*`, no `SetIsOriginAllowed(_ => true)`. Check that `CorsExtensions` ignores empty entries and rejects `*`.
  4. Add an integration test: a preflight from an allowed origin gets `Access-Control-Allow-Origin` + `Allow-Credentials`; one from another origin gets none.
  5. Always use `localhost`, never `127.0.0.1`, for both the frontend and the API: CORS compares exact origins.

### F3: Local Infrastructure ("Step 4", 2026-11-03)

**Approved decisions:**
- Docker PostgreSQL uses host port **5433**. The existing Windows service `postgresql-x64-18` on 5432 was left untouched.
- Hangfire is **not** part of F3: no packages, configuration, tables or schema.
- No empty initial migration. The first migration comes with S1.
- Out of scope: Dockerfiles, frontend `output: "standalone"`, GitHub Actions, business tables, auth and frontend/backend integration.

**Built**

- **`infrastructure/docker/compose.yaml`** (project `learning-platform`):
  - `postgres:18.6-alpine`: `pg_isready` health check; volume mounted at `/var/lib/postgresql`, because PostgreSQL 18 images keep data in `/var/lib/postgresql/18/docker`.
  - `redis:8.10.3-alpine`: `--appendonly yes --requirepass`; authenticated `redis-cli ping` health check, with the password passed through `REDISCLI_AUTH`.
  - `dpage/pgadmin4:9.19`: profile `tools`, so it is off by default; desktop mode; server pre-registered by `infrastructure/docker/pgadmin/servers.json`.
  - All ports are bound to `127.0.0.1`. Named volumes `postgres-data`, `redis-data` and `pgadmin-data`. Required variables fail fast (`${VAR:?}`).
- **Backend:**
  - `AddInfrastructure()` now also requires `ConnectionStrings:Redis` (fail fast) and registers one shared `IConnectionMultiplexer` (singleton, `AbortOnConnectFail = false`).
  - New `Infrastructure/Caching/RedisHealthCheck.cs` (`PING`), registered as `redis` with the `ready` tag next to `postgres`.
  - `appsettings.json` of the API and the Worker gained an empty `ConnectionStrings:Redis` placeholder.
  - No cache abstraction, no Application changes, no new projects.
- **Tests:**
  - `ApiFactory` gained an unreachable Redis.
  - The readiness test now expects `postgres` and `redis`, both Unhealthy.
  - New `ContainersApiFactory` (Testcontainers PostgreSQL + Redis, same images as Compose) and `RedisUnavailableApiFactory` (PostgreSQL only).
  - New tests: `Ready_WhenPostgresAndRedisAvailable_ReturnsOk` and `Ready_WhenRedisUnavailable_ReturnsServiceUnavailableAndReportsRedis`.
- **`.env.example`:** `POSTGRES_PORT=5433`; the connection string uses port 5433; `REDIS_PASSWORD` placeholder; Redis connection string with password; pgAdmin variables. Placeholders only.
- **Packages** (central management): `StackExchange.Redis` 3.4.31 (Infrastructure); `Testcontainers.PostgreSql` and `Testcontainers.Redis` 4.16.0 (IntegrationTests). `dotnet list package --vulnerable --include-transitive`: no vulnerable packages.

**Verification** (2026-11-03)

| # | Check | Result |
|---|---|---|
| 1 | `docker compose ... up -d --wait` | `postgres` **healthy** (PostgreSQL 18.6; `lp_app`/`learning_platform`; 0 user tables) |
| 2 | Redis | **healthy**; unauthenticated `PING` → `NOAUTH`/`WRONGPASS`; authenticated → `PONG` |
| 3 | pgAdmin | Not started by a plain `up`. `--profile tools up -d --wait pgadmin` started it; `/misc/ping` 200; server "LearningPlatform (Docker)" imported; `psql` from the pgAdmin container to `postgres:5432` succeeded. Stopped afterwards. |
| 4–6 | API (`dotnet run`, connection strings as env vars) against Docker | `/health/live` 200; `/health/ready` **200**, `postgres` + `redis` Healthy; `/api/v1/system/info` 200 |
| 7 | Readiness with a dependency down | Redis stopped → 503 (`redis` Unhealthy, `postgres` Healthy). Redis restarted → 200 (automatic reconnect). PostgreSQL stopped → 503 (`postgres` Unhealthy). PostgreSQL restarted → 200. Both down: covered by the `ApiFactory` test (503). |
| – | Worker | Starts with both connection strings; exits with "Connection string 'Redis' is not configured" without the Redis one |
| – | EF Core tooling against Docker (no migration generated) | `dotnet ef dbcontext info` → Npgsql, `tcp://localhost:5433`, `learning_platform`; `dotnet ef migrations list` → "No migrations were found"; database still has 0 user tables |
| 8–9 | `dotnet build` / `dotnet test` | **0 warnings, 0 errors**; **21/21 unit + 9/9 integration passed** (Testcontainers tests included) |
| 10 | Frontend (unchanged) | `format:check`, `lint`, `typecheck` pass. `test:e2e` could not start its server on port 3100 (Windows-reserved, note #12). The same suite, run through a temporary scratchpad config that only changed the port to 3400: **21 passed, 1 skipped**. |

**Not done (by decision):** Dockerfiles, CI, Hangfire, migrations, a cache abstraction. Test data reset (Respawn or transactions) comes with the first tables (S1).

### F2: Frontend Foundation ("Step 3", 2026-11-03)

**Step numbering.** The user's task numbering maps onto the roadmap as follows: Step 3 = **F2**; Step 4 (PostgreSQL, Redis, Docker) = **F3**; Step 5 (frontend–backend integration: real auth, sessions, API-driven screens) starts with **S1**; Step 7 (zone-wise modules) = the S/L/P modules.

**Built**

- Scaffolded with `create-next-app@16.4.4` in `frontend/` (npm, `src/`, App Router, Tailwind, ESLint). The `frontend/.gitkeep` placeholder was removed so the scaffold could run.
- **Routes:** `/` (public home: hero, introduction, benefits, features, call to action; static copy, no statistics), `/login`, `/register`, `/forgot-password`, `/reset-password` (UI only; forms rendered disabled with an "Accounts are not available yet" notice), `/student`, `/admin`, `/marketing` (panel shell + dashboard empty state, `noindex`), custom 404, root `loading`/`error`/`global-error`, per-panel `loading`/`error`.
- **Layouts:** public header with desktop nav and mobile drawer, footer; `PanelShell` with a sidebar (from `lg`), a mobile drawer, a top bar, active-link state (`aria-current`) and breadcrumbs. Navigation is configured per area in `src/config/navigation.ts`, and only existing pages are linked.
- **Design system** (`src/styles/globals.css`, Tailwind v4 `@theme`): primary, secondary, accent, neutral, border/input/ring, and destructive/success/warning/info tokens for light and dark (`.dark`); Inter + Plus Jakarta Sans; radius scale; `shadow-card`/`shadow-raised`; `page-container`; focus styles; reduced-motion support. All checked text/background pairs meet WCAG AA in both themes (computed).
- **Components:** 17 shadcn/ui primitives (the 15 requested + alert + breadcrumb); shared `PageHeader`, `EmptyState`, `LoadingState`, `LoadingSkeleton`, `ErrorState`, `RouteError`, `FormField`.
- **API foundation:** `lib/api/client.ts` (fetch core + browser client, JSON, query, headers, `AbortSignal`, `X-Correlation-Id`, `credentials: "include"`), `lib/api/server.ts` (`server-only`, `API_INTERNAL_URL`), `lib/api/errors.ts` (`ApiError` preserving `code`, `traceId`, `correlationId`, field errors). Zod-validated env in `config/env.ts` / `config/env.server.ts`. No endpoint is called.
- **Auth integration points:** `lib/auth/roles.ts` (the 4 roles and panel-access mapping). Not enforced yet.
- **No backend changes.** The root `.env.example` gained one comment (copy the frontend section to `frontend/.env.local`).

**Packages** (exact versions in `frontend/package-lock.json`): runtime `next` 16.4.4, `react`/`react-dom` 19.3.0, `radix-ui` 1.8.1, `lucide-react` 1.67, `class-variance-authority` 0.7.1, `cn` 0.5.2, `tw-animate-css` 1.4.0, `zod` 4.6.7, `server-only` 0.0.1; dev `typescript` 6.0.3, `tailwindcss` + `@tailwindcss/turbopack` 4.3.4, `eslint` 9.39.5 + `eslint-config-next` 16.4.4, `prettier` 3.9.10 + `prettier-plugin-tailwindcss` 0.8.1, `shadcn` 4.23.0 (CLI + its Tailwind CSS import), `@playwright/test` 1.64.1, `@types/*`.

**Verification** (from `frontend/`, 2026-11-03)

| Check | Result |
|---|---|
| `npm run format:check` | All files use Prettier code style |
| `npm run lint` | 0 problems |
| `npm run typecheck` (`next typegen && tsc --noEmit`, strict + `noUncheckedIndexedAccess`) | 0 errors |
| `npm run build` | Succeeded; all 10 routes prerendered as static |
| `npm run test:e2e` (production build; desktop Chrome + Pixel 7) | **21 passed, 1 skipped by design** (the link crawl runs on desktop only). Covers: home page, header nav and mobile drawer, 4 auth pages, 3 panel layouts with active nav and breadcrumbs (including the mobile drawer), custom 404 (HTTP 404), every internal link resolves, no browser console errors. |
| Dev server console check (all pages, 1440px and 390px) | No console errors or warnings |
| Visual check (screenshots, desktop and mobile) | Two issues fixed: panel name truncated in the sidebar logo; over-tight word spacing in small headings |
| `npm audit --omit=dev` | 0 vulnerabilities in runtime dependencies |

**Known limitations**

- Panels are open to anyone until authentication exists (no guard, `noindex` only).
- Auth pages are non-functional by design.
- The API client has not been exercised against the running API (no endpoint is called in this step).
- ESLint stays on v9: `eslint-plugin-react`, `-import` and `-jsx-a11y` (via `eslint-config-next`) do not support ESLint 10 yet. npm reports ESLint 9 as no longer maintained.
- `npm audit` lists 21 low/moderate advisories in dev-only tooling (e.g. `minimatch`, `deepmerge` via lint and shadcn CLI dependencies); none in runtime dependencies.
- Brand name, logo and marketing copy are placeholders in `src/config/site.ts` and the home page.
- No dark-mode toggle, sitemap/robots or structured data yet.

**Deferred:** F3 adds the frontend Dockerfile and CI. S1/API integration adds real auth, the `proxy.ts` route guard, session forwarding, TanStack Query, React Hook Form and OpenAPI type generation. Module pages and their navigation come with their modules.

### F1.1 final verification (2026-11-03): approved

Reviewed on commit `30f27d1`; no backend code was changed.

| Area | Result |
|---|---|
| .NET 10 | `net10.0` set once in `Directory.Build.props`; SDK 10.0.114 pinned in `global.json`; central package versions on the 10.x lines |
| Projects and layering | Exactly 8 projects; references match `backend-architecture.md` §4 and are enforced by `LayerDependencyTests` |
| DI | `AddApplication()` → `AddInfrastructure()` → `AddApiServices()`; the Worker uses the same Application/Infrastructure registrations |
| EF Core / PostgreSQL | One `AppDbContext`, Npgsql, snake_case, `__ef_migrations_history` in `public`, audit interceptor, fail-fast on a missing connection string |
| Errors | `GlobalExceptionHandler` + `ProblemDetailsEnricher`: unknown route → 404 `application/problem+json` with `code`, `traceId` and `correlationId` |
| Logging / correlation | Serilog (console template in Development, compact JSON in Production), request logging, `X-Correlation-Id` accepted, validated and echoed |
| Versioning / Swagger | URL-segment versioning; `/swagger/v1/swagger.json` 200 in Development only |
| Health | `/health/live` 200; `/health/ready` 503 with no PostgreSQL (expected) |
| CORS / environments | Preflight from `http://localhost:3000` allowed with credentials in Development; no origins in base/Production settings |
| Build / tests | `dotnet build --no-incremental`: **0 warnings, 0 errors**. **21/21 unit + 7/7 integration passed.** |

Non-critical observations, deferred to the module that needs them:

1. `IAppDbContext` XML comment still mentions `DbSet`s (known; fixed in the first database-dependent module, Decision I3).
2. `ProblemDetailsEnricher` summary lists `code`, `traceId` and `instance` but not `correlationId` (comment only).
3. `UseForwardedHeaders` has no `KnownProxies`/`KnownNetworks`, so only loopback proxies are trusted. That default is safe; trusted proxies get configured with the deployment (F3).
4. Serilog is not yet enriched with `UserId`/`Module` (planned from S1); `/health/ready` checks PostgreSQL only (Redis arrives in F3).

### Foundation reconciliation (2026-11-03)

- **Audit result:** no critical findings. Re-verified on .NET 10:
  - build: 0 warnings and 0 errors;
  - tests: 28/28 passing;
  - API: Development and Production behave as configured (Swagger 404 in Production);
  - Worker: starts, and fails fast without a connection string.
- **D1:** status summary above.
- **D2:** the reasons for the Contracts dependencies are documented in `backend-architecture.md` §4.1, `system-overview.md` §2, `backend/README.md` and `CLAUDE.md`.
- **D3:** `correlationId` vs `traceId` corrected in `system-overview.md` §7.5, `backend-architecture.md` §7.5 (error example) and `frontend-architecture.md` §4.
- **D4:** settings validation clarified in `system-overview.md` §6: a manual fail-fast check today; Options + `ValidateOnStart` for new settings sections from S1.
- **D5:** Swagger environments corrected in `backend-architecture.md` §7.8: Development only; there is no Staging configuration yet.
- **D6:** integration-test database strategy documented in `backend-architecture.md` §3.1: unreachable-port connection now; Testcontainers PostgreSQL from F3.
- **Decision I3 (Option B, approved):** Application uses module-specific persistence interfaces implemented by Infrastructure. There is no EF Core in Application and no generic repositories. Documented in `backend-architecture.md` §6.1 and `CLAUDE.md`.
  - **Follow-ups for the first database-dependent module:** fix the obsolete XML comment on `IAppDbContext`, which mentions `DbSet`s. Optionally (with approval) add EF Core and Dapper to the forbidden Application dependencies in `LayerDependencyTests`.
- **Git:** repository initialized at the project root (branch `main`) with an initial commit. The commit uses the existing global git identity; global git configuration was not changed. `.gitignore` now also excludes `*.pem` and `*.p12`.
- No application source code, project files or project references were changed.

### Master Instruction saved (2026-11-03)

- The file is `docs/MASTER_INSTRUCTION.md` (900 lines). It contains the full text the user provided, with no changes.
- **Verified:**
  - All 20 PART headings are present, in order.
  - All 9 ZONE sections are present.
  - The subsection counts match the original: 1.1–1.4, 3.1–3.5, 8.1–8.2, 9.1–9.4, Steps 1–5, and 11 completion-report items.
  - Spot-checked passages and the final line are intact.
- `CLAUDE.md` now names it as the primary specification. It includes the permanent rules from Master Instruction §1.2 and the required reading order: Master Instruction → `PROJECT_STATUS.md` → architecture and module docs.
- **Conflict noted:** Master Instruction §1.3 and Part 20 describe initializing from an *empty* folder. They ask for an initial status of "Backend: Not Implemented" and say not to create the solution yet. That describes the original Step 0, which is now in the past: F0, F1 and F1.1 are done. This file therefore keeps the **actual** status instead of resetting to "Not Implemented", following Part 17 ("Never mark incomplete work as completed… Keep the status accurate"). Nothing was deleted.

---

## F1.1: .NET 10 Migration (2026-11-03)

### Environment

| Item | Value |
|---|---|
| .NET 10 SDK installed (`dotnet --list-sdks`) | 10.0.114 |
| SDK selected in `backend/` (`dotnet --version`) | **10.0.114** |
| Runtimes used | Microsoft.NETCore.App / Microsoft.AspNetCore.App 10.0.14 |
| `TargetFramework` of all 8 projects | **net10.0**, inherited from `Directory.Build.props`. No `.csproj` sets its own TFM, so no `.csproj` needed changes. |

### Files changed

| File | Change |
|---|---|
| `backend/global.json` | SDK `8.0.413` → `10.0.114` (`rollForward: latestFeature` unchanged) |
| `backend/Directory.Build.props` | `net8.0` → `net10.0`; comment no longer names a specific version |
| `backend/Directory.Packages.props` | Package versions (table below) |
| `backend/.config/dotnet-tools.json` | dotnet-ef `8.0.33` → `10.0.14` |
| `src/LearningPlatform.API/Common/OpenApi/ConfigureSwaggerOptions.cs` | `using Microsoft.OpenApi.Models;` → `using Microsoft.OpenApi;` (Swashbuckle 10 uses Microsoft.OpenApi 2.x). `OpenApiInfo` usage is unchanged. |
| `src/LearningPlatform.API/Common/Extensions/ServiceCollectionExtensions.cs` | Removed `options.AssumeDefaultVersionWhenUnspecified = true;`, which the Asp.Versioning 10 analyzer AV0016 flags as an error. With URL-segment versioning it had no effect. `DefaultApiVersion`, `ReportApiVersions`, `UrlSegmentApiVersionReader`, the ApiExplorer group format and URL substitution are unchanged. |
| Docs | `README.md`, `backend/README.md`, `CLAUDE.md`, `docs/architecture/backend-architecture.md`, `docs/architecture/database-design-principles.md`, this file. `system-overview.md` has no framework-version references and was not changed. |

No analyzer was disabled and no warning was suppressed. `TreatWarningsAsErrors` stays on.

### Package versions

| Package | Old | New |
|---|---|---|
| Microsoft.EntityFrameworkCore | 8.0.33 | 10.0.14 |
| Microsoft.EntityFrameworkCore.Design | 8.0.33 | 10.0.14 |
| Npgsql.EntityFrameworkCore.PostgreSQL | 8.0.11 | 10.0.3 |
| EFCore.NamingConventions | 8.0.3 | 10.0.1 |
| Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore | 8.0.33 | 10.0.14 |
| Asp.Versioning.Mvc | 8.1.1 | 10.2.1 |
| Asp.Versioning.Mvc.ApiExplorer | 8.1.1 | 10.2.1 |
| Swashbuckle.AspNetCore | 8.1.4 | 10.3.1 |
| Microsoft.Extensions.Hosting | 8.0.1 | 10.0.14 |
| Serilog.AspNetCore | 8.0.3 | 10.0.0 |
| Serilog.Extensions.Hosting | 8.0.0 | 10.0.0 |
| Serilog.Settings.Configuration | 8.0.4 | 10.0.1 |
| Microsoft.AspNetCore.Mvc.Testing | 8.0.33 | 10.0.14 |
| dotnet-ef (local tool) | 8.0.33 | 10.0.14 |

**Unchanged (compatible with net10.0, verified by build and tests):** FluentValidation 11.12.0, FluentValidation.DependencyInjectionExtensions 11.12.0, Serilog.Sinks.Console 6.1.1, Serilog.Formatting.Compact 3.0.0, Microsoft.NET.Test.Sdk 17.14.1, xunit 2.9.3, xunit.runner.visualstudio 3.1.5, coverlet.collector 6.0.4, NetArchTest.Rules 1.3.2. TestHost is not referenced directly; it comes transitively through Mvc.Testing 10.0.14. All versions are stable releases; there are no previews or RCs.

### Verification

| Check | Result |
|---|---|
| `dotnet --version` | 10.0.114 |
| `dotnet tool restore` | Succeeded (dotnet-ef 10.0.14) |
| `dotnet restore` | Succeeded: all 8 projects |
| `dotnet build --no-incremental` | **Succeeded: 0 warnings, 0 errors**. All outputs are in `bin/Debug/net10.0/`. |
| UnitTests | **21/21 passed**, 0 skipped. This includes all 5 `LayerDependencyTests` architecture tests. |
| IntegrationTests | **7/7 passed**, 0 skipped |
| API (`dotnet run --project src/LearningPlatform.API --launch-profile http`, Development, placeholder connection string, no PostgreSQL running) | `/health/live` **200**. `/health/ready` **503** `{"status":"Unhealthy",...,"postgres":"Unhealthy"}`, as expected with no PostgreSQL running; this is not a migration failure. `/api/v1/system/info` **200**, with `api-supported-versions: 1.0`. `/swagger/index.html` **200**. `/swagger/v1/swagger.json` **200** (OpenAPI 3.0.4, `/api/v1/system/info` listed). Unknown route **404** `application/problem+json` with `code`, `traceId` and `correlationId`. `X-Correlation-Id` is echoed. |
| Worker with a connection string | Started: Serilog initialized, DI built, "Application started", Development environment. Stopped manually. |
| Worker without a connection string | Logs `FTL LearningPlatform.Worker terminated unexpectedly` with `InvalidOperationException: Connection string 'Postgres' is not configured...` and exits with a non-zero code (0xE0434352, the unhandled CLR exception from the rethrow in `Program.cs`). Same behavior as before. |

### Commands executed (from `backend/`)

```bash
dotnet --list-sdks
dotnet --version                     # 10.0.114 after the global.json change
# edits: global.json, Directory.Build.props, Directory.Packages.props, .config/dotnet-tools.json,
#        ConfigureSwaggerOptions.cs, ServiceCollectionExtensions.cs
dotnet tool restore
dotnet restore
dotnet build --no-restore --no-incremental
dotnet test --no-build --logger "console;verbosity=normal"
ConnectionStrings__Postgres="Host=localhost;...;Timeout=2" dotnet run --no-build --project src/LearningPlatform.API --launch-profile http
ConnectionStrings__Postgres="Host=localhost;..." dotnet run --no-build --project src/LearningPlatform.Worker
dotnet run --no-build --project src/LearningPlatform.Worker   # without a connection string
```

### Remaining notes

- `SequentialGuid.NewGuid()` is unchanged. `Guid.CreateVersion7()` is available on .NET 10; switching is an optional follow-up, not part of this migration.
- Microsoft.NET.Test.Sdk (17.14.1) and xUnit (2.x) work on net10.0 and were deliberately not upgraded, because newer major lines are not required.

---

## Foundation Audit (2026-11-03, before F1.1)

> This section records the state **before** the migration. The current state is described in F1.1 above.

### Current .NET state

| Item | Value |
|---|---|
| Installed SDKs (`dotnet --list-sdks`) | 3.1.113, 6.0.413, 8.0.204, 8.0.413, 9.0.102, 9.0.305, **10.0.114** |
| Installed runtimes | Includes Microsoft.NETCore.App and Microsoft.AspNetCore.App **10.0.14** |
| SDK selected in `backend/` (`dotnet --version`) | **8.0.413**, because `global.json` pins `8.0.413` with `rollForward: latestFeature` (stays on 8.0.x) |
| `TargetFramework` (all 8 projects, set once in `Directory.Build.props`) | **net8.0** |
| `Directory.Packages.props` | All on 8.x lines (EF Core 8.0.33, Npgsql 8.0.11, Asp.Versioning 8.1.1, Swashbuckle 8.1.4, Serilog.AspNetCore 8.0.3) |
| `.config/dotnet-tools.json` | dotnet-ef 8.0.33 |

**Result: the .NET 10 migration has NOT been done.** The .NET 10 SDK is installed, but the solution still pins and targets .NET 8.

### Verification of the current (net8.0) solution

| Check | Result |
|---|---|
| `dotnet restore` | Succeeded (8 projects) |
| `dotnet build` (warnings as errors) | Succeeded: 0 warnings, 0 errors |
| `dotnet test`: UnitTests | 21/21 passed |
| `dotnet test`: IntegrationTests | 7/7 passed |
| API start (`--launch-profile http`, placeholder connection string, no DB) | `/health/live` 200, `/health/ready` 503 (expected, no PostgreSQL), `/api/v1/system/info` 200, `/swagger/v1/swagger.json` 200, unknown route 404 |
| Solution structure | Exactly 8 projects. References match `docs/architecture/backend-architecture.md` §4 and are enforced by `LayerDependencyTests`. |

### .NET 10 trial upgrade (on a throwaway copy, NOT applied to the repo)

The documented upgrade steps were applied to a scratch copy of `backend/` to find the exact changes the migration needs. Result: **builds with 0 warnings, 28/28 tests pass, and the API boots with Swagger working on net10.0**, once the changes below are made.

| File | Change |
|---|---|
| `backend/global.json` | `"version": "8.0.413"` → `"10.0.114"` |
| `backend/Directory.Build.props` | `net8.0` → `net10.0` (and update the comment) |
| `backend/Directory.Packages.props` | EF Core, EF Core Design, HealthChecks.EntityFrameworkCore, Microsoft.Extensions.Hosting, Mvc.Testing 8.0.x → **10.0.14**; Npgsql.EntityFrameworkCore.PostgreSQL → **10.0.3**; EFCore.NamingConventions → **10.0.1**; Asp.Versioning.Mvc / .ApiExplorer → **10.2.1**; Swashbuckle.AspNetCore → **10.3.1**; Serilog.AspNetCore → **10.0.0**; Serilog.Extensions.Hosting → **10.0.0**; Serilog.Settings.Configuration → **10.0.1** |
| `backend/.config/dotnet-tools.json` | dotnet-ef 8.0.33 → 10.0.14 |
| `src/LearningPlatform.API/Common/OpenApi/ConfigureSwaggerOptions.cs` | **Required code change:** `using Microsoft.OpenApi.Models;` → `using Microsoft.OpenApi;` (Swashbuckle 10 uses Microsoft.OpenApi 2.x) |
| `src/LearningPlatform.API/Common/Extensions/ServiceCollectionExtensions.cs` | **Required code change:** remove `options.AssumeDefaultVersionWhenUnspecified = true;`. The Asp.Versioning 10 analyzer AV0016 fails the build because of warnings-as-errors, and the option has no effect with URL-segment versioning. |
| `src/LearningPlatform.Domain/Common/SequentialGuid.cs` | Optional: switch callers to `Guid.CreateVersion7()` (planned in `backend/README.md`) |
| Docs | `README.md`, `backend/README.md`, `docs/architecture/backend-architecture.md`: replace "net8.0 / 8.0.4xx" with net10.0 / 10.0.1xx |

Test packages (xUnit 2.9.3, Microsoft.NET.Test.Sdk 17.14.1, NetArchTest 1.3.2) and FluentValidation 11.12.0 work unchanged on net10.0.

### Documentation consistency findings

- `README.md` still says "Status: **Foundation (Step 0)**. Only documentation...". This is stale, because F1 is done.
- `README.md`, `backend/README.md` and `backend-architecture.md` describe .NET 8. This is correct for now, and must change with the migration.
- `CLAUDE.md` did not exist. It was created in this audit from the existing docs and code.
- The complete original **Master Instruction** is not stored in the repository. `CLAUDE.md` contains only rules that are verifiable from the existing docs and code.

### Current project structure

```
Educational-Learning-Platform/     (project root; project name is LearningPlatform)
├── backend/                       LearningPlatform.sln, 8 projects (src × 6, tests × 2)
├── frontend/                      empty (.gitkeep): F2 not started
├── database/{seeds,scripts}/      empty
├── infrastructure/docker/         empty: F3
├── docs/architecture/             4 docs
├── docs/modules/                  module-roadmap.md
├── docs/api/                      empty
├── CLAUDE.md, README.md, PROJECT_STATUS.md, .env.example, .editorconfig, .gitignore, .gitattributes
└── LearningPlatform.code-workspace
```

---

## F1: Backend Solution Skeleton

### What was created

- `backend/LearningPlatform.sln` with **exactly 8 projects** (`src/` × 6, `tests/` × 2), target framework **net8.0 (LTS)**
- Build configuration:
  - `global.json`: SDK 8.0.413
  - `nuget.config`: nuget.org only
  - `Directory.Build.props`: nullable, implicit usings, warnings as errors
  - `Directory.Packages.props`: central package versions
  - `.config/dotnet-tools.json`: dotnet-ef 8.0.33
- Project references follow Clean Architecture and are enforced by architecture tests
- **Domain:** `Entity`, `AuditableEntity`, `SequentialGuid` (UUID v7). No business entities.
- **Contracts:** `PagedResponse<T>`, `PagingDefaults`, `ErrorCodes`, `SystemInfoResponse`
- **Application:** `IAppDbContext`, `ICurrentUser`, `Result`/`Result<T>`/`Error`, `AddApplication()` (FluentValidation registration)
- **Infrastructure:**
  - `AppDbContext` using Npgsql and snake_case naming
  - `AuditableEntityInterceptor`
  - `AddInfrastructure()`, which fails fast if `ConnectionStrings:Postgres` is missing
  - PostgreSQL readiness health check
- **API:**
  - Serilog structured logging
  - URL-segment API versioning
  - Swagger (one document per version, with XML comments)
  - ProblemDetails with `code`, `traceId` and `correlationId`
  - `GlobalExceptionHandler`
  - Correlation-ID middleware
  - CORS policy for the frontend
  - `/health/live` and `/health/ready`
  - `GET /api/v1/system/info`
  - Development and Production settings
- **Worker:** a generic host with Serilog, the Application and Infrastructure layers, and `SystemCurrentUser`. Hangfire comes in F3.
- `backend/README.md`: build, run, configure, migrate, and upgrade the target framework

### Database migrations

None. No business entities exist yet. The migration commands are documented in `backend/README.md`.

### APIs

| Method | Route | Auth |
|---|---|---|
| GET | `/health/live` | Anonymous |
| GET | `/health/ready` | Anonymous |
| GET | `/api/v1/system/info` | Anonymous |
| GET | `/swagger` (Development only) | – |

### Frontend pages

None. The frontend starts in F2.

### Tests performed

| Suite | Result |
|---|---|
| `dotnet build` (clean, warnings-as-errors) | Succeeded: 0 warnings, 0 errors |
| UnitTests (architecture rules, SequentialGuid, AuditableEntity, Result, PagedResponse) | 21 passed |
| IntegrationTests (health live/ready, versioned endpoint, ProblemDetails 404, correlation ID, OpenAPI doc) | 7 passed |
| Manual run: `dotnet run` API on :5080 | live 200, ready 503 (no DB, as expected), info 200, swagger 200, 404 as problem+json |
| Manual run: Worker | Starts with a connection string. Exits with a fatal log when the connection string is missing. |

### Commands used

```bash
# Scaffolding (from backend/)
dotnet new sln -n LearningPlatform
dotnet new webapi    -n LearningPlatform.API              -o src/LearningPlatform.API -f net8.0 --use-controllers
dotnet new classlib  -n LearningPlatform.Application      -o src/LearningPlatform.Application -f net8.0
dotnet new classlib  -n LearningPlatform.Domain           -o src/LearningPlatform.Domain -f net8.0
dotnet new classlib  -n LearningPlatform.Infrastructure   -o src/LearningPlatform.Infrastructure -f net8.0
dotnet new classlib  -n LearningPlatform.Contracts        -o src/LearningPlatform.Contracts -f net8.0
dotnet new worker    -n LearningPlatform.Worker           -o src/LearningPlatform.Worker -f net8.0
dotnet new xunit     -n LearningPlatform.UnitTests        -o tests/LearningPlatform.UnitTests -f net8.0
dotnet new xunit     -n LearningPlatform.IntegrationTests -o tests/LearningPlatform.IntegrationTests -f net8.0
dotnet sln add --solution-folder src   src/*/*.csproj
dotnet sln add --solution-folder tests tests/*/*.csproj
dotnet new tool-manifest
dotnet tool install dotnet-ef --version 8.0.33
# Project references and package versions were then written directly into the .csproj files
# and Directory.Packages.props (central package management).

# Verification
dotnet restore
dotnet build --no-incremental
dotnet test
dotnet run --project src/LearningPlatform.API --launch-profile http
dotnet run --project src/LearningPlatform.Worker
```

### How to run

```bash
cd backend
dotnet user-secrets set "ConnectionStrings:Postgres" "Host=localhost;Port=5432;Database=learning_platform;Username=lp_app;Password=<local>" --project src/LearningPlatform.API
dotnet run --project src/LearningPlatform.API --launch-profile http
# open http://localhost:5080/swagger
```

---

## F0: Monorepo Foundation

- Root folders: `frontend/`, `backend/`, `database/`, `infrastructure/`, `docs/`
- Root files: `README.md`, `PROJECT_STATUS.md`, `.gitignore`, `.gitattributes`, `.editorconfig`, `.env.example`, `LearningPlatform.code-workspace`
- Architecture docs in `docs/architecture/` and the roadmap in `docs/modules/module-roadmap.md`

## Next Planned Step

**F4 is completed and committed** (see "F4: Localization Foundation" above). The next task is the **S1-00 readiness audit** (read-only, not yet performed), which starts **only after explicit approval**; S1 implementation follows only after a further approval. Approved order: F4 → S1 → S2 → L1 → S4 → S3 → remaining Learning modules → Subscription modules. After F4: **S1** (SZ-01 + SZ-02 + SZ-06) per `docs/modules/security-zone.md`. Dockerfiles, CI and Hangfire are scheduled separately, when the user approves them.

## Open Decisions / Notes

| # | Topic | Notes |
|---|---|---|
| 1 | .NET version | **Resolved in F1.1.** The solution targets net10.0 with SDK 10.0.114. |
| 2 | Docker | **Resolved.** Docker 29.9.2 / Compose v5.6.1 installed (verified 2026-11-03). `dotnet test` needs Docker running (Testcontainers). |
| 3 | Machine NuGet feed | A machine-wide feed (`sitecore.myget.org`) is unreachable. `backend/nuget.config` bypasses it for this repo. |
| 4 | Authentication | Design approved (S1-00, 2026-11-04): `docs/modules/security-zone.md`. Not implemented: `AddAuthentication()`/`AddAuthorization()` still have no schemes until S1. |
| 5 | Payment gateway | Not chosen yet. Decide before P4. |
| 6 | Email/SMS providers | Not chosen yet. S1 uses the `IEmailSender` abstraction with a Development-only sender (server-side log). Production reset/verification/invitation emails stay unavailable until a provider is chosen. SMS is out of scope. |
| 7 | Source control | **Resolved.** `origin` = `https://github.com/samiulnahid/Educational-Learning-Platform.git`; `main` pushed. |
| 8 | Root folder name | **Resolved (2026-11-03).** Renamed `Lreaning Platform` → `Educational-Learning-Platform`, verified by git, build and tests. The project and solution name stays `LearningPlatform`. |
| 9 | Master Instruction | **Resolved.** It is saved as `docs/MASTER_INSTRUCTION.md`. The Contracts edges are justified and documented in `backend-architecture.md` §4.1. |
| 11 | Persistence access | **Decided (I3, Option B).** See `backend-architecture.md` §6.1. |
| 10 | Stale README status | **Resolved in F1.1.** |
| 12 | Windows reserved ports | **Worked around in the project (2026-11-03); Windows unchanged by the user's decision.** Cause: `HKLM\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\MaxUserPort` = 15000 (legacy setting, origin unknown; `ReservedPorts` 1433-1434 suggests a SQL Server install). It makes the dynamic port range 1024–15000 instead of the Windows default 49152–65535. WinNAT/Hyper-V reserves blocks of about 100 ports from that range, re-chosen at boot; currently these include 2930–3129, so 3000 and 3100 fail with `EACCES`. The frontend defaults moved to **15300/15400**, outside the range. MaxUserPort, WinNAT and the dynamic range are **not** to be changed until the reason for MaxUserPort is known. Backend ports (5080, 5433, 6379, 5050) are inside the range and bindable today, but could be reserved after a reboot. If that happens, override them through configuration. |
| 14 | Pending security decisions | Audit-log retention period (configurable, no deletion until decided); distributed (multi-instance) rate limiting; whether sign-in requires a verified email (decided with the email provider); production cookie domain (`www.`/`api.`). |
| 15 | Localization | Bangla/English mandatory (Master Instruction Part 21). Default language is a platform setting, never hard-coded; seeded at first start from `Localization__DefaultLanguage`. Bengali numerals possible later as a setting. |
| 13 | Local PostgreSQL service | `postgresql-x64-18` (Windows service) runs on 5432 and is untouched. Docker PostgreSQL uses 5433; connection strings must use 5433. |

## Module Completion Tracker

| Module | Backend | Frontend | Tests | Docs |
|---|---|---|---|---|
| _(no business modules yet)_ | | | | |
