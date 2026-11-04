# Interface messages (next-intl)

One folder per language (`bn`, `en`), one JSON file per namespace, identical keys in both
languages (`npm run i18n:check` enforces this).

| Namespace    | Contents                                                                               |
| ------------ | -------------------------------------------------------------------------------------- |
| `common`     | Site copy, class labels, language switcher, shared actions/states, a11y labels, errors |
| `navigation` | Public header/footer and panel navigation                                              |
| `public`     | Home page                                                                              |
| `auth`       | Login, registration, password pages (forms disabled until S1)                          |
| `panels`     | Student, Admin and Marketing dashboards                                                |
| `dev`        | Development-only pages (`/dev/health`)                                                 |

- Number and date arguments must use the named formats in `src/i18n/formats.ts`
  (`{count, number, integer}`), so digits stay Western (0–9).
- Class labels use `common.classes.label` with `common.classes.ordinal`
  (Bangla `5ম শ্রেণি`, `6ষ্ঠ শ্রেণি`, … `12শ শ্রেণি`; English `Class 5`).
- Not translated: the brand name (`Educational Learning Platform`, `src/config/site.ts`), the
  question type `MCQ` (home page), and technical names and values on developer pages (API, CORS,
  UTC, Next.js, service names, error codes). `tests/e2e/i18n-content.spec.ts` allows each term only
  on the page that uses it.
- Validation messages are added with the first real forms (S1), not before.

## Review status

**All Bangla (`bn`) texts are drafts (F4.4, 2026-11-04) and require review by a native speaker
before production.** The review should cover tone (polite `আপনি` form throughout), the glossary
below, and line breaks on small screens.

| English                    | Bangla (draft)           |
| -------------------------- | ------------------------ |
| Class 5 … Class 12         | 5ম শ্রেণি … 12শ শ্রেণি   |
| Video lessons              | ভিডিও পাঠ                |
| Notes                      | নোট                      |
| Question bank              | প্রশ্নব্যাংক             |
| Quiz / test                | কুইজ / পরীক্ষা           |
| Revision                   | রিভিশন                   |
| Progress                   | অগ্রগতি                  |
| Dashboard                  | ড্যাশবোর্ড               |
| Log in / Create account    | লগ ইন / অ্যাকাউন্ট খুলুন |
| Try again                  | আবার চেষ্টা করুন         |
| Healthy/Degraded/Unhealthy | সচল / আংশিক সচল / অচল    |
