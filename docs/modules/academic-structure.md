# Academic Structure (L1 / LZ-01)

This document records the **binding decisions and rules** of the academic structure module. It is authoritative for
every later phase (L1.3 frontend, S4 class scope, L2–L9 learning content, student browsing). If an implementation
seems to need a different rule, stop and ask the owner; do not reinterpret these rules. Status and test evidence are
in [PROJECT_STATUS.md](../../PROJECT_STATUS.md) ("L1: Academic Structure"); the endpoints are listed in
[docs/api/README.md](../api/README.md). Sections 1–4 are the binding rules; sections 5–9 describe the implemented
module (L1.1–L1.3) and its verification against the real API (L1.4). Section 10 records Student academic browsing
(C.1a–C.1d, after L1), the first consumer of the published structure.

## 1. Hierarchy and identity

- **Fixed levels:** Class (5–12, seeded with fixed ids) → Subject → Chapter → Topic → Subtopic (optional). Classes are
  reference data: never created, renamed or deleted; their names are interface labels by grade.
- **Stable ids, no slugs.** An item's parent (and a subject's class and edition) never changes.
- **Curriculum edition:** only subjects carry an edition; lower levels inherit it. The single seeded edition is the
  **provisional** `NCTB-BN-INITIAL` ("NCTB Bangla Version — Initial Edition"; decision B1), primary language `bn`. Only the
  NCTB Bangla Version exists; no NCTB English Version, no international curricula.
- **Subject groups** (decision B2): `subject_groups` join table, only for Classes 9–12; no group means common to every
  group of the class.
- **No academic sessions** in L1; academic duration belongs to subscriptions (P1).

## 2. Lifecycle

- `Draft → Published → Archived`; `Archived → Draft` (restore); `Published → Draft` (unpublish). Archived items are
  read-only except restore. Nothing is ever hard-deleted; a soft delete is allowed only for a Draft that was never
  published, has no non-deleted children and is not referenced by learning content.
- **Status never cascades:** archiving or unpublishing an item leaves its descendants' statuses unchanged.
- **Visibility** (for student views after S4): an item is `Visible` only when it and every ancestor are Published;
  a Published item under a non-Published (Draft or Archived) ancestor is `HiddenByAncestor`; otherwise `NotPublished`.

### Rule A — Archived ancestors (owner decision, 2026-11-13, L1.2b.1)

A chapter, topic or subtopic **must not be created, published or restored if ANY ancestor in its full parent chain is
Archived** (recursive, not only the immediate parent). Examples:

- Archived subject → creating a chapter is refused.
- Draft chapter under an Archived subject → creating a topic is refused.
- Draft topic under an Archived subject → creating a subtopic is refused.
- Publishing or restoring any descendant below an Archived ancestor is refused.

Answer: `422 academic.node.parent_archived` (Bangla and English). A Draft or unpublished ancestor is **not** a
restriction. Visibility is unchanged (`HiddenByAncestor` as above). Subjects have no item ancestors (a class has no
status), so the rule never applies to them.

### Rule B — Reordering under an Archived parent (owner decision, 2026-11-13, L1.2b.1)

**Reordering the direct children of an Archived parent is refused** with `422 academic.node.parent_archived`. Only
the **direct** parent counts: children of a non-Archived parent can be reordered even when a higher ancestor is
Draft, unpublished or Archived. Subjects are ordered within their class, which has no status, so subject reordering is
not affected.

## 3. Translations and languages

- Content text lives in translation tables keyed by item and language; English translations of Bangla Version content
  are optional. Interface localization is separate.
- **Publishing requires** the edition's primary language and the platform default language (today: Bangla only). A
  required translation of a Published item cannot be removed.
- **Fallback** (decision B3): requested language → platform default → the edition's primary language; never another
  item or edition.

## 4. Permissions, scope, concurrency and audit

- Every admin endpoint requires `academic.manage`; publish and unpublish also `academic.publish`; archiving a
  Published item also needs `academic.publish`. Both permissions are delegable; none is seeded to a role.
