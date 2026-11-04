# Localization Architecture: Bangla (`bn`) and English (`en`)

**Status: architecture approved 2026-11-04 ([Master Instruction](../MASTER_INSTRUCTION.md) Part 21). Implementation starts with F4 (Localization Foundation), before S1.**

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

- **`platform.languages`:** `code` (PK, BCP 47: `bn`, `en`), `english_name`, `native_name`, `is_enabled`, `sort_order`. It is seeded with `bn` and `en`. The design is extensible (more codes later), but only these two are enabled.
- **The default language is a platform setting:** `platform.settings` key `localization.default_language`, owned by Zone 4. It is **not hard-coded**.
  - Until the setting row exists (first start), a configuration value `Localization__DefaultLanguage` seeds it.
  - SuperAdmin changes it in Admin › Settings, a minimal Zone 4 page after SZ-03.
- **User preference:** `identity.users.preferred_language_code` (nullable FK → `platform.languages`; `NULL` = follow the platform default). It is changed through the language switcher and `PUT /api/v1/me/language`.

### Language resolution order

| Surface | Order |
|---|---|
| Public website | URL prefix (`/bn/...`, `/en/...`) → (on `/` without prefix) `lp_locale` cookie → `Accept-Language` best match → platform default |
| Student, Admin, Marketing panels | Signed-in user's `preferred_language_code` → `lp_locale` cookie → platform default |
| API responses (messages) | `Accept-Language` sent by the frontend (always set explicitly by our clients) → platform default |
| Emails and notifications | Recipient's `preferred_language_code` → platform default |

**Language never affects authorization, permissions, class scope or subscription access.** It changes presentation and content language only.

## 3. Frontend (Next.js, `next-intl`), from F4

- **Library:** `next-intl`, with App Router and Server Components support and ICU message format (plurals, interpolation).
- **Routing:**
  - Public pages move under `src/app/[locale]/(public)/...` with `/bn` and `/en` prefixes. `hreflang` alternates and the sitemap list both languages.
  - Auth pages follow the same `[locale]` routing, so links in emails can carry the recipient's language.
  - Panels (`/student`, `/admin`, `/marketing`) are **not** prefixed: the language comes from the user's preference.
  - `proxy.ts` handles the locale redirect for the public area (it later also does the coarse auth redirect).
- **Messages:**
  - `frontend/messages/bn/<namespace>.json` and `frontend/messages/en/<namespace>.json`, one namespace per feature (`common`, `public`, `auth`, `panels`, …).
  - Components use `useTranslations` / `getTranslations`. **No hard-coded interface text** in components; the existing F2 text is moved into these files in F4.
  - A check (script or test) fails when a key exists in one language but not the other.
  - **Enforcement (F4.4):**
    - ESLint `react/jsx-no-literals` (`frontend/eslint.config.mjs`) rejects text literals in JSX under `src/app` and `src/components` (the approved scope). `src/components/ui` is excluded, because its primitives get their text through props (e.g. the required `closeLabel` of `Dialog`/`Sheet` and the `aria-label` of `Breadcrumb`). Only punctuation and the `404` status code are allowed. The rule does not check attribute strings; the content tests cover those.
    - `tests/e2e/i18n-content.spec.ts` checks every page in both languages for text of the other language: no English on Bangla pages, no Bangla on English pages.
      - It covers visible text, accessibility attributes, the document title, the meta description, `og:description` and open mobile drawers. It also checks each page's localized title, description and `og:description`.
      - Text inside `translate="no"` or another `lang` is skipped.
      - On Bangla pages, the brand names are allowed everywhere. Other Latin terms are allowed only on the page that needs them: `MCQ` on `/bn`; `API`, `CORS`, `UTC`, `Next.js` and `ms` on `/dev/health`.
  - **Technical values** (service names, versions, error codes, URLs) are not translated. They are marked `translate="no"`.
  - **`loading.tsx` files are Client Components.** They receive no `params`, so on the server next-intl could not know the locale and would read the request, which breaks static prerendering. On the client they read messages from `NextIntlClientProvider`.
  - **`app/global-error.tsx`** replaces the whole document and renders outside the provider. It imports the `globalError` texts of both catalogs directly and shows both languages.
  - Bangla ordinals for class labels (`5ম`, `6ষ্ঠ`, … `12শ`) use an ICU `select` in `common.classes.ordinal`.
