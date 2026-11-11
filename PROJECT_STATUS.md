# Project Status

_Last updated: 2026-11-11 (S1 operationally closed; S1.8b A1–A6 completed)_

## Status Summary

This file records the **actual** state of the project, not the empty-folder template in Master Instruction §1.3 (see "Master Instruction saved" below).

| Area (Master Instruction §1.3 / Part 17) | Status |
|---|---|
| Project | Educational Learning Platform (`LearningPlatform`) |
| Master Instruction | Created and verified: `docs/MASTER_INSTRUCTION.md` |
| Current phase | **Phase 0 (Foundation) is completed, and the Phase 1 Security core milestone S1 is operationally closed (2026-11-11).** S2 and the later phases have not started; S2 starts only after the owner's explicit approval. History: F0–F3, Step 5 and S1-00 (architecture) are done and approved. **F4 Localization Foundation completed (F4.1–F4.6, 2026-11-04):** all six phases reviewed, approved and committed. **S1 (Security Zone) implementation closed 2026-11-07** (S1.1–S1.8 approved; **S1 operationally closed 2026-11-11**, after S1.8b A1–A6, with the owner's approval): S1-00 readiness audit and decisions S1-A–S1-K approved (2026-11-05); **S1.1 (identity persistence and Data Protection) completed 2026-11-05:** implemented, verified, and its migration applied to the local database. **S1.2 (SuperAdmin bootstrap and audit write path) completed 2026-11-05** (reviewed and approved). **S1.3 (authentication API) completed 2026-11-05** (S1.3a–S1.3g; all verification passed). **S1.4 (account tokens, email, password reset, invitations) completed 2026-11-06** (S1.4a–S1.4e approved; S1.4f approved); **S1.5 (user management) completed 2026-11-06** (approved). **S1.6 (sessions and account security) completed 2026-11-06** (approved). **S1.7 (frontend authentication) completed 2026-11-07 (approved):** S1.7a (frontend authentication foundation), S1.7b (login, session resume, panel guards, user menu and sign-out), S1.7c (forgot password, password reset, invitation acceptance, with the shared request-time fix) and S1.7d (Profile › Security, with the 24-hour time format) all approved; the planned S1.7e/S1.7f were folded into them. **S1.8 (hardening) completed 2026-11-07 (approved):** database-ordered multi-session locking for sign-in and sign-out, minimal security headers, `application/problem+json` for every error, replaced session ids in `auth.sign_in`. **S1.8b** (verification against the real API): **A1 completed 2026-11-07** (verified backup and disposable restore test, migration SQL for review); **A2–A5 completed 2026-11-11** (local migration, SuperAdmin bootstrap, API checks with the T7 security-header fix, signed-in browser checks); **A6 completed 2026-11-11** (final verification and documentation; V1–V7 PASS). **S1 operationally closed 2026-11-11** (approved by the owner). |
| Monorepo foundation (F0) | **Completed.** `frontend/`, `backend/`, `database/`, `infrastructure/`, `docs/`, root files and architecture docs exist. |
| Backend foundation (F1) | **Completed.** 8 projects, Clean Architecture references, DI, EF Core + Npgsql wiring, error handling, logging, versioning, Swagger, health checks. |
| .NET 10 migration (F1.1) | **Completed.** net10.0, SDK 10.0.114 |
| Frontend | **Foundation (F2) + API integration (Step 5).** Next.js 16.4 + React 19.3 + TypeScript 6.0 + Tailwind 4.3 + shadcn/ui. Public home page, Student/Admin/Marketing panel shells, design system, shared states. API client with generated OpenAPI types (`npm run api:types`), `services/system.ts`, development-only `/dev/health` page that calls the API from the server and from the browser. **Bangla/English (F4):** `next-intl`, `/bn` and `/en` public/auth URLs, unprefixed panels (`lp_locale` cookie, written by page loads only), language switcher, all interface text in `messages/{bn,en}` (7 namespaces, 277 keys, identical in `bn` and `en`; 6 namespaces and 171 keys at the end of F4); reference: `docs/architecture/localization.md`. Bangla texts are drafts pending native-speaker review. **Authentication (S1.7):** sign-in with silent session resume, panel guards (`proxy.ts` redirect hint plus a request-time `GET /api/v1/me` check in each panel layout), user menu and sign-out, forgot password, password reset, invitation acceptance, and Profile › Security in each panel; `/register` is an invitation-only information page. The signed-in flow was verified against the real API in S1.8b A5 (2026-11-11). Not built: Admin › Users. No business features yet. See `frontend/README.md`. |
| Database | **PostgreSQL 18.6 runs in Docker** (host port 5433), the only local database for this project. The API connects to it, and `/health/ready` checks it. **First migration (F4.2):** `20261104040248_Platform_AddLanguagesAndSettings` (`platform.languages`, `platform.settings`), applied locally. **S1.1 migration** `20261105013537_Identity_Initial` (schemas `identity`, `audit`, table `platform.data_protection_keys`): verified in disposable containers, then **applied to the local database on 2026-11-05** after a verified backup. **S1.3 migration** `20261105062942_Identity_SessionSecurityStamp` (`identity.sessions.security_stamp_hash`): verified in disposable containers, then **applied to the local database on 2026-11-11** (S1.8b A2) after verified backups (`D:\My Dream\backups\learning-platform\`). **All three migrations are applied locally**, with no pending migration or model change. **Local data (2026-11-11):** 1 SuperAdmin, created by the owner with the bootstrap command (S1.8b A3); the revoked sessions, consumed refresh tokens and audit rows from the S1.8b checks. Migrations are applied with `npm run db:migrate`. |
| Infrastructure | **Local Docker Compose (F3):** `infrastructure/docker/compose.yaml` with PostgreSQL 18.6, Redis 8.10.3 and optional pgAdmin 9.19 (`tools` profile), bound to 127.0.0.1, named volumes. Redis is wired into the backend (shared connection + readiness check). **Not yet:** Dockerfiles (API, Worker, frontend), Hangfire, CI. See `infrastructure/README.md`. |
| API | On **http://localhost:15080**. **Platform:** `/health/live`, `/health/ready`, `GET /api/v1/system/info`, `GET /api/v1/system/health` (typed, sanitized), `GET /api/v1/localization` (F4), Swagger (Development). **Identity and authentication (S1.3–S1.6):** `GET /api/v1/auth/csrf`; `POST /api/v1/auth/login`, `/refresh`, `/logout`, `/forgot-password`, `/reset-password`, `/accept-invitation`; `GET /api/v1/me`, `PUT /api/v1/me/language`, `GET /api/v1/me/sessions`, `DELETE /api/v1/me/sessions/{id}`, `POST /api/v1/me/sessions/revoke-others`, `PUT /api/v1/me/password`; user management, SuperAdmin only in S1: `GET /api/v1/users`, `GET /api/v1/users/{id}`, `POST /api/v1/users/{id}/status`, `POST /api/v1/users/invitations`, `POST /api/v1/users/{id}/invitations/resend`, `POST /api/v1/users/{id}/sessions/revoke`. **Security:** secure by default (fallback policy with an explicit anonymous list), JWT only from the `lp_at` cookie with a PostgreSQL session check on every request, Origin/Referer and anti-forgery checks on every state-changing request, per-instance rate limits, minimal security headers, `application/problem+json` errors. **Verified against the real API:** the anonymous endpoints in S1.8b A4 and the signed-in flow (sign-in, refresh, sign-out, `/me`, language, session list) in A5; the other endpoints are covered by the backend integration tests (disposable databases), not by S1.8b. Request localization (`Accept-Language` → platform default, `Content-Language`), localized ProblemDetails, NFC input. Global FluentValidation action filter; CORS restricted to explicit origins (dev 15300, e2e 15400). See `docs/api/README.md`. |
| Business modules | **Not started** (no Learning or Subscription module yet). S1 is not a business module: the **Security core milestone S1 (SZ-01/02/06) is completed** (operationally closed 2026-11-11), and **S2** (SZ-03/07/08) starts only after the owner's explicit approval. Approved order (F4 done): S1 (SZ-01/02/06) → S2 (SZ-03/07/08) → L1 (LZ-01) → S4 (SZ-04) → S3 (SZ-05) → remaining L → P. See `docs/modules/module-roadmap.md`. |
| Tests | **S1.8b, 2026-11-11 (latest):** backend `dotnet test` **1,064 passed, 0 skipped** (442 unit + 622 integration, after the T7 fix); `test:e2e:api` **5 passed** against the real API (A4 re-run). **A6, 2026-11-11:** `npm run check` exit 0; frontend `test:unit` 115 passed; `test:e2e` 307 passed, 3 skipped (viewport-conditional by design). **S1.8, 2026-11-07:** backend `dotnet test` 1,063 passed (442 unit + 621 integration); `npm run check` passed; frontend `test:unit` 115 passed, `test:e2e` 307 passed, 3 skipped. Earlier: S1.3g, 2026-11-05: backend `dotnet test` **527 passed** (220 unit + 307 integration, Testcontainers included); `npm run check` passed; frontend `test:e2e` 120 passed, 3 skipped; `test:e2e:api` 5 passed. S1.2, 2026-11-05: backend `dotnet test` **259 passed** (163 unit + 96 integration, Testcontainers included); frontend `test:e2e` 120 passed, 3 skipped. S1.1, 2026-11-05: backend `npm run test:backend` **121 passed** (52 unit + 69 integration). F4.5, 2026-11-04 (frontend; unchanged and re-verified in S1.1): Frontend `npm run test:e2e` **120 passed, 3 skipped by design** (desktop, mobile, proxy) in each of 5 consecutive runs; `npm run test:e2e:api` **5 passed**. The formerly intermittent switcher test is fixed (root cause in `proxy.ts`, see "F4.5" below). |
| Source control | Branch `main`. Remote `origin` = `https://github.com/samiulnahid/Educational-Learning-Platform.git`. **All seven F4-era commits are pushed: `origin/main` is at `2c89caa`** (verified 2026-11-05 with `git ls-remote origin refs/heads/main`; pushed 2026-11-04 20:19 +0600): `16b5abf` S1-00 docs, `a72c130` F4.1 route moves, `7604ebe` F4.1–F4.4, `dd37f37` F4.5 (proxy fix + bilingual tests), `4803974` F4.6 (documentation), `46e2076` project checkpoint, `2c89caa` checkpoint correction. **S1 committed locally by the owner (2026-11-07):** `ec84724 feat(security): implement S1 identity and authentication` (354 files). **Not pushed:** local `main` is 1 commit ahead of `origin/main` (`2c89caa`). **Uncommitted (2026-11-11, at S1 closure):** the T7 fix (`CsrfSetup.cs`, `CsrfProtectionTests.cs`) and the S1.8b/A6 documentation updates: 10 modified files, none staged, none untracked; HEAD `ec84724c67ddd448d14aea0e17dcfb13a79a679b`. Commit and push only when the owner asks. |
| F2 (Frontend Foundation, "Step 3") | **Done and reviewed (2026-11-03).** Commit `aa188bd feat(frontend): implement F2 frontend foundation`, pushed. Details in "F2: Frontend Foundation" below. |
| Step 5 (Frontend ↔ backend integration) | **Implemented, verified and approved (2026-11-04).** Committed as `c2fbb63 feat(integration): connect Next.js frontend with ASP.NET Core API` and pushed. Details in "Step 5: Frontend and Backend Integration" below. |
| F3 (Local Infrastructure, "Step 4") | **Implemented, verified and reviewed (2026-11-03).** Committed (`813a068`) and pushed. Approved scope: Compose (PostgreSQL, Redis, optional pgAdmin), backend Redis support, Testcontainers tests, docs. Out of scope by decision: Dockerfiles, frontend standalone output, CI, Hangfire, migrations. Details in "F3: Local Infrastructure" below. |
| Project root | `D:\My Dream\Educational-Learning-Platform` (renamed 2026-11-03, see below) |
| Known issues | **Panels require a session:** without the access cookie `proxy.ts` redirects to the login page, each panel layout checks the session with `GET /api/v1/me` at request time, and the API authorizes every request (verified in S1.8b A5: role mismatches redirect to the user's own panel, no panel access after sign-out). Open S1 concerns: `docs/handover/NEXT_STEPS.md` §2. Localization limitations (draft Bangla texts pending native-speaker review, the 404/`/dev/health`/panel title gaps, e2e coverage gaps): `docs/architecture/localization.md` §9. Windows reserves TCP port blocks below 15000 on this machine, so all app ports are above 15000 (note #12); the Docker ports 5433/6379/5050 are below it and could be reserved after a reboot (override in `.env`). |
| Next step | **S1 is operationally closed (2026-11-11).** Next: the owner's decision on committing (the T7 fix and the S1.8b/A6 documentation are uncommitted) and pushing (`ec84724` is not pushed). The next milestone, **S2**, starts only after the owner's explicit approval. Open concerns: `docs/handover/NEXT_STEPS.md` §2. Approved order: **F4 (done) → S1 → S2 → L1 → S4 → S3 → remaining Learning modules → Subscription modules.** |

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
| F0, F1, F1.1 (approved), Master Instruction, foundation audit and reconciliation (docs D1–D6, Decision I3, git init), folder rename, GitHub remote, F2 (reviewed), F3 (reviewed), Step 5, S1-00 (architecture), F4 (F4.1–F4.6), S1.1–S1.8 (approved), S1.8b A1–A6, **S1 operationally closed (2026-11-11)** | – | Deferred from F3: Dockerfiles (API, Worker, frontend), CI, Hangfire. Modules: S2, L1, S4, S3, L2–L9, P1–P5; Zones 4–6 later; Zones 7–9 future only |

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

### S1: Security Zone (from 2026-11-05; operationally closed 2026-11-11)

Design: `docs/modules/security-zone.md` (decisions D1–D18 and S1-A–S1-K, §2a). Milestones S1.1–S1.8, each reviewed and approved before the next.

| Milestone | Scope | Status |
|---|---|---|
| S1-00 | Readiness audit, final decisions, safeguards (migration safety, refresh-token concurrency, certificate setup) | Approved 2026-11-05 |
| **S1.1** | Identity persistence and Data Protection | **Completed 2026-11-05** (implemented, verified, migration applied locally) |
| **S1.2** | SuperAdmin bootstrap and audit write path | **Completed 2026-11-05** (reviewed and approved; no migration; bootstrap not run on the local database) |
| **S1.3** | Authentication API | **Completed 2026-11-05** (S1.3a–S1.3g; migration verified in containers, not applied locally) |
| **S1.4** | Account tokens, email, password reset, invitations | **Completed 2026-11-06** (S1.4a–S1.4f approved). No migration; nothing run against the local database |
| **S1.5** | User management: list, details, status changes | **Completed 2026-11-06** (S1.5a–S1.5c approved). Backend only; no migration; nothing run against the local database |
| **S1.6** | Sessions and account security | **Completed 2026-11-06** (approved). Backend only; no migration; nothing run against the local database |
| **S1.7** | Frontend authentication | **Completed 2026-11-07** (S1.7a–S1.7d approved; S1.7e/S1.7f folded into them). Admin › Users excluded |
| **S1.8** | Hardening | **Completed 2026-11-07** (approved). Backend and frontend; no migration, no new package |
| S1.8b | Real-API verification | **A1 completed 2026-11-07** (PASS with concerns). **A2–A5 completed 2026-11-11:** A2 migration PASS, A3 bootstrap PASS, A4 PASS after the T7 fix, A5 PASS with deviations. **A6 completed 2026-11-11** (V1–V7 PASS). **S1 operationally closed 2026-11-11** |

**Recorded follow-up for S1.5 (from the S1.4d final review, 2026-11-06), done in S1.5b:** when an account's status changes (blocked, disabled, suspended, deleted), supersede its outstanding password-reset tokens in the same transaction. Since S1.4d, a reset token presented for an ineligible account is used up for good (`auth.password_reset_failed`), but a link that is never presented stays valid until it expires (60 minutes) and would work again if the account were reactivated within that time.

#### S1.8: hardening (completed 2026-11-07, approved)

Design as implemented: `docs/modules/security-zone.md` §5.11. No migration, no new package, no API contract change. Nothing touched the local development database: every test used a disposable Testcontainers database or the test-only stub API.

- **Approved decisions (2026-11-07):**
  1. Database-side lock order through `ISessionStore.RevokeManyAsync`, never sorting Guids in .NET.
  2. Real-API verification kept separate as **S1.8b**.
  3. Minimal security headers on frontend and API.
  4. `application/problem+json` for malformed-JSON errors without internal details.
  5. The ids of sessions revoked by a sign-in in the `auth.sign_in` metadata.
- **Lock order:**
  - `ISessionStore.RevokeManyAsync` (Application interface; implemented in `SessionStore`) sorts the ids in PostgreSQL (`ORDER BY id`, uuid order), then locks and revokes each still-active session through `SessionFamily` (session row, then its refresh tokens). It returns the revoked sessions with their owners.
  - `LoginHandler` and `LogoutHandler` use it for the two sessions a browser can present (access and refresh cookie). Before, they revoked them one by one in arbitrary order, which could deadlock with revoke-others, password change, password reset, status change or administrator revocation (a `500`, nothing partial committed).
  - Logout still writes one `auth.sign_out` per session actually ended, each with its `sessionId` and owner.
  - No retry policy was added.
- **Sign-in audit:** `auth.sign_in` metadata gains `replacedSessionIds` (ids only, never tokens) beside `replacedSessions`.
- **Security headers** on every API response (`SecurityHeadersMiddleware`, first in the pipeline, added when the response starts so error responses keep them, never duplicated) and every frontend response (`next.config.ts` `headers()`, which also covers proxy redirects, 404s and static files):
  - `Content-Security-Policy: frame-ancestors 'none'`, `X-Frame-Options: DENY`, `X-Content-Type-Options: nosniff`;
  - `Referrer-Policy: strict-origin-when-cross-origin`. `no-referrer` was ruled out: it would make same-origin POSTs send `Origin: null`, which the Origin check rejects under the one-host topology.
  - The full CSP stays in SZ-08.
- **Error content type:**
  - **Measured scope:** not only the malformed-JSON `400` but every controller `Result` error was labelled `application/json`, by `[Produces("application/json")]` on `ApiControllerBase`. Fixing all controller error responses (not only malformed JSON) was **approved 2026-11-07 as a justified scope extension** of decision 4.
  - **Fix:** a global `ProblemDetailsContentTypeFilter` (registered as an instance so its order applies after `[Produces]`) labels every ProblemDetails result `application/problem+json`; success bodies stay `application/json`. `AllowInputFormatterExceptionMessages = false` keeps System.Text.Json exception text out of responses.
  - **Unchanged:** `[Produces]` stays, so the OpenAPI document and `schema.ts` are unchanged; the document still lists `application/json` for error bodies until it can be regenerated (S1.8b). The frontend client is unaffected: it parses any JSON content type.
- **Files:**
  - **New:**
    - backend `src/LearningPlatform.API/Common/Security/SecurityHeadersMiddleware.cs`, `src/LearningPlatform.API/Common/ErrorHandling/ProblemDetailsContentTypeFilter.cs`;
    - tests `tests/LearningPlatform.IntegrationTests/Security/MultiSessionLockOrderTests.cs`, `tests/LearningPlatform.IntegrationTests/Platform/SecurityHeadersTests.cs`.
  - **Modified:**
    - backend: `ISessionStore.cs`, `SessionStore.cs`, `LoginHandler.cs`, `LogoutHandler.cs`, `ServiceCollectionExtensions.cs`, `WebApplicationExtensions.cs`;
    - tests: the seven unit-test `ISessionStore` fakes (`LoginHandlerTests` and `RefreshAndLogoutHandlerTests` now assert one batch and the audit ids), `Platform/ValidationTests.cs` (content-type tests and two probe actions);
    - frontend: `next.config.ts`, `tests/e2e/proxy.spec.ts` (header test);
    - docs: `docs/modules/security-zone.md` (status, D10, sign-in and sign-out, §5.10 concurrency, the audit-table note, §8 SZ-08, §13 tests, §14 risks, new §5.11), `docs/architecture/backend-architecture.md` (lock order), `docs/modules/module-roadmap.md` (status).
- **Tests added:**
  - **Functional:** sign-in with access and refresh cookies of different sessions; signing in as another account on a shared browser; sign-in without presented sessions; logout with two sessions of one user with one `auth.sign_out` each.
  - **Deterministic interleavings:** for sign-in and for logout. A raw transaction holds the lower session, the request is observed waiting in `pg_stat_activity`, then the higher session is requested.
  - **Stress:** 8 variants × 8 rounds, sign-in or logout with two presented sessions racing revoke-others, a password change, a status change and an administrator revocation. No `5xx`, and both presented sessions and their refresh tokens always end.
  - **API security headers:** a success, a routing 404, a 401 challenge, an Origin 403, a controller `Result` error, an exception-handler 500 (which reveals nothing of the exception), a health endpoint.
  - **Frontend security headers:** a page, a static asset, the proxy's language and session redirects, a 404, a signed-in panel page.
  - **Content types:** four unreadable bodies are `application/problem+json` `validation.failed` with no parser details; `Result` errors are `problem+json` while success stays `application/json`.
- **Mutation checks: 6 of 6 caught, every file restored and verified byte for byte, no timeouts:**
  - **unordered locking restored** (the handler's order): both deterministic tests and stress variants fail (6 failures);
  - replaced session ids removed from the audit (3);
  - the content-type filter removed (5);
  - parser exception messages re-enabled (3);
  - the API header middleware removed (7);
  - the frontend `headers()` removed (the frontend header test fails).
- **Verification:**
  - backend `dotnet build` 0 warnings, 0 errors; `dotnet test` **1,063 passed, 0 skipped** (442 unit + 621 integration; 1,035 before);
  - root `npm run check` passed (backend build, Prettier, `i18n:check` 277 keys, ESLint, typecheck);
  - frontend `test:unit` 115 passed; `test:e2e` **307 passed, 3 skipped** (the viewport-conditional ones), and the Next.js server output had no lines;
  - Markdown links 97 checked, 0 problems; `git diff --check` exit 0.
  - **Startup:** the API and Worker were not started as processes, because a Development start connects to the local database, which this step must not touch. Instead `ApiCompositionTests` and `WorkerCompositionTests` (DI graphs with scope and build validation, two environments) passed, and every HTTP integration test boots the full API host and pipeline, including the new middleware and filter, on a disposable container.
  - The local database was not queried or changed in this step: no snapshot query either, since it would have connected.
- **Accepted residual risks** (security-zone §14):
  - a session created by a sign-in completing during revoke-others survives;
  - per-instance rate limits;
  - no retry policy for database errors (a `500`, by design);
  - the OpenAPI error content type (until S1.8b);
  - the stub-only frontend verification (until S1.8b);
  - the synchronous Development email sender (an outbox is required before go-live).
- **Deferred:**
  - **with SZ-08 (S2):** 2FA and the full CSP, required before go-live;
  - **separate decisions:** session, token and audit retention and cleanup; distributed rate limiting; production cookie, HTTPS and trusted-proxy values;
  - **other milestones:** the Admin › Users frontend; account deletion; role changes; profile editing; manual unlocking; Dockerfiles, CI and Hangfire;
  - **content:** the native-speaker review of the Bangla texts.
- **S1.8b:** see "S1.8b: real-API verification" below.

#### S1.8b: real-API verification (completed 2026-11-11; S1 operationally closed)

Full handover: `docs/handover/` (`S1_FINAL_HANDOVER.md`, `CURRENT_PROJECT_STATE.md`, `NEXT_STEPS.md`, `SESSION_CONTINUATION_PROMPT.md`).

- **A1 (completed 2026-11-07, PASS with concerns; read-only on the working database):**
  - Target confirmed: container `learning-platform-postgres-1`, PostgreSQL 18.6, `learning_platform`, `127.0.0.1:5433`, volume `learning-platform_postgres-data` (not the Windows instance on 5432).
  - Baseline: 2 migrations (`Platform_AddLanguagesAndSettings`, `Identity_Initial`); roles 4, languages 2, settings 1, Data Protection keys 1; every other table 0 (users, sessions, audit rows 0).
  - Backup `D:\My Dream\backups\learning-platform\learning_platform-pre-S1.8b-20261107T022454Z.dump` (custom format, 33,373 bytes, SHA256 `799C0A7D8D5D1A1727710531BE84506F461C8D4197BCC9FA85E6C35627D0859D`); `pg_restore --list` OK; restored into a disposable PostgreSQL 18.6 container (no network, tmpfs) and compared: identical except 3 equivalent check-constraint texts; disposable container removed.
  - Migration SQL for review only: `D:\My Dream\backups\learning-platform\S1.8b-migration-Identity_Initial-to-Identity_SessionSecurityStamp.sql` (786 bytes, SHA256 `B9F9AE776B396C7AF9BFFACF37B8D955D7EA51B783B4A87335168EAF74D88FC0`). Not applied.
  - Working database byte-identical before and after (re-checked again at the handover).
- **A2 (2026-11-11, PASS):**
  - Docker was restarted with `npm run infra:up`, which recreated the PostgreSQL and Redis containers on the same named volumes; the data was byte-identical to the A1 baseline.
  - Read-only preflight: target `localhost:5433/learning_platform`, both A1 hashes unchanged, exactly one pending migration, 0 users and sessions, API and Worker stopped.
  - `dotnet ef database update 20261105062942_Identity_SessionSecurityStamp` (explicit target, from `backend/`): exit 0, no warnings.
  - Verified: 3 migrations; `identity.sessions.security_stamp_hash` is `bytea NOT NULL`; `ck_sessions_security_stamp_hash_length` exists; all other row counts unchanged; `dotnet ef migrations list` shows nothing pending; `has-pending-model-changes`: no changes.
- **Post-A2 backup (2026-11-11):** `D:\My Dream\backups\learning-platform\learning_platform-post-A2-pre-A3-20261111T140353Z.dump` (custom format, 33,564 bytes, SHA256 `0AA6783560ED4006C7BF70B9AF388539BB884958A7BC78BD7C082470D2850A15`); `pg_restore --list` OK (84 entries); it contains the A2 column, its constraint and all 3 history rows. The first attempt with the documented procedure failed without creating a file (procedure corrected in `docs/handover/DOCKER_AND_LOCAL_ENVIRONMENT.md` §10.1).
- **A3 (2026-11-11, PASS):** the owner ran `bootstrap-superadmin` in their own terminal (exit 0); the password was never shown to or handled by Claude (according to the recorded S1.8b work). Read-only verification: exactly 1 SuperAdmin, `Active`, email confirmed, lockout enabled, password hash present; exactly 1 `identity.superadmin_bootstrapped` audit row, with no secrets; 0 sessions and refresh tokens; 3 migrations.
- **A4 (2026-11-11):**
  - **First run: FAIL at T7.** `GET /api/v1/auth/csrf` returned `X-Frame-Options: SAMEORIGIN` instead of the approved `DENY`: ASP.NET Core Antiforgery adds its default header when it issues tokens, and `SecurityHeadersMiddleware` never overrides an existing header. `Content-Security-Policy: frame-ancestors 'none'` was present. The owner ended the run; the database was unchanged.
  - **Fix (approved, backend only):** `CsrfSetup` sets `AntiforgeryOptions.SuppressXFrameOptionsHeader = true`. New regression test `CsrfProtectionTests.CsrfEndpoint_CarriesEveryApprovedSecurityHeaderExactlyOnce`: it failed before the fix (`SAMEORIGIN`) and passes after it. The existing CSRF token and cookie test is unchanged and passes. Backend `dotnet build` 0 warnings, 0 errors; `dotnet test` **1,064 passed, 0 skipped** (442 unit + 622 integration).
  - **Re-run: PASS.** T1–T11 and O1–O3: startup log; health and system endpoints; localization (`bn`, `en`, `Content-Language`); CSRF token and `lp_csrf` cookie (no session cookies); `GET /me` `401 auth.unauthenticated` as `application/problem+json`; the 4 security headers exactly once on every response, including `/auth/csrf` with `DENY`; correlation ids; `test:e2e:api` **5 passed**; unknown route 404; `POST /auth/logout` without `Origin` 403 `auth.origin_invalid`; CORS preflight (allowed origin answered, foreign origin not). API log 0 warnings and errors; clean shutdown; database identical before and after.
  - **Observation:** the 60-second localization refresh issues `INSERT … ON CONFLICT (key) DO NOTHING` for the default-language setting. It writes nothing (row version and write counters unchanged).
- **A5 (2026-11-11, PASS with deviations):** the owner did every browser step (API and frontend dev server started and stopped by the owner; no Worker).
  - Passed: A1–A3 (panel URL redirects to the login page after one silent resume attempt; English and Bangla forms) and B1–B9 (one wrong password shows the generic message; sign-in lands on `/admin`; user menu; `/student` and `/marketing` redirect to `/admin`; Profile › Security with exactly one "This device" session and no end button; language saved as `bn` inside the panel; silent resume after deleting only `lp_at`; sign-out; `/admin` and Back after sign-out show the login page).
  - **Deviation 1:** an unplanned sign-in cycle by the owner before B1 (sign-in, one language save to `en`, Security page, sign-out), accepted as observations; B3–B6 were then re-checked.
  - **Deviation 2 (B7):** two legitimate refreshes instead of one: the in-page retry after a `401` and the reload resume. Rotation was correct and no replay was detected; the trigger of the second refresh is not confirmed.
  - **Limitation:** the teed API log did not capture the final "Application is shutting down" line; process exit, free ports and 0 warnings or errors were verified.
  - **End state:** 1 SuperAdmin (`Active`, 0 failed attempts, not locked out, preference `bn`); 2 sessions, both revoked (`logout`); 4 refresh tokens, all consumed; 0 account tokens; 6 audit rows (`identity.superadmin_bootstrapped` 1, `auth.sign_in` 2, `auth.sign_in_failed` 1, `auth.sign_out` 2), no `auth.lockout` or `auth.refresh_token_reused`, no secrets in audit data; 3 migrations.
  - Resolves the S1.8 residual risk "stub-only frontend verification": the signed-in flows are now verified against the real API.
- **A6 (completed 2026-11-11, PASS):**
  - **V1** read-only database and audit verification: **PASS** (identical to the A5 end state; audit-secret scan 0 hits).
  - **V2** `npm run api:types` contract-drift check: **PASS.** `frontend/src/lib/api/schema.ts` unchanged (no contract drift since S1.7a); one `GET /swagger/v1/swagger.json`; database unchanged. The API log captured a clean shutdown line ("Application is shutting down..."), which the A5 log had missed (see the A5 limitation above).
  - **Documentation review:** the status and handover documents were updated, reviewed by the owner and corrected (three outdated status rows; review findings R1–R6).
  - **V3** `npm run check`: **PASS, exit 0** (backend build 0 warnings, 0 errors; Prettier; `i18n:check` 7 namespaces, 277 keys, identical in `bn` and `en`; ESLint; typecheck).
  - **V4** frontend tests with the test-only stub API (the real API not running; database identical before and after): `test:unit` **115 passed**; `test:e2e` **307 passed, 3 skipped** (the known viewport-conditional tests), 0 failed.
  - **V6** documentation: **PASS.** 23 Markdown files, **138 relative links, 0 problems**; no inbound links to renamed headings; `git diff --check` **exit 0**; all changed files LF only.
  - **V7** final read-only snapshot: **PASS**, identical to A6 V1 and to the A5 end state. 3 migrations; 4 roles; 1 SuperAdmin (`Active`, email confirmed, 0 failed attempts, not locked out, preference `bn`); 2 sessions, both revoked (`logout`); 4 refresh tokens, all consumed; 0 account tokens; 6 audit rows (`identity.superadmin_bootstrapped` 1, `auth.sign_in` 2, `auth.sign_in_failed` 1, `auth.sign_out` 2; no `auth.lockout` or `auth.refresh_token_reused`; audit-secret scan 0 hits); write counters 941/114/0. PostgreSQL and Redis healthy; no API, Worker, frontend or test process; ports free; the three backups unchanged.
  - Backend tests (after the T7 fix): 442 unit + 622 integration = **1,064 passed**, 0 skipped.
- **S1 operationally closed (2026-11-11), approved by the owner** after A6 V1–V7 passed. This closes S1 (SZ-01, SZ-02, SZ-06) only; S2 and the later milestones have not started.
  - **Recorded A5 deviations and limitation:** (1) an additional unplanned sign-in cycle by the owner before B1; (2) two refreshes during B7, the trigger of the second not confirmed; (3) the A5 log did not capture the final shutdown line, although the processes had exited and the ports were free (A6 V2 later captured a clean shutdown line).
  - **Git at closure:** branch `main`, HEAD `ec84724c67ddd448d14aea0e17dcfb13a79a679b`, 1 commit ahead of the local `origin/main` (not pushed); 10 expected modified files (the T7 fix and the S1.8b/A6 documentation), none staged, none untracked. The T7 code and test changes are **uncommitted and unpushed**.
- **Correction (2026-11-07):** regenerating `schema.ts` with `npm run api:types` alone will **not** change the OpenAPI error content type, because `[Produces("application/json")]` stays on `ApiControllerBase`. Aligning it needs a separate approved change.
- **Open concerns:** `docs/handover/NEXT_STEPS.md` §2, notably the unpushed commit, the Worker's missing connection strings, the absence of account deletion and the OpenAPI error content type.

#### S1.7: frontend authentication (completed 2026-11-07, approved)

**Approved decisions (2026-11-06, from the S1.7 assessment):**

1. **Packages:** install `@tanstack/react-query`, `react-hook-form` and `@hookform/resolvers`.
2. **Idle sessions:** `proxy.ts` redirects panel requests without `lp_at` to the localized login page. The login page first tries a silent refresh and, if it succeeds, returns to the validated original panel path; otherwise it shows the form. This is needed because `lp_at` expires after 15 minutes while the session lasts 14 days, and `lp_rt` never reaches the Next.js server.
3. **Production topology:** one public host with `/api` reverse-proxied to ASP.NET Core, and host-only cookies with no parent `Domain`. Documentation only: `frontend-architecture.md` §5.1.
4. **Admin › Users is excluded from S1.7.**
5. **Security pages:** panel-specific routes built from shared components and logic.
6. **Signed-in frontend tests:** a dedicated local `node:http` stub API (test-only, never a production API, no new dependency), built in the relevant testing step.
7. **`AuthUnavailableNotice`** is deleted once the forms replace it.

- **S1.7a (completed 2026-11-06, approved):** frontend authentication foundation. No pages or flows; no backend change.
  - **Dependencies:** `@tanstack/react-query` 5.104.5, `react-hook-form` 7.90.0, `@hookform/resolvers` 5.9.2 (with `@tanstack/query-core` and `@standard-schema/utils`).
    - These are the newest releases at least two weeks old; the latest ones were a day old.
    - Otherwise the lockfile only re-hoisted existing `ajv`/`json-schema-traverse` versions.
    - The 13 `npm audit` findings are all in pre-existing development tooling (`shadcn`, `eslint-config-next`); none is in the new packages.
  - **`schema.ts` regenerated** with `npm run api:types` (all auth, `/me`, users and invitations paths). The Development API was started only for that and served exactly one request, `GET /swagger/v1/swagger.json`. The local database's row counts, migrations and write counters were identical before and after.
  - **New:**
    - `src/lib/auth/`: `constants.ts`, `csrf.ts` (in-memory token store), `refresh.ts` (Web Locks coordinator with in-tab fallback, bounded `409` retries), `browser-auth.ts` (request policy: CSRF header, one retry on `auth.csrf_invalid`, one refresh on `401` outside `/api/v1/auth/`), `forwarded-cookie.ts`.
    - `src/lib/query-client.ts`.
    - `src/services/auth.ts`, `src/services/me.ts`.
    - `playwright.unit.config.ts` and `tests/unit/` (with `support/fake-api.ts`).
  - **Modified:**
    - `src/lib/api/client.ts`: request policy; at most two sends per request; the browser `apiClient` with `browserAuth`.
    - `src/lib/api/server.ts`: new read-only `authenticatedServerApiClient`, forwarding only a well-formed `lp_at`, always `no-store`.
    - `src/app/[locale]/providers.tsx`: `QueryClientProvider`.
    - `package.json` (dependencies and the `test:unit` script), `package-lock.json`, `src/lib/api/schema.ts` (generated).
    - Docs: `frontend/README.md`, `docs/architecture/frontend-architecture.md` (§2, §4, §5, new §5.1).
  - **Tests:**
    - New `npm run test:unit`: **53 passed**. These are Node logic tests on the Playwright runner, against an in-memory fake `fetch`; no new dependency.
    - The fake API fails a test with `RunawayRequestError` after 50 requests, so an unbounded retry fails at once.
    - **Mutation checks: 12/12 caught:** unbounded retry, refresh for auth endpoints, missing CSRF header, no `csrf_invalid` retry, token kept after a caller change, stale token stored after `clear()`, no in-tab refresh sharing, `409` not retried, lock fallback sending a second refresh, refresh without the lock, unvalidated forwarded cookie, retried 4xx queries.
    - The first mutation run hung on the unbounded-retry mutation: a microtask loop that Playwright's test timeout cannot interrupt. That led to the fail-fast guard. Every mutated file was restored and verified byte for byte.
  - **Verification:**
    - root `npm run check` passed (backend build 0 warnings, Prettier, `i18n:check`, ESLint, typecheck);
    - `test:e2e` 120 passed, 3 skipped (viewport-conditional by design), so the F4 localization behavior is unchanged;
    - `test:e2e:api` 5 passed against a locally started API (anonymous reads only; database identical before and after);
    - Markdown links and anchors checked; `git diff --check` clean.
  - **Limitations:**
    - Both resolved in S1.7b: `authenticatedServerApiClient` is used by the panel guards, and a `401` after the refresh leads to the login page.
- **S1.7b (completed 2026-11-06, approved):** sign-in, silent session resume, panel guards, user menu and sign-out. Frontend only; no backend change, no new dependency. Behavior: `docs/architecture/frontend-architecture.md` §5.2.
  - **Login** (`features/auth/components/login-form.tsx`, page `(auth)/login`):
    - React Hook Form + Zod with localized messages (`auth.validation`); the email format check runs in the browser only.
    - One generic message for every `auth.invalid_credentials`; own messages for `429`, CSRF/Origin and transport failures; the password is cleared after a failure.
    - On success: the query cache is replaced and `["me"]` seeded, then a full page load of the landing path in `effectiveLanguage`. The remember-me checkbox is removed.
  - **Silent resume:** with a valid panel `returnTo` and without `resume=0`, one coordinated refresh per page load, then `GET /me` and back to the validated path; otherwise the form.
    - **Loop prevention:** the one-time `lp_resumed=1` marker. Without the cookie, the proxy shows the form with `resume=0`; with it, the proxy removes the marker. A failed refresh never redirects.
  - **Return paths** (`lib/auth/return-to.ts`): same-origin panel paths only, normalized, at most 2,048 characters, no backslash, control character or scheme. A path in another role's panel falls back to the role's home.
  - **Proxy:** a role panel without `lp_at` gets `307` to `/{locale}/login?returnTo=…` (a hint only; `/dev` is not affected; F4 language and cookie rules kept). Panel rewrites carry the path for the server guard in `x-lp-return-to`, which the proxy always overwrites.
  - **Panel guards** (`lib/auth/session.server.ts`): `requirePanel(area)` in the three panel layouts.
    - `getCurrentUser()` reads `GET /me` (only `lp_at` forwarded, `no-store`, React `cache` per request).
    - `401` → login with `resume=0`; another role → that role's panel home; other failures → the error boundary.
    - The layouts render per request inside `[locale]/loading.tsx` (the build shows them as partial prerenders; responses are `private, no-store`). Cache Components stays enabled.
  - **User menu** (`features/auth/components/user-menu.tsx`, every panel top bar): name, email (both `translate="no"`) and role label.
    - **Sign-out:** `POST /auth/logout`, cache cleared, `/{locale}/login`. A failure says the user is still signed in and offers a retry.
    - **Back/forward cache:** a panel restored from it reloads.
  - **Session ended while open:** a query or mutation ending in `401` (after the refresh) in a panel goes to the login page with `resume=0` (`lib/auth/session-ended.ts`, wired into the query client); a failed sign-in never does.
  - **Language:** `effectiveLanguage` applies after sign-in. In panels, the switcher saves the choice with `PUT /me/language` before navigating (best effort).
  - **`/register`** is an invitation-only information page, linked from the login page only. The header, footer, mobile menu and home page CTAs no longer link to sign-up; their buttons lead to sign-in. `AuthUnavailableNotice` is kept, because the forgot/reset pages (S1.7c) still use it; its messages too.
  - **Messages** (bn/en): `auth.validation`, `auth.errors`, `auth.userMenu`, `auth.roles` and new `auth.login`/`auth.register` texts. Removed: `rememberMe`, `newHere`, `createAccount`, `fields.fullName`, the old register form texts, `navigation.auth.register`. The home CTA text now mentions invitation-only accounts. **The Bangla texts are drafts awaiting native-speaker review.**
  - **Tests infrastructure (decision 6):** a test-only `node:http` stub API (`tests/e2e/support/stub-api.mjs` with helpers in `support/stub.ts`).
    - Refuses to start without `LP_STUB_API=test-only`; loopback only; never imported by application code.
    - Mirrors cookies, Origin and caller-bound CSRF; logs every request, including the Next.js server's own `GET /me`.
    - `test:e2e` starts it and builds the app against it. The real-API suite moved to `playwright.api.config.ts` (`test:e2e:api`). Port `STUB_API_PORT` (default 15480).
  - **Files:**
    - New: `src/lib/auth/{return-to,session.server,session-ended}.ts`, `src/features/auth/{components/login-form,components/user-menu}.tsx`, `src/features/auth/{queries,schemas/login,lib/auth-error-message}.ts`, `playwright.api.config.ts`, `tests/e2e/auth.spec.ts`, `tests/e2e/support/{stub-api.mjs,stub.ts}`, `tests/unit/{return-to,auth-flow}.spec.ts`.
    - Modified: `src/proxy.ts`, `src/lib/auth/roles.ts`, `src/lib/query-client.ts`, `src/app/[locale]/providers.tsx`, the login, register and home pages, the three panel layouts, `panel-shell.tsx`, `panel-topbar.tsx`, `language-switcher.tsx`, `public-header.tsx`, `public-mobile-nav.tsx`, `config/navigation.ts`, `messages/{bn,en}/{auth,navigation,public}.json`, `playwright.config.ts`, `package.json` (scripts only), `scripts/ports.mjs`, the existing e2e specs (smoke, i18n, i18n-content, proxy: panels now sign in through the stub), `frontend/README.md`, `docs/architecture/frontend-architecture.md` (§2, §5, new §5.2), `docs/modules/security-zone.md` (status, §12).
    - Deleted: none.
  - **Tests:**
    - `npm run test:unit` **92 passed** (39 new: return paths, landing, login schema, error messages, session-ended wiring).
    - `npm run test:e2e` **202 passed, 3 skipped** (new `auth.spec.ts`: 35 tests per viewport; new proxy session-redirect tests; the existing panel tests sign in through the stub).
    - The 3 skips are by design: the public mobile-drawer test only runs on the mobile project (×2 languages), and the internal-links test only on desktop.
  - **First full e2e run: 187 passed, 15 failed, 3 skipped.** The 15 are unique test failures (no retries: retries run only in CI, and the log has none), all in the new `auth.spec.ts`, all test faults (no application change was needed):
    - **8:** `getByRole("alert")` also matched Next.js's route announcer (`#__next-route-announcer__`). Affected: "one generic message…" and "a network failure…", each in bn/en on desktop and mobile. Fix: the tests use the alert component's own locator.
    - **4:** the "no sign-up links" check matched the language switcher's own link to the other language's `/register`. Affected: the registration test in bn/en on desktop and mobile. Fix: switcher links (`hreflang`) are excluded.
    - **2:** the bn sign-out test (desktop and mobile) treated the browser's "Failed to load resource: 401" from the expected single silent-refresh attempt after signing out (no refresh cookie left) as an error. The en variant passed in that run only because the request finished after its assertion. Fix: resource failures are allowed in that test.
    - **1:** the mobile "no cached user data" test read the trigger's visible text, which on small screens is only the hidden label. Fix: it reads the name element.
    - 8 + 4 + 2 + 1 = 15. (An earlier report gave the first group as 12 and listed a fifth item; both were mistakes. The fifth item, a fragile clock-based e2e test of "session ended while the page is open", had already been replaced by deterministic unit tests before that run, so it never failed.)
  - **Additional hardening found while testing:** the back/forward-cache reload in the user menu.
  - **Mutation checks: 6 of 7 caught, every file restored and verified byte for byte, no timeouts:**
    - **caught (unit):** landing ignores the role; a failed sign-in treated as an ended session;
    - **caught (e2e, desktop and proxy projects):** proxy without the session redirect (11 failures); proxy ignoring the resume marker, i.e. a loop (2); panel guard without the role check (4); server forwarding every cookie (1).
    - **Missed:** removing only the `//` prefix check from `validateReturnTo`, an equivalent mutant: the same-origin check rejects every protocol-relative input on its own. Removing both guards together is caught ("rejects protocol-relative"). Both layers are kept as defense in depth.
  - **Verification:**
    - root `npm run check` passed (backend build 0 warnings, Prettier, `i18n:check`, ESLint, typecheck); `test:unit` 92 passed; `test:e2e` 202 passed, 3 skipped;
    - `test:e2e:api` not run: the real API was not running, and per the S1.7b instructions it was not started;
    - Markdown links and anchors checked (95, 0 problems);
    - `git diff --check`: exit code 0, no whitespace errors. It prints one notice, not an error: "in the working copy of `backend/src/LearningPlatform.Infrastructure/Persistence/Migrations/AppDbContextModelSnapshot.cs`, CRLF will be replaced by LF the next time Git touches it". That earlier S1 backend file has CRLF line endings in the working copy, all 803 lines, while `.gitattributes` sets `* text=auto eol=lf`, so Git will normalize it to LF when it is staged. Not touched in S1.7b;
    - local database row counts, migrations and write counters identical to the S1.7a baseline.
  - **Limitations:**
    - The real-API signed-in flow is untested (blocker below).
    - The language preference save is best effort.
    - After signing out, opening a panel makes one (failing) silent refresh request.
    - The back/forward-cache reload itself was not observed: browsers may not keep `no-store` panel pages in that cache at all, and the test only proves that "Back" after sign-out lands on the login page.
    - The stub API mirrors the contract but is not the API: S1.8 or the real-API run must confirm.
- **S1.7c (completed 2026-11-06, approved):** forgot password, password reset and invitation acceptance on the existing S1.4 endpoints. Frontend only; no backend change, no new dependency. Behavior: `docs/architecture/frontend-architecture.md` §5.3.
  - **Routes:** `/{locale}/forgot-password` (functional), `/{locale}/reset-password` (functional), new `/{locale}/accept-invitation` (`noindex`, like the reset page). `/register` stays invitation-only.
  - **Endpoints and contracts, as verified in the API code:**
    - `POST /auth/forgot-password {email}`: `202` for every address.
    - `POST /auth/reset-password {token, newPassword}`: `204`; every session is revoked and the cookies are cleared.
    - `POST /auth/accept-invitation {token, password}`: `204`, no session.
    - Failures: `400 auth.token_invalid` (never distinguished); `400 validation.failed` with the token kept usable; `403` CSRF/Origin; `429`; `503 auth.email_unavailable` (forgot-password).
  - **Forgot password:** one identical confirmation for every accepted request; never says whether an account exists. Own messages for `503`, `429`, CSRF and network failures.
  - **Reset and invitation:** one shared form (new password and confirmation; 10–512 characters, never trimmed; API field errors shown on the field).
    - `auth.token_invalid` shows "this link can't be used" (the reset page offers a new link).
    - Success clears the query cache and offers **Log in**; nothing signs the user in.
  - **Token handling** (`features/auth/lib/fragment-token.ts`):
    - Read once from `#token=` after mounting; only base64url of at most 128 characters is accepted.
    - Any fragment is removed from the address bar at once (`history.replaceState`).
    - The token is kept in a React ref only: never rendered, stored, logged or put in a query string; sent only in the POST body.
    - Another link opened in the same tab (a fragment-only navigation, `hashchange`) is read too and starts the form over. Found by the tests: first the page ignored such a link.
    - A reload after the cleanup shows "open the link from your email again", by design.
  - **Accessibility:** results receive focus (`role="status"`/`role="alert"`); a running request blocks further submits.
  - **Deleted:** `AuthUnavailableNotice` (decision 7: no references left) and its two messages.
  - **Messages** (bn/en): `auth.shared` (link check, password hint, log in), new `auth.validation` and `auth.errors` keys, the forgot/reset texts, and a new `auth.acceptInvitation` section. **The Bangla texts are drafts awaiting native-speaker review.**
  - **Stub API (test-only) extended:**
    - forgot, reset and accept endpoints with the API's semantics (`202` for any address; `auth.token_invalid` for unknown, expired, used, superseded or wrong-purpose tokens; policy field errors keeping the token; reset revokes sessions and clears cookies; acceptance creates no session);
    - invited users who cannot sign in before accepting;
    - control endpoints to issue tokens (what the API would email) and to count the reset emails.
  - **Files:**
    - New: `src/app/[locale]/(auth)/accept-invitation/page.tsx`; `src/features/auth/components/{forgot-password-form,token-password-form}.tsx`; `src/features/auth/lib/fragment-token.ts`; `src/features/auth/schemas/password.ts`; `tests/e2e/auth-recovery.spec.ts`; `tests/unit/account-tokens.spec.ts`.
    - Modified: the forgot-password and reset-password pages; `features/auth/lib/auth-error-message.ts`; `messages/{bn,en}/auth.json`; `tests/e2e/support/{stub-api.mjs,stub.ts}`; the smoke, i18n and i18n-content specs (the old notice is gone; the accept-invitation page is included); `frontend/README.md`; `docs/architecture/frontend-architecture.md` (§5, new §5.3); `docs/modules/security-zone.md` (status, §5.8 frontend note, §12).
    - Deleted: `src/features/auth/components/auth-unavailable-notice.tsx`.
  - **Tests:**
    - `npm run test:unit` **108 passed** (16 new: fragment parsing, forgot and new-password schemas, the `503` message).
    - `npm run test:e2e` **260 passed, 3 skipped** (new `auth-recovery.spec.ts`: 27 tests per viewport). The 3 skips are by design: the public mobile-drawer test only runs on the mobile project (×2 languages), the internal-links test only on desktop.
    - The stub tests check the frontend against the documented contract; they are not backend integration tests.
  - **E2E runs:**
    - **First run:** 252 passed, 8 failed (4 tests on 2 viewports).
      - 2 were a real defect, now fixed: the second link opened in the same tab was ignored (`hashchange`).
      - The others were test faults: a Bangla "too short" check also matched the field hint; a helper used the English labels on a Bangla page.
    - **A later full run under heavy machine load** (9.8 minutes instead of about 4): 256 passed, 4 failed. All 4 were S1.7b tests timing out while the panel still showed its loading state.
    - **Re-run of the whole suite with the machine otherwise idle:** 260 passed, 3 skipped, 4.2 minutes, no failures.
  - **Mutation checks: 5 of 5 caught, every file restored and verified byte for byte, no timeouts:**
    - token pattern accepting any characters (unit, 5 failures);
    - fragment not removed from the address bar (e2e, 12);
    - `auth.token_invalid` not shown as an unusable link (e2e, 1);
    - a second link in the same tab ignored (e2e, 2);
    - confirmation not compared (unit, 1).
  - **Verification:**
    - root `npm run check` passed (backend build 0 warnings, 0 errors; Prettier; `i18n:check` 224 keys identical in bn and en; ESLint; typecheck);
    - `test:e2e:api` not run: the real API was not running, and it was not started;
    - Markdown links and anchors: 96 checked, 0 problems;
    - `git diff --check`: exit code 0 (the known line-ending notice for `AppDbContextModelSnapshot.cs` only);
    - local database row counts, migrations and write counters identical to the S1.7a baseline.
  - **Resolved finding, pre-existing since S1.7b (fix applied 2026-11-06 and approved; it changes shared S1.7b code):**
    - **Symptom:** the e2e server logged `Error: Route "/[locale]/student|admin|marketing": Next.js encountered the unstable value crypto.randomUUID() while prerendering` (150 times in a clean run). It had not been noticed in S1.7b because only the test summaries were checked.
    - **Cause:** Next's runtime prerender for prefetches (Cache Components with `partialPrefetching`) runs the panel layouts with request data available. `cookies()` resolved, so the API client went on to create the request's correlation id (`crypto.randomUUID()`) during the prerender.
    - **Fix (`src/lib/api/server.ts`, the only change):** `authenticatedServerApiClient.get` now starts with `await connection()` (`next/server`, supported in the installed Next.js 16.4.4). During any prerender it never resolves, so no per-user read, cookie access or per-request value happens there; at request time it resolves immediately. Its only caller is `getCurrentUser()` (`requirePanel` in the three panel layouts). Authentication, `no-store`, cookie forwarding and caching are unchanged; nothing is suppressed.
    - **Verification after the fix:**
      - production build exit 0, no warnings or errors in its output, panels still partial prerenders;
      - root `npm run check` passed (backend 0 warnings, 0 errors; Prettier; `i18n:check` 224 keys; ESLint; typecheck); `npm run test:unit` 108 passed;
      - `npm run test:e2e` on an otherwise idle machine: **260 passed, 3 skipped**, 3.5 minutes. The Next.js server output (stderr, shown by Playwright as `[WebServer]`, the same capture that had shown the 150 errors) contained **no lines at all**: 0 prerender errors;
      - the tests for a per-request server `GET /me` forwarding only `lp_at`, no shared data between two users, `private`/`no-store` panel responses, sign-in landing per role, silent resume and its loop prevention, role-mismatch redirects, sign-out (and its failure), forgot password, reset password and invitation acceptance all passed on both viewports.
  - **Limitations:**
    - Real-API flows are untested (the S1.3c migration blocker below; there is also no real email delivery in the local setup).
    - A reload or a language switch on the reset/invitation page loses the token by design (the user reopens the link).
    - The token is in memory for the page's lifetime until it is used or rejected.
- **S1.7d (completed 2026-11-07, approved):** Profile › Security on the S1.6 APIs. Frontend only; no backend change, no new dependency. Behavior: `docs/architecture/frontend-architecture.md` §5.4.
  - **Approved decisions (2026-11-07):**
    1. Routes `/{panel}/security` for Student, Admin and Marketing.
    2. A Security link in each panel's navigation and in the user menu.
    3. The current session gets a "This device" badge and no end button (users log out instead).
    4. A read-only account summary (name, email, role, language).
    5. The raw user agent as escaped text, clipped, with the full value one click away; no parser, no dependency.
  - **Pages:** `/student/security`, `/admin/security`, `/marketing/security`.
    - The existing panel guard applies; the page reuses the layout's `GET /me` (React `cache`).
    - Breadcrumbs and `aria-current` follow from the new navigation item.
  - **Account summary** (server-rendered, the caller's own data in a `private, no-store` page): name and email (`translate="no"`), role label, interface language ("(platform default)" when no preference is stored).
  - **Sessions** (`GET /me/sessions`, fetched in the browser only, query key `["me", "sessions"]`):
    - **Privacy:** IP addresses and user agents are never in server-rendered HTML, URLs, logs or shared caches; they are rendered as React text (escaped) and marked `translate="no"`.
    - **Labels:** "Last sign-in or refresh" for `lastSeenAt` (never "last active"); "Expires unless used" for `expiresAt`.
    - **Ending one or all others:** confirmed with an AlertDialog, then the list reloads. `404 auth.session_not_found` gives the "had already ended" notice. The ended count uses ICU plurals in bn and en.
    - **Session ended meanwhile:** a `401` leads to the login page (S1.7b handling).
  - **Change password** (`PUT /me/password`): current password, then the new one with its confirmation (10–512, never trimmed, no "must differ" rule).
    - **Success:** invalidates `["me"]`, which also refreshes `["me", "sessions"]`. The replacement cookies and a new CSRF token are used from then on.
    - **Errors:** `auth.password_incorrect` on the current-password field (generic, the field cleared); API policy errors on the new-password field; `429`, CSRF and network failures with the shared messages.
  - **Localization finding (24-hour clock approved 2026-11-07 for both languages):** the shared named `time` format (unused until S1.7d) printed "11:24 PM" on Bangla pages, because CLDR's Bangla day periods are the Latin "AM"/"PM", and the leftover check flagged it.
    - **Changed:** `src/i18n/formats.ts` `time` now uses the 24-hour clock (`hourCycle: "h23"`, "23:24"), digits only in both languages. Recorded in `docs/architecture/localization.md`.
    - **Alternative:** keep the 12-hour clock and allow "AM"/"PM" on Bangla pages.
  - **Messages** (bn/en): new `account` namespace (registered in `i18n/request.ts` and the e2e catalogs), `navigation.panels.security`, `auth.validation.currentPasswordRequired`, `auth.errors.passwordIncorrect`. **The Bangla texts are drafts awaiting native-speaker review.**
  - **Stub API (test-only) extended to the S1.6 contract:**
    - sessions record the sign-in's IP address and user agent, `createdAt`, `lastSeenAt`/`expiresAt` (moved by refresh);
    - `GET /me/sessions` (active only, most recent first, `isCurrent`);
    - `DELETE /me/sessions/{id}`: own active sessions only, every other case the same `404 auth.session_not_found`; ending the current one clears the cookies;
    - `POST /me/sessions/revoke-others` (count; the current session stays);
    - `PUT /me/password`: current password verified (`auth.password_incorrect`), the policy applied, every session ended, a replacement session issued with new cookies;
    - authorization before the CSRF check, refresh tokens consumed on revocation.
  - **Files:**
    - New: `src/app/[locale]/{student,admin,marketing}/security/page.tsx`; `src/features/account/{queries,schemas}.ts`; `src/features/account/components/{security-page,account-summary,sessions-list,change-password-form}.tsx`; `messages/{bn,en}/account.json`; `tests/e2e/account-security.spec.ts`; `tests/unit/{change-password,time-format}.spec.ts`.
    - Modified: `src/config/navigation.ts`, `src/features/auth/components/user-menu.tsx` (Security link), `src/components/layouts/panel-topbar.tsx`, `src/i18n/request.ts`, `src/i18n/formats.ts` (24-hour `time`); `messages/{bn,en}/{auth,navigation}.json`; `tests/e2e/support/{stub-api.mjs,stub.ts,i18n.ts}`; `tests/e2e/{i18n-content,smoke}.spec.ts` (the Security pages added to the leftover, 390 px, title and internal-link checks; the leftover test marked slow because it walks every page); `frontend/README.md`; `docs/architecture/frontend-architecture.md` (§5, new §5.4); `docs/architecture/localization.md`; `docs/modules/security-zone.md` (status, §5.10 note, §12).
    - Deleted: none.
  - **Tests:**
    - `npm run test:unit` **115 passed** (7 new: the change-password schema, the query-key relation, the 24-hour time format).
    - `npm run test:e2e` **306 passed, 3 skipped**: `account-security.spec.ts` with 23 tests per viewport, plus the Security pages in the shared checks. The 3 skips are by design: the public mobile-drawer test only on mobile (×2), the internal-links test only on desktop.
    - The final run took 9.2 minutes on a loaded machine. The Next.js server output (`[WebServer]`) had **no lines at all**.
    - The stub tests check the frontend against the documented contract; they are not backend integration tests.
  - **E2E runs before the final one:**
    - **First full run:** 304 passed, 2 failed: the leftover check found "PM" on the Bangla Security pages, the localization finding above.
    - **Then** two test timeouts appeared under load, at 30 s:
      - the leftover test now walks more pages (34.5 s when run alone) → `test.slow()`;
      - tests that use a second browser context took 20–25 s on mobile → `test.slow()` in the shared helper;
      - one test's full-page navigation to the login page (after a 401 and a failed refresh) needed more than 5 s → a 15 s wait for that assertion.
    - No application change was needed for the timeouts.
  - **Mutation checks: 6 of 6 caught, every file restored and verified byte for byte, no timeouts:**
    - an end button on the current session (2 failures);
    - an already-ended session reported as an error (1);
    - no refresh after a password change (1);
    - ending without a confirmation (7);
    - the user agent rendered as HTML (1);
    - the current password not required (unit, 1).
  - **Verification:**
    - root `npm run check` passed (backend build 0 warnings, 0 errors; Prettier; `i18n:check` 7 namespaces, 277 keys identical in bn and en; ESLint; typecheck);
    - `test:e2e:api` not run (the real API is not running and was not started);
    - Markdown links and anchors checked; `git diff --check` exit 0;
    - local database identical to the recorded baseline.
  - **Limitations:**
    - Real-API flows are untested (the S1.3c migration blocker below).
    - Session times show in the browser's time zone.
    - The IP address and user agent are those of the sign-in, as the API records them.
    - Bangla texts are drafts.
- **S1.7e/S1.7f (folded in, no separate steps):** the signed-in end-to-end tests on the test-only stub (planned for S1.7e) were built step by step in S1.7b–S1.7d, and each step carried its own documentation and final verification (planned for S1.7f). **S1.7 was declared complete on approval of S1.7d (2026-11-07). Admin › Users is excluded from S1.7** and remains scheduled separately.
- **Blocker for real signed-in API testing:** the local database lacks the S1.3c migration (`Identity_SessionSecurityStamp`). Signed-in testing against the real API stays blocked until a verified backup, applying the migration and the SuperAdmin bootstrap are separately approved. Until then, signed-in flows are tested against the stub API only.

#### S1.6: sessions and account security (completed 2026-11-06, approved)

Design and behavior as implemented: `docs/modules/security-zone.md` §5.10. Backend only (the Profile › Security pages are S1.7). No migration and no new package; nothing was run against the local database.

- **S1.6a (approved):** `GET /api/v1/me/sessions` (active sessions only, most recently seen first; `id`, `createdAt`, `lastSeenAt`, `expiresAt`, `ipAddress`, `userAgent`, `isCurrent`), `DELETE /api/v1/me/sessions/{id}` (own sessions only, ownership checked under the session lock; `404 auth.session_not_found` otherwise; the current one signs out and clears the cookies), `POST /api/v1/me/sessions/revoke-others` (`200 {revokedSessions}`). Reason `revoked_by_user`; audit `auth.session_revoked`, `auth.other_sessions_revoked`.
- **S1.6b (approved):** `POST /api/v1/users/{id}/sessions/revoke` (`sessions.manage`, SuperAdmin only; the S1.5 target rules through the shared `ManagedAccountGuard`; `200 {revokedSessions}`). Reason `revoked_by_admin`; audit `identity.user_sessions_revoked`. Status, stamp and account tokens untouched. The self-change error text was generalized ("You cannot do this to your own account.") for both endpoints.
- **S1.6c (approved):** `PUT /api/v1/me/password` (`204` with replacement cookies). Identity verifies the current password (`400 auth.password_incorrect`, generic; failures count toward the lockout; `auth.lockout` with source `failed_password_changes`), the policy applies, 5 attempts per user per 15 minutes (`RateLimiting:PasswordChange`). One transaction: new hash and stamp, password-reset links superseded (invitation and verification links kept), every session revoked (`password_changed`), a replacement session and refresh token, audit `auth.password_changed`. A session or account ended meanwhile is `401 auth.session_invalid` with the cookies cleared.
- **S1.6d (done 2026-11-06, awaiting final review):** documentation (`security-zone.md` §5.10 and status, §9 list, §10, §12, cleanup note; `docs/api/README.md`; `backend/README.md`; `backend-architecture.md`; `system-overview.md`; `module-roadmap.md` status). Review fix: the password change locked the current session before the user's other sessions, which deadlocked with a concurrent revoke-others from another session (reproduced: a 500 on every run); it now locks the user's active sessions in database id order like every bulk revocation, with a regression test.
- **Verification (S1.6d):** backend `dotnet test` **1,035 passed, 0 skipped** (442 unit + 593 integration, including the log-exposure and concurrency tests); `dotnet build` 0 warnings; `npm run check` passed; frontend `test:e2e` 120 passed, 3 skipped (viewport-conditional by design); `test:e2e:api` 5 passed against a locally started API (anonymous reads only; the first of four runs failed and its output was not captured, the next three passed); API and Worker start in Development without warnings; Markdown links and anchors: 93 checked, 0 broken; `git diff --check` clean.
- **Deferred / limitations:** cleanup of expired and revoked sessions and consumed refresh tokens (no job, no retention rule; with the pending retention decision); per-instance rate limits; an administrator view of another user's sessions (not documented); the frontend (S1.7). Resolved in S1.8: sign-in and logout revoked two presented sessions in arbitrary order (rare: only when the access and refresh cookies name different sessions), which could deadlock with a concurrent multi-session operation; both now lock in the database's id order (`RevokeManyAsync`).

#### S1.5: user management (completed 2026-11-06)

Design and behavior as implemented: `docs/modules/security-zone.md` §5.9. Backend only (the Admin › Users pages are S1.7). No migration and no new package; nothing was run against the local database.

- **S1.5a (approved):** `GET /api/v1/users` (paged; filters `role`, `status`, `invitationPending`; `search` on email and name, case-insensitive, wildcards literal, at most 100 characters; sort whitelist `createdAt`, `fullName`, `email`, `lastLoginAt`, default `-createdAt`; deleted accounts excluded) and `GET /api/v1/users/{id}` (`404 identity.user.not_found`). `users.read`, SuperAdmin only; other callers see nothing. `IUserReadQueries` (no-tracking EF Core projections; no secret column is read). Approved logging hardening: `Microsoft.AspNetCore.Hosting.Diagnostics` pinned to `Warning` in the API's `appsettings.json`, so search terms in query strings never reach the logs.
- **S1.5b (approved):** `POST /api/v1/users/{id}/status` (`users.manage-status`; reason 1–500 characters for non-active statuses, cleared for `Active`; optional future `suspendedUntil` only for `Suspended`). Self-change and SuperAdmin targets `422` (`identity.user.self_change_forbidden`, `identity.user.last_superadmin`, new `identity.user.superadmin_protected`); blocking or unblocking by a non-SuperAdmin `403 identity.user.unblock_forbidden`. One transaction, user row first: status, every outstanding account token superseded and every session and refresh-token family revoked (`account_status_changed`) for any non-active result, audit `identity.user_status_changed`. The security stamp is not renewed; reactivation restores nothing; an expired suspension allows access while the status stays `Suspended`.
- **S1.5c (done 2026-11-06, awaiting final review):** documentation (`security-zone.md` §5.9 and §3.2/§5.8/§9/§10/§12, `docs/api/README.md`, `backend/README.md`, `backend-architecture.md`, `system-overview.md`) and `.env.example` corrected (`Jwt__Issuer=LearningPlatform.API`, `Jwt__Audience=LearningPlatform`, `Auth__RefreshTokenDays`, `Auth__Refresh__ReuseGraceSeconds`, Auth cookie and Data Protection variables, an explicit signing-key requirement).
- **Verification (S1.5c):** backend `dotnet test` **964 passed, 0 skipped** (405 unit + 559 integration, including the log-exposure and concurrency tests); `dotnet build` 0 warnings; `npm run check` passed; API and Worker start in Development with no warnings (anonymous checks only); the query-string logging probe finds no search term; Markdown links and anchors: 91 checked, 0 broken; `git diff --check` clean; no secret value in any changed file.
- **Deferred:** account deletion (a separately approved milestone; it must supersede tokens and revoke sessions like a status change), role changes (S2), profile editing, manual unlocking, scope rules for non-SuperAdmin readers (S2–S4), ICU collation and trigram search indexes, the Admin › Users frontend (S1.7; the generated API types are regenerated there).

#### S1.4c–S1.4f: account tokens, email, password reset, invitations (completed 2026-11-06)

Design and behavior as implemented: `docs/modules/security-zone.md` §5.8. No migration (the S1.1 `identity.account_tokens` table is used as is); nothing was applied to or run against the local database.

- **S1.4c (approved):** hashed, purpose-bound, single-use account tokens with supersede and atomic consumption; `ITransactionRunner.ExecuteWithOutcomeAsync` (explicit commit/rollback); `IEmailSender` (`Disabled` default, `Development` log-only sender, startup checks), bilingual templates, `Frontend:BaseUrl` links with the token in the fragment; account rate-limit configuration. Review fixes: shared commit/rollback-faithful unit-test transaction fake; email rate-limit keys normalized at the limiter.
- **S1.4d (approved):** `POST /auth/forgot-password` (always `202`), `POST /auth/reset-password` (sessions revoked, lockout cleared, cookies cleared; rejected password rolls back; ineligible account consumes the token with `auth.password_reset_failed`). Found and fixed: a lock-order deadlock between consuming and issuing tokens for one user; singleton limiters depending on a scoped service (the API did not start in Development; guarded by `ApiCompositionTests`).
- **S1.4e (approved, including the resend `202` correction):** `POST /users/invitations` (SuperAdmin → AcademicAdmin only; role derived from the type; account created through Identity without a password; 7-day token; email after the commit; `201` without the token; `409` for a used address, concurrent invitations serialized per address), `POST /users/{id}/invitations/resend` (pending invitations the caller may manage; supersedes earlier links; `404` otherwise; 3 per invitation per hour), `POST /auth/accept-invitation` (sets the password, confirms the email, keeps the role; `204`, no session; rejected password rolls back; an account that can no longer accept consumes the token with `identity.invitation_accept_failed`). Audit: `identity.invitation_created`, `_resent`, `_accepted`, `_accept_failed`.
- **S1.4f (done 2026-11-06, awaiting final review):** security review of S1.4c–S1.4e against S1-00 and S1.4b (token handling, purpose separation, supersede, expiry, replay, concurrency, rollback, eligibility, delivery failures, limiter keys, authorization, CSRF/Origin, generic answers, logs/audit/exceptions/responses): no new defect found, no code changed. Documentation completed: `docs/modules/security-zone.md` §5.4/§5.5/§8 and §5.8 (final response codes, Development vs production configuration, shared API/Worker configuration, sensitive data, known limitations), `docs/api/README.md` (error codes, request and response bodies), `backend/README.md` (go-live requirement), `docs/architecture/backend-architecture.md` (interfaces, `ITransactionRunner`, templates, email outbox), `docs/architecture/system-overview.md` (invitations, settings, startup checks), `.env.example` (the S1.4 settings).
- **Final endpoint codes:** `POST /auth/forgot-password` `202`; `POST /auth/reset-password` `204`; `POST /auth/accept-invitation` `204`; `POST /users/invitations` `201`; `POST /users/{id}/invitations/resend` `202`. Errors: §5.8.
- **Verification (S1.4f):** backend `dotnet test` **819 passed, 0 skipped** (311 unit + 508 integration, including the log-exposure and concurrency tests); `dotnet build` 0 warnings; `npm run check` passed (backend build, Prettier, i18n 171 keys in `bn`/`en`, ESLint, typecheck); API and Worker start in Development with no warnings (anonymous checks only); Markdown links and anchors: 89 checked, 0 broken; `git diff --check` clean.
- **Deferred (details in security-zone §5.8):** a production email provider with an outbox delivered by the Worker (required before go-live; `emailSent` then means "queued"); the S1.5 follow-up recorded above (done in S1.5b); cleanup of consumed/expired tokens and never-accepted invited accounts (with the retention decision); Marketing and Student invitations (S3/S4); frontend reset and invitation pages (S1.7); native review of the Bangla texts; per-instance rate limits.
- **Pre-existing `.env.example` inaccuracies noticed in S1.4f:** corrected in S1.5c (see S1.5).

#### S1.4a: Data Protection certificate rotation (completed 2026-11-05, approved)

- **Configuration:** the current certificate is unchanged (`DataProtection:Certificate:Path` + `:Password`, or `:Thumbprint`); new `DataProtection:PreviousCertificates:N:Path` + `:Password`, or `:Thumbprint` (zero or more) only decrypt older keys. Existing configurations without previous certificates behave exactly as before.
- **Implementation:** `DataProtectionCertificateLoader` loads and validates the previous certificates (load, RSA private key, not not-yet-valid, not the current one, no duplicates; an expired previous certificate is accepted because keys it encrypted stay in use after it expires; any invalid entry stops startup without revealing paths or passwords). `DataProtectionSetup` passes the current certificate to `ProtectKeysWithCertificate` and the current plus all previous certificates to `UnprotectKeysWithAnyCertificate` (built-in ASP.NET Core APIs; no custom encryption). The startup log lists previous certificates by thumbprint and expiry only. API and Worker share the registration (Infrastructure) and the fixed application name.
- **Tests (temporary certificates, disposable database):** `DataProtectionRotationTests` (keys from the old certificate readable after rotation only while it is configured as previous; new keys encrypted with the current certificate; two previous generations; API host and Worker composition share application name, certificates and key ring), 11 new `DataProtectionCertificateTests` cases (no previous certificates is the unchanged default; valid and expired previous certificates register; 8 invalid configurations stop startup). Removing the previous certificates from the decryption list makes the three rotation tests that need them fail.
- **Verification:** backend `dotnet test` **542 passed** (220 unit + 322 integration); `dotnet build` 0 warnings. The real API and Worker started with the unchanged local configuration (no previous certificates): certificate loaded, `GET /auth/csrf` read the existing local key, no warnings. The local key ring still holds its single key; the local certificate and user secrets were not changed.
- **Documentation:** `backend/README.md` ("Rotating the Data Protection certificate": settings, two-phase procedure, retirement with a key-dates query, consistency, Production/Staging secrets), `docs/modules/security-zone.md` §5.6.
- **Decision to confirm:** expired *previous* certificates are accepted (the brief asked that expired configured certificates fail at startup; applied to previous certificates, that would make retaining the old certificate through the key lifetime impossible). The current certificate must still be within its validity period.

#### S1.3: authentication API (completed 2026-11-05)

Design and as-built rules: `docs/modules/security-zone.md` §2b (decisions D-1–D-13) and §5.7. Operator steps: `backend/README.md` ("JWT signing key", "Authentication, cookies and rate limits", "Production and Staging requirements"). Each sub-step was reviewed and approved before the next.

| Sub-step | Scope |
|---|---|
| S1.3a | JWT (HS256, `kid`, rotation via `Jwt:PreviousSigningKeys`, startup validation; the bootstrap command needs no JWT settings), token only from the `lp_at` cookie, secure-by-default fallback policy (unknown routes keep 404, D-12), role policies, anonymous allowlist test. Package `Microsoft.AspNetCore.Authentication.JwtBearer` 10.0.14 (API only) |
| S1.3b | Origin/Referer check and Antiforgery (`X-CSRF-TOKEN`, `lp_csrf` cookie) on every state-changing request; `GET /api/v1/auth/csrf`; `Auth:Cookies:Secure` (false only in Development) |
| S1.3c | Migration `20261105062942_Identity_SessionSecurityStamp` (D-1); session store; session validation in PostgreSQL on every request (D-13, nothing cached); `503 server.unavailable` when the database cannot be reached |
| S1.3d | `POST /api/v1/auth/login` (user-row lock, Identity password check and lockout with `TimeProvider`, identical failures with one hash verification each, refresh token, cookies, `MeResponse`); built-in per-instance rate limits; audit `auth.sign_in`, `auth.sign_in_failed`, `auth.lockout`; code-defined permission catalog (moved forward from S1.3f, approved) |
| S1.3e | `POST /api/v1/auth/refresh` (session row locked first, atomic consumption, sliding 14 days, 10 s reuse grace for the immediate predecessor, family revocation on replay, `auth.refresh_token_reused`); `POST /api/v1/auth/logout` (own session only, idempotent, `auth.sign_out`); refresh and sign-out rate limits |
| S1.3f | `[RequirePermission]` policies (SuperAdmin all permissions, other roles none until S2); `GET /api/v1/me` (reuses the session check's query); `PUT /api/v1/me/language` (enabled languages or `null`, own user only, 20/min) |
| S1.3g | Security review, trusted-proxy configuration, log-exposure test, documentation, full verification |

**Defects found and fixed during S1.3** (each with a regression test):
- S1.3d: two Identity updates in one unit of work failed (`NoAutoSaveUserStore.UpdateAsync` re-attached tracked users); fixed in the store.
- S1.3e: the Worker could not start in Development since S1.3d (an Application handler needed a setting only the API registered); settings moved to Infrastructure; `WorkerCompositionTests` builds the Worker's services with startup validation.
- S1.3e: a malformed `lp_rt` cookie caused a 500 (sign-in, refresh, sign-out); strict token parsing.
- S1.3e: lock order changed to session-first to avoid a refresh/replay deadlock (approved).
- S1.3f: the new `/me` handler would again have broken the Worker; `SystemCurrentUserProfile` registered (caught by `WorkerCompositionTests`).
- S1.3g: forwarded headers were trusted only from loopback with no configuration hook, so behind a non-loopback reverse proxy every client would share one rate-limit bucket and be recorded with the proxy's IP. Added `ForwardedHeaders:KnownProxies` / `KnownNetworks` (default unchanged: loopback only; last hop only; invalid entries stop the host).

**S1.3g security review (no other changes needed):** JWT validation and rotation, cookie attributes and startup enforcement, Origin and CSRF ordering, session and security-stamp checks, login lockout and rate limiting, refresh rotation and replay, permission and role enforcement, `/me` and language update, audit and redaction, API and Worker registration were reviewed against the approved decisions. Confirmed: EF sensitive-data logging and developer exception pages are off; JWT error details are not sent; request logging records method, path and status only; validation messages do not echo values.

**Verification (S1.3g, 2026-11-05):**
- `dotnet build`: 0 warnings, 0 errors. `dotnet ef migrations has-pending-model-changes`: no changes.
- Backend `dotnet test`: **527 passed** (220 unit + 307 integration, Testcontainers; 0 failed, 0 skipped).
- `npm run check`: passed. Frontend `test:e2e`: **120 passed, 3 skipped** (by design). `test:e2e:api` (API running against the local database, read-only requests): **5 passed**.
- Real API against the local database (anonymous GET requests only): health, system, localization and CSRF 200; `/me` 401; no warnings or errors in the log.
- Real Worker (Development, connection strings as process-only environment variables): started, certificate loaded, no warnings, graceful shutdown, no secrets in its output.
- New S1.3g tests: `TrustedProxyTests` (client IP only via trusted proxies, last hop only, per-client rate limits, forwarded HTTPS scheme, invalid configuration), `LogExposureTests` (verbose logs of a full sign-in/refresh/replay/sign-out lifecycle contain no password, token, cookie value, stamp, hash, signing key or certificate password).

**Local database:** the S1.3 migration is **not applied locally** (only `Platform_AddLanguagesAndSettings` and `Identity_Initial`). No users, sessions or audit rows exist locally; no bootstrap was run. Signed-in testing against the local database requires applying `Identity_SessionSecurityStamp` first (after a verified backup and separate approval).

**Known limitations and deferred work:**
- Frontend authentication (login form, refresh with Web Locks, CSRF handling, sign-out, `/me` in panel layouts, `proxy.ts` redirect, language sync, `schema.ts` regeneration, removing "Remember me" and the public sign-up links): **S1.7**.
- Password reset, invitations and email: **done in S1.4**; user management and status changes: **done in S1.5**; session list and revocation, administrator revocation and password change: **done in S1.6** (see above; deletion, role changes, profile editing and unlocking deferred). session list, "sign out other sessions", password change (S1.6); permission tables and editing (S2/SZ-03); SuperAdmin 2FA and security headers (SZ-08, required before go-live).
- Session clean-up: expired/revoked sessions and consumed refresh tokens are not deleted; still deferred to a session-management/retention decision (with the pending audit-retention decision). S1.6 added no cleanup job and no retention rule.
- Data Protection certificate rotation with an overlap (old certificate kept for decryption): **resolved in S1.4a** (see above).
- Rate limiting is per API instance; a distributed limiter is a later decision. Account lockout is global.
- Concurrent sign-ins create separate sessions; replay of an older refresh token within the grace period revokes the session (approved behavior).
- Production cookie `Domain` (`www.`/`api.`) awaits the deployment domain. Production HTTPS, trusted proxies and explicit CORS origins are deployment configuration (documented, not configured).
- Resolved in S1.8: a malformed-JSON 400 from model binding (and every controller `Result` error) was served as `application/json`; all are `application/problem+json` now, without parser details.

**Blockers:** none for S1.7 planning. Signed-in local testing of the frontend needs the S1.3 migration applied to the local database (verified backup and separate approval).

#### S1.2: SuperAdmin bootstrap and audit write path (completed 2026-11-05)

Approved decisions A–I and safeguards (2026-11-05); design in `docs/modules/security-zone.md` §9.1–§9.2, operator steps in `backend/README.md` → "First SuperAdmin bootstrap".

- **Application:**
  - `Common/Auditing`: `IAuditLog`, `AuditEvent`, `AuditRedactor`.
  - `Common/Abstractions/IRequestContext`; `Common/Privacy/EmailMask`.
  - `Identity/`: `IdentityErrorCodes`, `Accounts/IUserAccountService` + `NewUserAccount`, `Bootstrap/BootstrapSuperAdmin` (command with the password hidden from `ToString()`, validator, handler).
  - `InternalsVisibleTo` for the unit tests.
- **Domain:** `Identity/AccountLimits` (email/full-name/reason lengths shared with `ApplicationUser`).
- **Infrastructure:**
  - `Identity/IdentitySetup`: `AddIdentityCore` with the D15 password/lockout options; no sign-in, token providers or role store.
  - `Identity/NoAutoSaveUserStore` and `Identity/UserAccountService`: row lock on the SuperAdmin role, any SuperAdmin counts.
  - `Auditing/EfAuditLog`.
- **API:**
  - `Common/Commands/BootstrapSuperAdminCli`: `bootstrap-superadmin` command mode; exit codes 0/1/2/3; masked email; reminder to remove the password.
  - `Common/Security/HttpRequestContext`.
  - `Program.cs` enters command mode only for an exact first argument.
- **Worker:** `Common/SystemRequestContext`.
- **Schema drift, approved option (a):** registering Identity's options gave 5 columns a maximum length (`users.phone_number` 256; `user_logins.login_provider`/`provider_key` and `user_tokens.login_provider`/`name` 128) that `Identity_Initial` does not have.
  - They are pinned to `text` (`IdentityColumnMapping.KeepUnboundedText`).
  - No migration was added; `Identity_Initial` is unchanged.
  - `dotnet ef migrations has-pending-model-changes`: "No changes have been made to the model since the last migration."
  - `IdentityModelDriftTests` covers the model with and without DI, and every mapped column against the migrated schema. Removing one pin made all three tests fail; the change was then restored.
- **Verification (2026-11-05):**
  - `npm run check` passed (0 warnings).
  - `dotnet test`: **259 passed** (163 unit, +111; 96 integration, +27).
    - Unit tests: redaction including false positives, action names, email masking, command `ToString`, validator, and the handler with fakes.
    - Integration tests: drift, Identity core services, audit writes (commit, rollback, redaction, request context), the bootstrap as a real child process (exit 0, then 3), validation (exit 2, and a normal host start creates no user), and 6 concurrent runs (exactly one SuperAdmin).
  - Frontend `test:e2e`: 120 passed, 3 skipped.
  - The API started against the local database: `/health/live` 200, `/health/ready` Healthy, no warnings. The local database was unchanged afterwards (1 Data Protection key, 0 users, 0 audit rows, 2 migrations).
- **Found during verification (pre-existing):** the Testing environment has no Serilog sink (only Development and Production configure one). The child-process test adds the console sink through an environment variable.
- **Not done by design:** the bootstrap was **not** run against the local database (decision I; the user runs it). No migration; nothing committed or pushed.
- **Worker startup verified (2026-11-05, after review):**
  - Started in Development with the PostgreSQL and Redis connection strings supplied as process-only environment variables; its user secrets still hold only the certificate settings (see S1.1).
  - The Data Protection certificate loaded (log: thumbprint and expiry only), with no warnings or errors.
  - `SystemRequestContext` is confirmed indirectly: the Development host validates all registrations at build, including the audit log's `IRequestContext` dependency.
  - Stopped gracefully ("Application is shutting down"); no secrets in the output; user secrets and the local database unchanged.

#### S1.1: identity persistence and Data Protection (completed 2026-11-05)

- **Packages:** `Microsoft.AspNetCore.Identity.EntityFrameworkCore` and `Microsoft.AspNetCore.DataProtection.EntityFrameworkCore` 10.0.14 (Infrastructure only; same patch level as EF Core 10.0.14). No other dependency changed.
- **Domain:** `Identity/` (`Role`, `SystemRoles` with 4 fixed ids, `AccountStatus`, `AccountToken`, `AccountTokenPurpose`, `Session`, `RefreshToken`, `TokenHash`, basic `StudentProfile`), `Audit/` (`AuditLog`, `AuditOutcome`), `Common/IAuditable` (the audit interceptor now fills every `IAuditable`).
- **Application:** `ITransactionRunner` (D17); `IAppDbContext` comment corrected (D17).
- **Infrastructure:** `Identity/ApplicationUser`; `AppDbContext : IdentityUserContext<ApplicationUser, Guid>` with Identity schema version 2 fixed and `IDataProtectionKeyContext`; configurations for all identity, audit and Data Protection tables; `TransactionRunner`; `Platform/DataProtection` (certificate loading and validation at startup, keys persisted and encrypted, shared application name `LearningPlatform`, thumbprint/expiry logging).
- **Migration `20261105013537_Identity_Initial`:** reviewed (Up/Down code, model snapshot with zero changed lines for the existing model, generated SQL). Up creates only S1.1 objects plus the hand-written append-only trigger; Down drops only those objects and the `identity`/`audit` schemas with `RESTRICT`; neither touches `platform.languages`, `platform.settings` or the F4 history row.
- **Verification:** `npm run check` passed (0 warnings). Backend 121 passed (+15 unit: entities, roles, Identity architecture rule; +22 integration: schema and constraints, transaction runner, append-only trigger, rollback to F4 and re-apply with F4 data preserved, idempotent script run twice, Data Protection round trip with encrypted keys, Worker-like host sharing keys, foreign certificate rejected, 7 certificate validation cases). Frontend `test:e2e` 120 passed/3 skipped, `test:e2e:api` 5 passed. The API and the Worker started with the development certificate (log: thumbprint and expiry only).
- **Local database (2026-11-05):** a backup was created and verified first: `%USERPROFILE%\.learning-platform\backups\learning_platform_before_identity_initial_20261105-075226.dump` (pg_dump, custom format; readable with `pg_restore --list`). Then `dotnet ef database update 20261105013537_Identity_Initial` applied the migration to Docker PostgreSQL (`learning_platform` on `localhost:5433`). Verified afterwards:
  - **History:** `20261104040248_Platform_AddLanguagesAndSettings` and `20261105013537_Identity_Initial` (both 10.0.14), nothing else.
  - **Objects:** schemas `identity` and `audit`; the 9 `identity` tables, `audit.audit_logs` and `platform.data_protection_keys`; the 4 fixed roles with their fixed ids; 18 indexes, including the partial unique email/user-name indexes and the partial active-session index; 5 check constraints; the append-only trigger `trg_audit_logs_append_only` (enabled, BEFORE UPDATE OR DELETE).
  - **F4 data unchanged:** identical to a snapshot taken before the migration: `bn` and `en` with all columns, `localization.default_language = "bn"` with its original timestamp, and the F4 history row.
  - **Health:** the API started against the migrated database with the development Data Protection certificate (log: thumbprint and expiry only, no warnings, no credentials). `/health/live` 200; `/health/ready` and `/api/v1/system/health` Healthy (PostgreSQL and Redis); `/api/v1/localization` correct.
- **Found during verification (not caused by S1.1):** the Worker's user secrets have no connection strings, so `npm run worker` fails before Data Protection is reached. The root README now says the Worker needs its own connection strings.
- **Not changed:** frontend, API contracts and endpoints, authentication behavior (no Identity services, sign-in or JWT yet), Docker configuration. Nothing committed or pushed.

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

**F4 is completed and committed** (see "F4: Localization Foundation" above). **S1.1 is completed** (see "S1.1" below): implemented, verified, and its migration applied to the local database. **S1.2 is completed** (reviewed and approved, see "S1.2"). **S1.3 is completed** (see "S1.3"; its migration is not applied locally yet). **S1.4 is completed** (see "S1.4c–S1.4f"). **S1.5 is completed** (see "S1.5"). **S1.6 is completed** (see "S1.6"). **S1.7 is completed** (see "S1.7"; S1.7a–S1.7d approved). **S1.8 is completed** (see "S1.8"; approved), so **S1's implementation is closed** (2026-11-07); S1 was operationally closed on 2026-11-11 (below). **S1.8b A1–A6 are completed** (2026-11-07 to 2026-11-11, see "S1.8b"), and **S1 was operationally closed on 2026-11-11** with the owner's approval. Next: the owner's decision on committing and pushing; then S2, only after explicit approval. Approved order: F4 → S1 → S2 → L1 → S4 → S3 → remaining Learning modules → Subscription modules. After F4: **S1** (SZ-01 + SZ-02 + SZ-06) per `docs/modules/security-zone.md`. Dockerfiles, CI and Hangfire are scheduled separately, when the user approves them.

## Open Decisions / Notes

| # | Topic | Notes |
|---|---|---|
| 1 | .NET version | **Resolved in F1.1.** The solution targets net10.0 with SDK 10.0.114. |
| 2 | Docker | **Resolved.** Docker 29.9.2 / Compose v5.6.1 installed (verified 2026-11-03). `dotnet test` needs Docker running (Testcontainers). |
| 3 | Machine NuGet feed | A machine-wide feed (`sitecore.myget.org`) is unreachable. `backend/nuget.config` bypasses it for this repo. |
| 4 | Authentication | **Implemented in S1.3 (2026-11-05):** JWT in `HttpOnly` cookies, PostgreSQL-validated sessions, refresh rotation with replay detection, CSRF and Origin checks, rate limits, permission and role policies, `/me`. Frontend integration in S1.7. See `docs/modules/security-zone.md` §5.7. |
| 5 | Payment gateway | Not chosen yet. Decide before P4. |
| 6 | Email/SMS providers | Not chosen yet. S1 uses the `IEmailSender` abstraction with a Development-only sender (server-side log). Production reset/verification/invitation emails stay unavailable until a provider is chosen. SMS is out of scope. |
| 7 | Source control | **Resolved.** `origin` = `https://github.com/samiulnahid/Educational-Learning-Platform.git`; `main` pushed. |
| 8 | Root folder name | **Resolved (2026-11-03).** Renamed `Lreaning Platform` → `Educational-Learning-Platform`, verified by git, build and tests. The project and solution name stays `LearningPlatform`. |
| 9 | Master Instruction | **Resolved.** It is saved as `docs/MASTER_INSTRUCTION.md`. The Contracts edges are justified and documented in `backend-architecture.md` §4.1. |
| 11 | Persistence access | **Decided (I3, Option B).** See `backend-architecture.md` §6.1. |
| 10 | Stale README status | **Resolved in F1.1.** |
| 12 | Windows reserved ports | **Worked around in the project (2026-11-03); Windows unchanged by the user's decision.** Cause: `HKLM\SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\MaxUserPort` = 15000 (legacy setting, origin unknown; `ReservedPorts` 1433-1434 suggests a SQL Server install). It makes the dynamic port range 1024–15000 instead of the Windows default 49152–65535. WinNAT/Hyper-V reserves blocks of about 100 ports from that range, re-chosen at boot; currently these include 2930–3129, so 3000 and 3100 fail with `EACCES`. The frontend defaults moved to **15300/15400**, outside the range. MaxUserPort, WinNAT and the dynamic range are **not** to be changed until the reason for MaxUserPort is known. Backend ports (5080, 5433, 6379, 5050) are inside the range and bindable today, but could be reserved after a reboot. If that happens, override them through configuration. |
| 14 | Pending security decisions | Audit-log retention period (configurable, no deletion until decided); distributed (multi-instance) rate limiting; production cookie domain (`www.`/`api.`); session and refresh-token clean-up/retention (with S1.6); production HTTPS and trusted-proxy values (deployment). Sign-in requires a confirmed email (enforced since S1.3d, as required; accepting an invitation confirms it). |
| 15 | Localization | Bangla/English mandatory (Master Instruction Part 21). Default language is a platform setting, never hard-coded; seeded at first start from `Localization__DefaultLanguage`. Bengali numerals possible later as a setting. |
| 13 | Local PostgreSQL service | `postgresql-x64-18` (Windows service) runs on 5432 and is untouched. Docker PostgreSQL uses 5433; connection strings must use 5433. |

## Module Completion Tracker

| Module | Backend | Frontend | Tests | Docs |
|---|---|---|---|---|
| _(no business modules yet)_ | | | | |

**Security and platform milestones** (tracked separately; not business modules):

| Milestone | Backend | Frontend | Tests | Docs |
|---|---|---|---|---|
| **S1 Security core** (SZ-01, SZ-02, SZ-06): operationally closed 2026-11-11 | Done (S1.1–S1.6, S1.8; the S1.8b T7 header fix) | Done (S1.7; Admin › Users not built, scheduled separately) | Backend 1,064 passed (442 unit + 622 integration); frontend `test:unit` 115 passed, `test:e2e` 307 passed / 3 skipped; real API verified in S1.8b A4–A5 (`test:e2e:api` 5 passed) | `docs/modules/security-zone.md`, `docs/handover/` |