- **Class scope:** every read and write resolves the item's class from the database and asks `IClassAccessService`
  (owned by Security); out of scope is the level's 404. The development implementation (every authenticated session
  sees every class) is replaced in S4.
- **Concurrency:** one lock per class, taken first in every academic write transaction; every check on committed state
  follows it. Since M1 (decision D2) it is a transaction-scoped advisory lock, not a row lock on `academic.classes`
  (originally `SELECT … FOR NO KEY UPDATE` on the class row; `backend-architecture.md` §8.1.15). Versions are PostgreSQL `xmin` as opaque strings.
- **Audit:** the ten `academic.*` actions are written in the same transaction as the change; failures and no-ops write
  nothing.
- **No Redis cache** in L1 (decision B4); student browsing and its cache come after S4.

## 5. Administration frontend (L1.3)

The admin pages under `/admin/academic` apply these rules as presentation only; the API stays the authority. Under
an Archived direct parent, Add and Change order are not offered (Rules A and B). Refusals because of a higher
Archived ancestor come from the API (`academic.node.parent_archived`). Publish actions are offered only with
`academic.publish`. Delete is offered only for a never-published Draft. The design, files and tests are in
[frontend-architecture.md §5.9](../architecture/frontend-architecture.md#59-admin--academic-structure-l13).

## 6. Implementation

- **Backend (Clean Architecture, decision I3):** the module folder `Academic/` exists in Domain (`AcademicNode`,
  `Subject`, `Chapter`, `Topic`, `Subtopic`, `Class`, `CurriculumEdition`, `AcademicTranslation`, enums), Application
  (`Academic/Subjects/`, `Academic/Hierarchy/`, `Academic/Common/`, `AcademicErrors`, `AcademicAuditEvents`), Contracts
  (`Academic/AcademicContracts.cs`), Infrastructure (`Academic/`: `AcademicNodeRepository`, `AcademicReadQueries`,
  `AcademicHierarchyReadQueries`; EF configurations in `Persistence/Configurations/Academic/`) and API
  (`Controllers/V1/Academic/`: `AcademicReferenceController`, `SubjectsController`, `AcademicHierarchyController`). Application uses only purpose-built interfaces: `IAcademicNodeRepository`, `IAcademicReadQueries` and
  `IAcademicReferenceCheck` (no implementation is registered yet, so nothing counts as referenced until learning
  content exists in L2). Class scope comes from Security's `IClassAccessService`; today the registered
  Until S4.2, `UnscopedClassAccessService` let every authenticated session see every class. **Since S4.2 (2026-11-19)** the real `ClassAccessService` applies: SuperAdmin every class; an AcademicAdmin only its assigned classes (none until assigned, so the academic pages show "No classes have been assigned to you yet. They appear here once a SuperAdmin assigns them." (wording since S4.5); since S4.3 the SuperAdmin assigns them with `PUT /api/v1/users/{id}/class-access`, and since S4.4 on the page `/admin/class-access`); out-of-scope items keep the level-specific 404s (tested with real assignments in `AcademicClassScopeTests`, resolving L1.4 finding I1).
- **Database:** schema `academic`, migration M3 `20261113091934_Academic_Initial`, 11 tables: `classes` (8 seeded rows,
  fixed ids `00000000-0000-7000-8000-0000000010NN` for grade NN), `curriculum_editions` (the seeded `NCTB-BN-INITIAL`),
  `subjects`, `subject_groups`, `chapters`, `topics`, `subtopics` and one `<level>_translations` table per level.
  Versions are PostgreSQL `xmin`. M3 also adds the permissions `academic.manage` (`…0109`) and `academic.publish`
  (`…0110`); no role mapping is seeded. **M2 and M3 are not applied to the owner's local `learning_platform`
  database** (separate approval with verified backups); every verification so far used disposable databases.
- **Errors:** 21 stable `academic.*` codes (bn/en), listed with their status codes in
  [docs/api/README.md](../api/README.md). **Audit:** 10 `academic.*` actions; the entity types `subject`, `chapter`,
  `topic`, `subtopic` and `class` (subject reordering).
- **Frontend:** `frontend/src/features/academic/` and the routes under `app/[locale]/admin/academic/` (section 5).

## 7. API surface

47 endpoints under `/api/v1/academic/`, all requiring a session and `academic.manage` (writes also the anti-forgery
token and an allowed `Origin`):

- the editions and Classes 5–12 (read-only reference data);
- per level: list children (paged, filters), create (a Draft at the end of its parent's list, at most 100 children),
  detail with `ancestors`, translations add/replace/remove, publish/unpublish (also `academic.publish`),
  archive/restore (archiving a Published item also needs `academic.publish`), soft delete, reorder (the complete sibling
  list with versions);
- subjects additionally: code and groups (`PUT /subjects/{id}`).

The complete table with request bodies and error codes is in [docs/api/README.md](../api/README.md); it was
cross-checked against the controllers and the real API in L1.4.

## 8. Verification

- **Backend (L1.1–L1.2b.1, plus the L1.3 Rule A test):** unit and integration tests on disposable Testcontainers
  databases: the domain rules, every endpoint, Rules A and B on every level, permissions and class scope, versions and
  concurrency (the class lock), audit events and their rollback with the change, validation error shapes.
- **Frontend (L1.3):** unit tests and browser tests against the test-only stub API (desktop and mobile), including the
  M1 regression tests.
- **Real API (L1.4, 2026-11-18):** `frontend/tests/e2e/integration/real-api-academic.spec.ts` (14 tests) runs the L1.3
  pages against the real API on DISPOSABLE infrastructure only (throwaway PostgreSQL and Redis containers, all six
  migrations, a throwaway JWT key and Data Protection certificate, fake accounts through `LP_IT_ACCOUNTS`). It covers:
  - the SuperAdmin's real second sign-in step;
  - an AcademicAdmin without academic permissions (404 page, no menu entry, `403` from the API), with `academic.manage`
    only (editing, no publishing; `403` for publish and for archiving a Published item) and with both permissions;
  - the seeded edition and Classes 5–12 in English and Bangla;
  - subjects in Classes 6 and 9: form validation; a taken code (its message in the dialog); groups; on the API,
    `422 academic.subject.groups_not_allowed` and `400 validation.failed` with `errors.code`; a code change that keeps a
    Class 9 subject's groups (checked on the API; review M1);
  - the Subject → Chapter → Topic → Subtopic chain, the location trail and `HiddenByAncestor`;
  - translations: add and remove (checked on the API); the required language of a Published item and a concurrent
    change in a second tab (both through their messages in the interface);
  - publish, unpublish, archive (read-only), restore and soft delete (a 404 on the API afterwards);
    `422 academic.node.previously_published` (asserted on the API) and `has_children` (its message);
  - Rule A: create, publish and restore below an archived ancestor are refused (through the refusal messages in the
    interface). Rule B, asserted on the API: `422 academic.node.parent_archived` under an archived direct parent, `200`
    under a Draft parent with an archived grandparent;
  - reordering with the keyboard (the new order checked on the API) and a stale-version
    `409 academic.node.version_conflict` (asserted on the API);
  - `403 auth.csrf_invalid` and `403 auth.origin_invalid` on academic writes (asserted on the API), with nothing
    changed;
  - the audit actions: the API holds events for all 10 academic actions (filtered by action only, so events of earlier
    runs also count); the Audit log page explicitly shows 2 English labels (`academic.node_created`,
    `academic.children_reordered`) and the `subject` entity type. The other labels and the Bangla labels are covered
    by the frontend unit tests, not by the real-API run;
  - the Bangla interface and a Bangla error, and the fallback marker in both languages;
  - zero CSP violations on every page.

  Where only a message was checked, the message proves the API's error code; the HTTP statuses of those cases come from
  the API contract ([docs/api/README.md](../api/README.md)) and the backend integration tests. The role permissions
  the spec changes are restored afterwards, and each run creates its own uniquely named items. The API's sign-in limits
  are fixed windows (5 per account per 5 minutes, 10 per IP per minute), so **a complete real-API run should start at
  least 5 minutes after the previous run ended**.
- **L1.4 review and closure:** the independent review was PASS WITH FOLLOW-UPS. L1.4 was accepted and **L1 was formally
  closed on 2026-11-18**. The review's open findings (L1–L5, I1–I6) are recorded in
  [PROJECT_STATUS.md](../../PROJECT_STATUS.md) ("L1.4" and "L1 closure").

## 9. Out of scope and open follow-ups

- **Business Vision Expansion (2026-11-19):** student access to learning content will need approved class access and, for premium content, an active subscription entitlement; explicitly designated public/free content is the exception. The free/premium designation belongs to the content modules (L2–L9), not to L1's structure ([student-access-and-registration.md](../architecture/student-access-and-registration.md) §3). The independent content approval workflow applies to L2–L9 content; whether L1 structure changes also need independent review is OB-37 ([content-governance.md](content-governance.md)).
- **Not part of L1:** student browsing and its Redis tree cache (decision B4, after S4; **scope approved 2026-11-25:** the published structure of the Student's approved classes, names and metadata only, Student role only, a helpful empty state without approved access; see PROJECT_STATUS "Student academic browsing"); class assignment (S4);
  subscriptions; academic sessions; the NCTB English Version, Cambridge and Edexcel; learning content (L2–L9).
- **Open follow-ups** (L1 is closed; these remain open): recorded in [PROJECT_STATUS.md](../../PROJECT_STATUS.md)
  ("L1 closure"): the deferred L1.3 review findings (M2, L1–L8, I1, I3, N1–N6), the L1.4 review findings (L1–L5,
  I1–I6), the Next.js security-upgrade decision, the decision on applying M2 and M3 locally, the Git commit of the L1
  work, `IAcademicTreeReader` (with its first consumer; delivered by Student browsing C.1a, §10), the
  test-duration optimization, a native review of the Bangla class labels, and the S4 note (a composition test that the
  registered `IClassAccessService` is no longer the unscoped development implementation).

## 10. Student academic browsing (C.1a–C.1d)

**Status:** C.1a (backend API), C.1c (frontend) and C.1d (final verification) are implemented and verified (2026-11-25
to 2026-11-27); merged into `main` through PR #2 on 2026-11-28 (merge commit `a7212dc`). C.1b (the Redis cache, decision B4) is implemented and verified (2026-11-28; committed and pushed as `5c039d0`; "Cache (C.1b)" below), **off by default**. Owner scope (2026-11-25): an
eligible Student browses the published structure of their approved classes without a subscription; this is structure,
names and metadata only, never lessons, videos, notes, PDFs or questions. Evidence is in
[PROJECT_STATUS.md](../../PROJECT_STATUS.md) ("Student academic browsing"); the endpoint table is in
[docs/api/README.md](../api/README.md).

### Authorization and class scope

- **Student role only:** the `StudentOnly` policy on `StudentAcademicController`. Without a session, every route is
  `401 auth.unauthenticated`; staff (SuperAdmin, AcademicAdmin, Marketing) get `403 auth.forbidden`, even with class
  access.
- **Fail-closed class scope.** The Student is always the session's user; no id from the client identifies the Student.
  - `StudentClassScope` resolves the classes through Security's `IClassAccessService` on every request.
  - The scope is the Student's **approved** classes only, never a declared or revoked one.
  - An account that is not Active, a suspension still running, or an unconfirmed email gives no class.
  - Another role, or an all-classes scope, also gives no class. The default is to show nothing.
- **Not found looks the same everywhere:** an item that is missing, hidden or outside the scope is answered alike with
  `404` (`academic.class.not_found`, `academic.subject.not_found`, `academic.chapter.not_found`), so nothing leaks.
  Revoking a class applies from the Student's next request.

### Visibility, languages and bounded loading

- **Visible:** an item is visible when it and every ancestor are Published and not deleted, its subject belongs to an
  **Active** edition, and it and every ancestor have a translation in the Student fallback chain. These conditions and
  the class scope are applied inside every query (`IAcademicTreeReader`, EF Core, no tracking, projected), so nothing
  outside them is read.
- **Translation fallback (decision B3, without the administrators' "any" step):** the interface language, then the
  platform default, then the edition's primary language. Each name is returned as `text` (`name`, `description`,
  `language`, `isFallback`), and only the shown translation is returned. The pages show a fallback note and mark the
  name with its `lang`.
- **Bounded, level-by-level loading:** classes → subjects → chapters → topics with their subtopics.
  - Every list is a `PagedResponse` (page size 1–100, otherwise `400`) with an exact `totalCount`.
  - A topic carries at most 100 subtopics (the academic child limit), capped in SQL.
  - Responses carry no statuses, versions, timestamps or administrative codes, and are sent with
    `Cache-Control: no-store`; nothing is cached.

### API routes (`/api/v1/me/academic/`)

| Route | Answer |
|---|---|
| `GET classes` | The Student's approved classes in grade order (`id`, `grade`); an empty list without approved access |
| `GET classes/{classId}/subjects` | The visible subjects of an approved class (`id`, `classId`, `text`, `groups`) |
| `GET subjects/{subjectId}` | A visible subject with its `classGrade` |
| `GET subjects/{subjectId}/chapters` | The visible chapters of a visible subject |
| `GET chapters/{chapterId}` | A visible chapter with its subject and class (not used by the pages yet; kept for a later chapter or lesson page) |
| `GET chapters/{chapterId}/topics` | The visible topics of a visible chapter, each with its visible subtopics |

### Frontend (C.1c)

Student › **My classes**:
- `/student/classes`: the approved classes; without any, a message to contact an Academic Admin.
- `/student/classes/[classId]`: the published subjects, paged, with their groups.
- `/student/subjects/[subjectId]`: the chapters, paged; each chapter opens its topics and subtopics in place, and they
  are loaded only for that chapter.

The pages are in Bangla and English, with breadcrumbs and loading, empty, not-available, forbidden and error-with-retry
states. Staff are sent to their own panel by the server-side guard. The code is in `frontend/src/features/student-academic/`.

### Verification (C.1d)

- **Backend integration:** `StudentAcademicBrowsingTests` has 18 tests (24 cases), all passed. The complete backend
  integration suite passed: 1,029 passed.
- **Real API:** `real-api-student-academic.spec.ts`; the complete real-API suite passed 42.
- **Accessibility:** `student-academic-a11y.spec.ts`: 30 passed, 2 designed skips. It found focus rings below 3:1 on the
  shared academic `Paging` buttons and the `ErrorState` retry button; these are fixed.

### Cache (C.1b, owner decisions 2026-11-28)

**Off by default** (`StudentAcademicCache:Enabled = false`); it is enabled per environment, explicitly, after
measuring that environment. The convention it follows is `backend-architecture.md` §6.2.

- **Boundary:** `CachedAcademicTreeReader` (Infrastructure) wraps `IAcademicTreeReader`. The rules are pure
  Application code (`StudentAcademicCachePolicy`): key dimensions, cacheable pages, and the per-hit scope check.
- **Cached:** the visible rows of a class's subjects, a subject, its chapters, a chapter, and its topics with their
  subtopics. Lists are cached only at page size 20 and pages 1–5 (the most a parent with 100 children fills).
- **Never cached:** the class list (no database read), not-found or out-of-scope answers, authorization, Student
  status, email verification or class access.
- **Security invariants:**
  - `StudentClassScope` still resolves the approved classes from Security on every request.
  - Every hit is returned only when its row's class is approved for the requesting Student. An entry written for one
    Student is never shown to another without the class, and the 404 answers are unchanged.
  - Keys never contain a Student, session, role or class set.
- **Keys:** `lp:v1:academic:student:{generation}:{subjects|subject|chapters|chapter|topics}:{id}:{interface
  language},{platform default}[:p{page}:s20]`. TTL 5 minutes (memory cleanup only); values over 512 KB are not stored.
- **Invalidation:**
  - The generation is a random GUID in `platform.settings` (`academic.student_cache_generation`), behind the
    Platform-owned `ICacheGenerationStore`.
  - In each of the six academic write transactions, the generation token is rotated inside the same transaction,
    before commit (subject updates, translations and lifecycle; subject create; subject reorder; node updates,
    translations and lifecycle; node create; node reorder). It commits or rolls back with the data; a rejected or
    unchanged write leaves it as it is.
  - It is replaced whether the cache is on or off, and at API startup. Readers read it from PostgreSQL once per
    request.
  - There is no post-commit Redis step, so a Redis outage during a write cannot leave stale entries reachable.
  - Manual SQL changes need a rotation (`backend/README.md`).
- **Redis failure:** disconnected, slower than 250 ms, or an error: a miss, the database answers, and the rest of
  that request does not use Redis at all (per request only; other requests are unaffected).
- **Unusable entries:** an unreadable or malformed value is a miss. So is an entry the handler could not show: an
  item with no text in the request's fallback chain (interface language, platform default, then the edition's
  language), or an unknown subject group.
- **Measured** on a disposable stack: Release build, the `tests/perf/` dataset of 40 subjects, 800 chapters, 8,000
  topics and 80,000 subtopics, 4 Students. Medians of 3 runs; ranges in brackets.

  | Endpoint | Concurrency 1, cache off | Concurrency 1, warm cache | Concurrency 8, cache off | Concurrency 8, warm cache |
  |---|---|---|---|---|
  | topics p50 / p95 | 42.9 [39.9–43.0] / 65.1 [55.1–67.2] ms | 9.2 [9.1–9.2] / 12.2 [12.0–12.9] ms | 104.2 [103.6–120.7] / 139.3 [137.4–205.8] ms | 26.4 [24.0–26.6] / 37.1 [33.1–38.1] ms |
  | chapters p50 | 27.6 [26.0–27.7] ms | 8.7 [8.7–8.8] ms | 66.6 [65.8–76.9] ms | 25.3 [22.7–25.6] ms |
  | subjects p50 | 20.4 [19.1–20.6] ms | 7.9 [7.9–8.0] ms | 47.6 [47.0–55.6] ms | 22.5 [20.4–22.5] ms |
  | subject / chapter p50 | 15.3 / 21.1 ms | 7.2 / 7.2 ms | 35.3 / 48.5 ms | 20.7 / 20.7 ms |
  | throughput (8,200 requests) | — | — | 118 [96–119] /s | 335 [331–367] /s |

  - **Warm cache:** 0 academic table scans (against about 1.5 million per run with the cache off); 11,443 Redis hits
    and 0 misses per run at concurrency 8. Database transactions per request fell from about 13.4 to 5.7; what
    remains is the session, the class scope and the generation read.
  - **Cold** (the first pass after a new generation): an 80% hit rate within the run at concurrency 8 (61% at
    concurrency 1). Topic p95 at concurrency 8 is 120–180 ms, close to the uncached baseline, because of the misses.
  - **Writes** (translation saves, 60 per run, one run per build): p50 25.9 ms without rotation, against 31.1 ms
    (cache off) and 32.7 ms (cache on). A difference of about 5–7 ms per write is possible but **not established**:
    with a single run per build there is no variation estimate.
  - **Limits of the measurement:** one machine, a local Docker stack, and a fixed request mix, which repeats keys more
    than real traffic might. The uncached class list also got faster (p50 8.2 → 6.0 ms at concurrency 1), most likely
    from lower database load.

### Not part of Student browsing

- **Free preview lessons** remain a separate, approved future requirement of the Content workstream (C0, L2/L3):
  backend-controlled, explicitly designated preview lessons. Student browsing does not implement them and grants no
  lesson access.
- **Lesson and content work** (lessons, videos, notes, PDFs, question banks, locked-lesson listings) depends on C0 and
  L2/L3 and their own decisions (OB-36–OB-40, a file-storage provider, OB-7). Subscriptions and entitlements belong to
  the Subscription workstream (D).