- **API error messages:** the UI translates by the stable `ProblemDetails.code` (e.g. `auth.invalid_credentials`) using its own catalog. Server-provided `title`/`detail` is only a fallback.
- **Validation:** Zod schemas take messages from the catalogs. Field errors from the API are mapped by field key, and their text comes from the API in the requested language.
- **Fonts:** a Bengali-capable font is added next to Inter, e.g. **Noto Sans Bengali** or **Hind Siliguri** via `next/font` with the `bengali` subset. The font stack is chosen per language (`<html lang>` and a CSS variable). Line-height is checked for Bangla glyphs.
- **Numbers and dates:**
  - **Western digits (0–9) everywhere initially**, including mathematics and educational screens.
  - Formatting goes through one helper per type (`formatNumber`, `formatDate`) built on `Intl` with `numberingSystem: "latn"`, so Bengali numerals can be enabled later by a platform or user setting without touching components.
  - Month and weekday names follow the interface language.
- **The language switcher** is in the public header and the panel top bar. Signed-in users' choices are saved through the API; anonymous choices are saved in the `lp_locale` cookie.

## 4. Backend (ASP.NET Core), from F4

- **Request localization:** `UseRequestLocalization` with supported cultures `bn` and `en`. Its default is the platform default language (via a custom provider reading the cached setting). Cultures are formatted with Western digits.
- **Resources:** `IStringLocalizer` with resource files per module (`Resources/<Module>/*.bn.resx` / `.en.resx`) for:
  - ProblemDetails `title`/`detail`;
  - business-rule messages;
  - email subjects and bodies.
- **Error codes never change with the language.**
- **FluentValidation:** messages come from the same resources (custom messages for our rules; FluentValidation's built-in language support for standard validators, overridden where wording needs to match).
- **Emails:** one template per language and purpose (`invitation.bn`, `invitation.en`, …). The recipient's language is chosen as described in §2.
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
- **Normalization:** text input is normalized to **Unicode NFC** in the API before validation and storage, so equal Bangla strings compare equal.
- **Length limits** count characters (validation), not bytes.
- **Sorting:** Bangla columns that are sorted use an ICU collation (e.g. `bn-x-icu`); English uses `en-x-icu`. Code-like columns keep `C` collation.
- **File generation** (PDF notes, certificates, reports): a renderer with complex-script shaping is required for Bangla conjuncts (e.g. QuestPDF, which uses HarfBuzz/Skia), with an embedded Bengali font. This is decided in the module that first generates files.
- **Email:** UTF-8 bodies and subject lines (MIME encoded-word).

## 7. Implementation sequence

| Module | Localization work |
|---|---|
| **F4 Localization Foundation** (before S1) | `platform.languages` + `platform.settings` (default language) and their migration; API request localization, resources and a localized ProblemDetails title; `next-intl` setup; `[locale]` routing for public and auth pages; message catalogs; F2 text extracted into `bn`/`en`; Bengali font; number/date helpers; language switcher (cookie); missing-key check; tests in both languages |
| S1 (SZ-01/02) | `users.preferred_language_code`; `PUT /api/v1/me/language`; panels use the user preference; bilingual auth screens, validation and errors; bilingual email templates for verification, reset and invitation |
| After SZ-03 (minimal Zone 4) | SuperAdmin › Settings › Default language (`settings.manage`) |
| L1 / LZ-01 and every content module | Translation tables, publishing rule, fallback, admin translation-completeness UI |
| Zone 5 | Notification templates per language |
| Later (optional) | Bengali numerals as a platform/user setting; more languages |
