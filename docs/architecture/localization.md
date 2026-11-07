# Localization Architecture: Bangla (`bn`) and English (`en`)

**Status: architecture approved 2026-11-04 ([Master Instruction](../MASTER_INSTRUCTION.md) Part 21). The interface localization foundation is implemented in F4 (F4.1–F4.6). This document is the detailed reference; other documents only summarize it.** User language preferences: API in S1.3, panels in S1.7. Not implemented yet: the default-language admin setting (after SZ-03), content translations (L1 onward), emails and notifications. **All Bangla interface texts are drafts that need review by a native speaker before production** ([frontend/messages/README.md](../../frontend/messages/README.md)).

The platform primarily serves students in Bangladesh. Every area supports Bangla and English, from the first authentication screen onward:
- the public website, the Student, Admin and Marketing panels;
- forms, validation messages and system messages;
- emails and notifications;
- educational content.

## 1. Two separate concerns

| Concern | What | Where it lives |
|---|---|---|
| **Interface localization** | Labels, buttons, menus, messages, validation and error text, emails, notifications | Resource files (frontend message catalogs, backend resources, email templates) |
| **Content localization** | Educational material written by admins: subjects, chapters, topics, explanations, notes, questions, options, answers… | The database: translation rows per entity and language |

Translating interface labels never provides content translations. Content needs real translations written by admins.

## 2. Languages and the platform default

- **`platform.languages`:** `code` (PK, BCP 47: `bn`, `en`), `english_name`, `native_name`, `is_enabled`, `sort_order`. Seeded with `bn` and `en` by the first migration, `20261104040248_Platform_AddLanguagesAndSettings` (F4.2). The design is extensible (more codes later), but only these two are enabled.
- **The default language is a platform setting:** `platform.settings` key `localization.default_language`, owned by Zone 4. It is **not hard-coded**.
  - When the row is missing, the backend inserts it once from the configuration value `Localization:DefaultLanguage` (`bn` or `en`; required, validated at startup). The insert is idempotent and never overwrites an existing value. Afterwards the database value is authoritative.
  - The backend keeps the settings in memory and re-reads them every `Localization:RefreshIntervalSeconds` (default 60). If the database cannot be read, the last good value (initially the configured one) is used, so errors and health checks never break. An invalid stored value falls back to the configured default.
  - `GET /api/v1/localization` (anonymous) returns `defaultLanguage` and the enabled `languages` ([API reference](../api/README.md)).
  - *Later (after SZ-03):* SuperAdmin changes it in Admin › Settings, a minimal Zone 4 page.
- **User preference:** `identity.users.preferred_language_code` (nullable FK → `platform.languages`; `NULL` = follow the platform default). **API implemented in S1.3:** `PUT /api/v1/me/language` accepts `bn`, `en` (enabled languages only) or `null`, and `GET /api/v1/me` returns `preferredLanguage` and `effectiveLanguage`. Using it in the panels and the switcher is S1.7.

### Language resolution order

| Surface | Order (implemented) | Added later |
|---|---|---|
| Public website and auth pages | URL prefix (`/bn/...`, `/en/...`) → (unprefixed URL) `lp_locale` cookie → `Accept-Language` best match → platform default | – |
| Student, Admin, Marketing panels, `/dev/*` | `lp_locale` cookie → platform default (`Accept-Language` is ignored) | S1: the signed-in user's `preferred_language_code` first |
| API responses (messages) | `Accept-Language` sent by the frontend (always set explicitly by our clients) → platform default | – |
| Emails and notifications | – | Recipient's `preferred_language_code` → platform default |

**Language never affects authorization, permissions, class scope or subscription access.** It changes presentation and content language only.

## 3. Frontend (Next.js, `next-intl`)

- **Library:** `next-intl`, with App Router and Server Components support and ICU message format (plurals, `select`, interpolation). The only package added for localization.
- **Structure:** a single root layout `src/app/[locale]/layout.tsx` (`<html lang={locale}>`). Every page lives under `[locale]`; `generateStaticParams` + `setRequestLocale` keep public, auth and panel pages statically prerendered in both languages under Cache Components. Unknown paths reach `[locale]/[...rest]`, which renders the localized 404 (HTTP 404, correct `lang`, `noindex`).
- **Messages:**
  - `frontend/messages/{bn,en}/<namespace>.json`, six namespaces: `common`, `navigation`, `public`, `auth`, `panels`, `dev` (171 keys, identical in both languages). Conventions and the glossary: [frontend/messages/README.md](../../frontend/messages/README.md).
  - Components use `useTranslations` / `getTranslations`. **No hard-coded interface text** in components.
  - `npm run i18n:check` fails when a key exists in one language only or a number/date argument does not use a named format.
  - Numbers use the named formats in `src/i18n/formats.ts`; Bangla ordinals for class labels (`5ম`, `6ষ্ঠ`, … `12শ`) use an ICU `select` in `common.classes.ordinal`.
  - **Technical values** (service names, versions, error codes, URLs) are not translated. They are marked `translate="no"`. The brand name (`src/config/site.ts`) is not translated.
- **Enforcement:**
  - ESLint `react/jsx-no-literals` (`frontend/eslint.config.mjs`) rejects text literals in JSX under `src/app` and `src/components` (the approved scope). `src/components/ui` is excluded, because its primitives get their text through props (e.g. the required `closeLabel` of `Dialog`/`Sheet` and the `aria-label` of `Breadcrumb`). Only punctuation and the `404` status code are allowed. The rule does not check attribute strings or `src/features`; the content tests cover those (§8).
- **Special cases:**
  - **`loading.tsx` files are Client Components.** They receive no `params`, so on the server next-intl could not know the locale and would read the request, which breaks static prerendering. On the client they read messages from `NextIntlClientProvider`.
  - **`app/global-error.tsx`** replaces the whole document and renders outside the provider. It imports the `globalError` texts of both catalogs directly and shows both languages.
- **API error messages:** the UI translates by the stable `ProblemDetails.code` (`common.apiErrors`, `getUserFacingMessage`). Server-provided `title`/`detail` is only a fallback.
- **Validation (from S1):** Zod schemas will take their messages from the catalogs (a `validation` namespace is added with the first real form). Field errors from the API are mapped by field key, and their text comes from the API in the requested language.
- **Fonts:** Inter (body) and Plus Jakarta Sans (headings) have no Bengali glyphs, so **Noto Sans Bengali** (`next/font`, `bengali` subset) is the fallback in both font stacks for every language. Bangla pages use a taller line height (`html:lang(bn) body { line-height: 1.65 }`).
- **Numbers and dates:**
  - **Western digits (0–9) everywhere initially**, including mathematics and educational screens.
  - **Times use the 24-hour clock** (the named `time` format, `23:24`; S1.7d). CLDR's Bangla day periods are the Latin "AM"/"PM", so a 12-hour time would put English text on Bangla pages.
  - Formatting goes through `formatNumber` / `formatDate` (`src/lib/format.ts`) and the named message formats, built on `Intl` with `numberingSystem: "latn"`, so Bengali numerals can be enabled later by a platform or user setting without touching components.
  - Month and weekday names follow the interface language.
- **API clients:** both send `Accept-Language` with the current interface language (`serverApiClient` from the request locale, the browser client from `<html lang>`).

### 3.1 Routing, the language switcher and the cookie

`src/proxy.ts` (Next.js 16's name for middleware) chooses the language and the internal route. It is **not** an authentication or authorization mechanism; the S1 coarse session redirect is added at the marked place, before any rewrite.

| Request | Result |
|---|---|
| `/` or an unprefixed public/auth path (`/login`) | 307 to `/{lang}/...` (language from cookie → `Accept-Language` → platform default); path, query string and invalid prefixes (`/fr/x` → `/bn/fr/x`) are preserved |
| `/bn/...`, `/en/...` (public/auth) | Served directly; remembers the language in the cookie |
| `/student`, `/admin`, `/marketing`, `/dev/*` | URL stays unprefixed; internally rewritten to `/{lang}/...` (cookie → platform default) |
| `/bn/student` (prefixed panel URL) | 307 to `/student`, remembering the language |
| Trailing slashes, files with an extension, `/_next`, `/api` | Removed by Next.js (308) / not handled by the proxy |

- Every case resolves in a single redirect at most.
- **Platform default in the frontend:** read from `GET /api/v1/localization` (1.5 s timeout, cached 60 s per server process). If the API is down, slow or answers unexpectedly, the server-only setting `LOCALE_FALLBACK` (`bn`/`en`) is used and cached for 10 s. `LOCALE_FALLBACK` is required and validated when the Next.js server starts (`src/instrumentation.ts`); a missing or invalid value stops the server.
- **Cookie `lp_locale`:** `HttpOnly`, `SameSite=Lax`, `Path=/`, one year, `Secure` outside development. Written only when it differs from the language shown, and only for page loads (§3.2). Never readable by client JavaScript.
- **Language switcher** (public header, auth layout and panel top bar): plain links, so it works without JavaScript. Public/auth pages switch `/bn/x` ⇄ `/en/x`; panels link to `/{lang}/student`, which the proxy redirects back to `/student` while storing the cookie. With JavaScript, the query string and `#hash` are kept. Each language name is written in its own script and marked with `lang`/`hreflang`. *From S1:* signed-in users' choices are also saved through the API.
- **SEO:** public and auth pages have a self canonical, `hreflang` alternates for `bn`, `en` and `x-default` (the language-neutral URL, e.g. `/`), and `og:locale` `bn_BD` / `en_US` with the other as `og:locale:alternate`. Panels and dev pages are `noindex` without alternates. Metadata (titles, description, `og:description`) is localized.

### 3.2 Cookie writes and router prefetches (F4.5 fix)

- **Problem (found in F4.5):** the proxy wrote `lp_locale` on every request to a prefixed path, including background router prefetches. A prefetch of `/bn` started before a switch to English could finish after it and set the cookie back to `bn`, so the next panel rendered in the old language (and the router re-requested it repeatedly). It showed as an intermittent e2e failure under load.
- **Why router headers cannot be used:** Next.js removes its router headers (`rsc`, `next-router-prefetch`, `next-router-segment-prefetch`, `next-router-state-tree`) and the `_rsc` query parameter before the proxy runs. Turning that off (`skipProxyUrlNormalize`) would change every request the proxy sees, so it is not used. Undocumented internal headers (`next-url`) are not relied on.
- **Rule (`isBackgroundFetch` in `src/proxy.ts`):** the cookie is written only for page loads, decided by standard browser signals:
  1. `Sec-Fetch-Mode` present: `navigate` is a page load; any other value (router fetches send `cors`) is a background fetch.
  2. `Sec-Fetch-Mode` absent (older browsers, e.g. Safari before 16.4): a page load only if `Accept` lists `text/html` with q > 0 (case-insensitive; `text/html;q=0` does not count). Router fetches send the `fetch()` default `*/*`.

  Redirects, rewrites, cookie attributes and the language priority are unchanged.
- **Browser compatibility:** Next.js 16's default browser target (Chrome/Edge/Firefox 111, Safari 16.4) all send Fetch Metadata. Older browsers that still run the app use the `Accept` fallback. Non-browser clients that send neither (curl, scripts) no longer receive the cookie; they do not keep cookies anyway. Browser speculative prerendering (not used by this app) would count as a page load; `Sec-Purpose` could exclude it if it is ever adopted.
- **S1:** the coarse session redirect and the sync of the user's saved preference must keep these semantics: only page loads or an explicit language choice may write `lp_locale`.
- **Regression tests:** `tests/e2e/proxy.spec.ts` (page loads with and without Fetch Metadata set the cookie; router fetches with `next-router-prefetch`/`rsc` or `Accept: */*` never set or overwrite it) and the language-switcher test in `tests/e2e/i18n.spec.ts`.

## 4. Backend (ASP.NET Core)

- **Request localization:** `UseRequestLocalization` with supported cultures `bn` and `en`. Providers: `Accept-Language`, then the platform default language (`PlatformDefaultRequestCultureProvider`, reading the cached setting). Query-string and cookie providers are not used. The chosen language is echoed in `Content-Language`. Numbers are formatted with Western digits.
- **Resources (F4.2, as built):** one shared resource in the API project, `src/LearningPlatform.API/Resources/ErrorMessages.resx` (English, the neutral culture) and `ErrorMessages.bn.resx`, keyed by error code. It supplies the localized ProblemDetails `title`/`detail` in `GlobalExceptionHandler` and `ProblemDetailsEnricher`. An explicit message set by the code is not replaced.
- **Business modules (from S1):** each module adds its own resources under `Resources/<Module>/`, with English in the neutral `.resx` and Bangla in `.bn.resx`, for business-rule and validation messages and email texts.
- **Error codes never change with the language.**
- **FluentValidation:** its built-in messages follow the request culture (English and Bangla). Our own rule messages come from the module resources (from S1).
- **Unicode:** a global JSON converter normalizes incoming strings to NFC before validation (§6).
- **Emails (from S1):** one template per language and purpose (`invitation.bn`, `invitation.en`, …). The recipient's language is chosen as described in §2.
- **The API never stores interface text in the database.** Only content is stored there.

## 5. Educational content (L1 / LZ-01 onward)

- **Pattern: neutral entity + translation table.** The academic structure is never duplicated per language:

  ```
  academic.subjects                 (id, class_id, code, display_order, status, audit…)       ← language-neutral
  academic.subject_translations     (subject_id FK, language_code FK, name, description, audit…)
                                    PK (subject_id, language_code)
  ```

  The same pattern applies to chapters, topics, subtopics, notes, explanations, examples, questions, question options and formula sheets. Answer keys reference option ids, so they are language-neutral. Scores, progress and attempts are language-neutral; an attempt records the language it was taken in.
- **Media that exists per language** (a PDF, a video): the content item stays neutral, and its file or video variant carries a `language_code`. One variant per language is allowed.
- **Publishing rule:**
  - An item can be published when the **platform-default-language** translation exists. The other language may be missing.
  - The admin interface shows translation completeness per item and per tree level (badges and filters such as "missing Bangla").
  - Translations can be added later without touching the structure.
- **Fallback:**
  1. The requested language.
  2. Otherwise, the platform default language.
  3. Otherwise, the item is treated as not available in that language and is not shown in student views. Admin views show it with a "missing translation" marker.

  - The API returns `contentLanguage` (the language actually served) and `isFallback`. The UI labels fallback content (e.g. "Shown in English: Bangla version not available yet").
  - A translation of a different item is never shown.
- **Search:**
  - PostgreSQL has no Bangla stemmer. Content search uses the `simple` text-search configuration plus `pg_trgm` trigram indexes, per language column.
  - A dedicated search engine is a later, measured decision.

## 6. Unicode and data rules

- **Encoding:** PostgreSQL databases are UTF-8 (the Docker image default). Npgsql, the API (System.Text.Json) and Next.js use UTF-8 end to end.
- **Normalization:** text input is normalized to **Unicode NFC** in the API before validation and storage, so equal Bangla strings compare equal (implemented in F4.2).
- **Length limits** count characters (validation), not bytes.
- **Sorting:** Bangla columns that are sorted use an ICU collation (e.g. `bn-x-icu`); English uses `en-x-icu`. Code-like columns keep `C` collation.
- **File generation** (PDF notes, certificates, reports): a renderer with complex-script shaping is required for Bangla conjuncts (e.g. QuestPDF, which uses HarfBuzz/Skia), with an embedded Bengali font. This is decided in the module that first generates files.
- **Email:** UTF-8 bodies and subject lines (MIME encoded-word).

## 7. Implementation sequence

| Module | Localization work | Status |
|---|---|---|
| **F4 Localization Foundation** (before S1) | `platform.languages` + `platform.settings` (default language) and the first migration; API request localization, resources and localized ProblemDetails; `next-intl`; `[locale]` routing; message catalogs with F2 text in `bn`/`en`; Bengali font; number/date helpers; language switcher (cookie); missing-key check; tests in both languages | **Done** (F4.1–F4.6) |
| S1 (SZ-01/02) | `users.preferred_language_code`; `PUT /api/v1/me/language`; panels use the user preference; bilingual auth screens, validation (`validation` namespace) and errors; module resources; bilingual email templates for verification, reset and invitation | Planned |
| After SZ-03 (minimal Zone 4) | SuperAdmin › Settings › Default language (`settings.manage`) | Planned |
| L1 / LZ-01 and every content module | Translation tables, publishing rule, fallback, admin translation-completeness UI | Planned |
| Zone 5 | Notification templates per language | Planned |
| Later (optional) | Bengali numerals as a platform/user setting; more languages | – |

## 8. Testing and verification

| Command (repository root unless noted) | What it checks |
|---|---|
| `npm run check` | Backend build (0 warnings), frontend format, `i18n:check`, lint (including `react/jsx-no-literals`), typecheck |
| `npm --prefix frontend run i18n:check` | Identical keys in `bn` and `en`; named number/date formats |
| `npm run test:backend` | Unit and integration tests (Docker required). Localization: language-dependent ProblemDetails titles with unchanged codes and `Content-Language`, localized validation and unhandled-error messages, NFC, the localization endpoint, idempotent seeding, database override and invalid stored values |
| `npm run test:frontend` (= `test:e2e` in `frontend/`) | Playwright projects `desktop`, `mobile` and `proxy` against a production build; no API needed |
| `npm run test:e2e:api` | Project `integration`; the API and Docker PostgreSQL/Redis must be running |

Frontend specs (`frontend/tests/e2e/`), all running in both languages where they render pages:
- `smoke.spec.ts`: every page and its interactions (header and drawer navigation, disabled auth forms, panel navigation `aria-current`, breadcrumbs, 404 home link), expected texts from the catalogs, plus a few literal English anchors; internal link crawl.
- `i18n.spec.ts`: `<html lang>`, no console or hydration errors, Western digits, Bengali font, SEO tags, the language switcher with and without JavaScript, cookie persistence.
- `i18n-content.spec.ts`: no text of the other language on any page (visible and screen-reader text, `aria-label`/`title`/`alt`/`placeholder`, document title, meta description, `og:description`, open mobile drawers), localized metadata, 390px layouts, `/dev/health` error states without the API. Allowed Latin text on Bangla pages: the brand names everywhere; `MCQ` on `/bn`; `API`, `CORS`, `UTC`, `Next.js`, `ms` on `/dev/health`.
- `proxy.spec.ts`: language routing at the HTTP level, cookie attributes, the §3.2 regression tests.
- `integration/api-connection.spec.ts`: `/dev/health` success state in both languages, `Accept-Language`/`Content-Language`, the platform default from the API.
- Shared helpers: `tests/e2e/support/i18n.ts` (catalogs, locale cookie, browser-error tracking) and `support/page-texts.ts` (page-text collection and the per-page allow-list).

To check a test for flakiness under load: `npx playwright test <spec> -g "<title>" --project=desktop --project=mobile --repeat-each=20` (from `frontend/`).

Last verified results (F4.5, 2026-11-04): backend 84 passed; `test:e2e` 120 passed and 3 skipped by design, in 5 consecutive runs; `test:e2e:api` 5 passed. Current figures are kept in `PROJECT_STATUS.md`.

## 9. Known limitations

- **Bangla texts are drafts** and need native-speaker review before production ([frontend/messages/README.md](../../frontend/messages/README.md)).
- **Document titles:** the 404 page's title is the site name in both languages (`not-found.tsx` metadata is not applied to the 404 rendered by the catch-all route; its page text is translated). `/dev/health` titles have no site-name suffix (the dev layout's plain-string title replaces the root template). Panel dashboard titles do not include the panel name (a layout's `title.template` does not apply to the page in its own segment).
- **404 without JavaScript:** the catch-all 404 is rendered at request time, so its visible text appears after hydration (approved F4.1 limitation). In development, this route logs a Next.js "Could not validate `instant`" diagnostic.
- **Not covered by e2e tests:** route-level `error.tsx` boundaries and `global-error.tsx` (no fault-injection page by decision), and `loading.tsx` labels (too short-lived to assert).
- **Older browsers:** the `Accept` fallback of §3.2 is covered by simulated proxy requests only; Playwright's browsers all send Fetch Metadata.
- **Non-browser clients** without `text/html` do not receive the language cookie (deliberate, §3.2).
