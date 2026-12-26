# Student Tools and Learning Dashboard (L9a)

Implemented 2026-12-22 on `feature/l9a-student-tools-dashboard` (worktree `Educational-Learning-Platform-l9a`, from
`main` at `7632c73`); committed as `0e9de6c` (2026-12-23) with the PR #26 review fixes in `880961c` (2026-12-24, §5c)
and the status documentation in `9983191`; merged into `main` by PR #26 at `5595b2a` (2026-12-26; PR closed). NOT
deployed: the migration is applied to no persistent database and the grant script stays PROPOSED. Roadmap row L9 ("Student Tools & Learning Dashboard"), first slice. API reference:
`docs/api/README.md` → "Student tools: bookmarks and notes (L9a)" and the `GET /api/v1/me/tests/upcoming` row under
"Timed tests (L6.1)".

## 1. Owner decisions (2026-12-22)

| Area | Decision |
|---|---|
| Bookmarks | Targets: lessons (content items), practice quizzes, tests. A target visible in an approved class may be bookmarked, a Locked one too; opening it keeps every access rule. Idempotent add, remove, paginated list filtered by class and kind. An Unavailable target stays listed without its title or content. At most 1,000 per Student. |
| Notes | On lessons only. Plain text (no Markdown or HTML rendering), NFC, at most 5,000 characters, one per Student and lesson. Create, update, read, list, permanent delete. At most 1,000 per Student. Optimistic concurrency. The text never appears in application logs, audit records or error telemetry. No staff or admin endpoint. Create and update need the lesson visible in an approved class; reading and deleting the Student's own note need current approved access to its class. Unavailable lessons never leak their titles in note lists. |
| Upcoming tests | One endpoint across every approved class: Published tests on visible anchors, open now or opening within the next 14 days, with the L6 access and Locked semantics, by opening time. The dashboard shows at most five. Never questions or unreleased results. |
| Dashboard `/student` | The L7a progress, the upcoming tests, the L8a mistakes summary with a start or resume revision link, recent bookmarks and recent notes. No continue-watching and no recent-lesson tracking. |
| Architecture | A `StudentTools` module folder in the existing projects; PostgreSQL schema `student_tools`; no new project; decision I3 (no EF Core in Application); one consolidated migration; the proposed grant script updated only (not deployed). |

## 2. Rules

- **The Student is the session's user.** Every request resolves the Student's current approved classes
  (`StudentClassScope`); nothing is read for another class.
- **A target's state now** (`StudentToolTargets`, the exact rules of the pages that open the targets):
  1. the target exists and is published: a lesson is an Active TextNote or Video item whose `PublishedVersionId` is a
     Published version; a quiz or test is Published;
  2. its class is approved;
  3. its anchor is visible now (`IAcademicAnchors.CheckPublishableAsync`, as the C.2, L5 and L6 Student reads);
  4. the access of `StudentContentHandlers`: an active entitlement, else a free preview (a video lesson is never one)
     → `Available`, otherwise `Locked`.
  Any failure of 1–3 is `Unavailable`: the bookmark or note stays, and nothing of the target is returned. The reads are
  batched: one query per kind, one anchor check per distinct anchor and one entitlement check per class.
- **Writes** need the target in state `Available` or `Locked`; otherwise the target page's own `404`, so a bookmark
  never reveals more than opening the target would. Reading, listing and deleting need only the Student's own row in an
  approved class (a revoked class's rows are hidden and kept, and come back with the class).
- **Notes:** `StudentToolRules.NormalizeNote` trims, refuses an unpaired surrogate (PostgreSQL's UTF-8 cannot store
  it), applies NFC, and refuses empty text, more than 5,000 UTF-16 code units, and NUL. The frontend mirrors it in Zod.
  Saving sends the version last read: `null` creates (a note that already exists is a conflict, which covers two
  windows creating at once); a number replaces the text only if it is still the stored version (`UPDATE … WHERE
  version = @expected`), else `409 student_tools.note.version_conflict`. Nothing is overwritten silently.
- **Privacy of the note text:** it is a SQL parameter only. Validation messages name the field and never repeat the
  value, errors never echo it, the request log records path and status only, and nothing is audited (bookmarks and
  notes are the Student's own data; no audit event is written for them).

## 3. Database (`student_tools` schema; migration `20261222004144_StudentTools_BookmarksNotes`)

| Table | Columns | Guards |
|---|---|---|
| `bookmarks` | `id`, `student_id`, `target_kind` (`Lesson`/`Quiz`/`Test`), `content_item_id`, `quiz_id`, `test_id`, `class_id`, `created_at` | FKs to `identity.users`, `content.items`, `assessment.quizzes`, `assessment.tests` and `academic.classes` (all `RESTRICT`); `ck_bookmarks_target`: exactly the column of its kind is set (an exclusive arc); one partial unique index per target column (`ux_bookmarks_student_id_{content_item_id,quiz_id,test_id}`); index `(student_id, class_id, created_at)` |
| `notes` | `id`, `student_id`, `content_item_id`, `class_id`, `body`, `version`, `created_at`, `updated_at` | FKs as above; `ux_notes_student_id_content_item_id`; `ck_notes_body` (a non-space character, at most 5,000 characters); `ck_notes_version` (≥ 1); `ck_notes_updated_at` (not before `created_at`); index `(student_id, class_id, updated_at)` |

**Why an exclusive arc, not a polymorphic id.** A generic `(target_kind, target_id)` pair cannot carry a foreign key,
so the database could not stop a bookmark of a missing or deleted target. Three nullable real foreign keys with a check
that exactly one is set keep full referential integrity. The trade-off: a new target kind needs a new column, its
foreign key, its partial unique index and a check change (one migration), which is acceptable for a closed set of three
kinds.

**Triggers** (`…_StudentTools_BookmarksNotes.Sql.cs`):

- `bookmarks_before_insert`:
  - takes the Student's transaction advisory lock (scope `student_tools.student`, the same key as the application);
  - requires a Student account;
  - requires the target's class to be `class_id` (a lesson must be a TextNote or Video item);
  - refuses the 1,001st bookmark.
- `notes_before_insert`: the same lock, Student, lesson-of-the-class and limit checks; a new note is version 1 with
  `updated_at = created_at`.
- `notes_before_update`: the owner, lesson and class never change; every change is exactly one version step with a
  later `updated_at`.
- Bookmarks are never updated; `TRUNCATE` of either table is refused.
- **Limits under concurrency:** the application takes the per-Student lock, then counts, then inserts, inside one
  transaction. The triggers take the same lock and count again, so two concurrent requests can never pass 1,000.
- **Rollback guard:** `Down` refuses (and changes nothing) while any bookmark or note exists, because they are Students'
  own data. On an empty schema it drops the triggers, functions, tables and the schema.

**Grants** (`database/scripts/roles/grant-m1-api.PROPOSED.sql`, PROPOSED, not deployed):

- `student_tools` joins the granted schemas (eight now).
- Column grants:
  - `bookmarks`: SELECT and INSERT on every column;
  - `notes`: SELECT and INSERT on every column, UPDATE of `body`, `version` and `updated_at` only.
- DELETE on both tables, so the table-level DELETEs are twenty-four now.
- The triggers run as `lp_api` and read only columns the API can already read: `identity.users.role_id`, the class and
  content type of `content.items`, and the class of `assessment.quizzes` and `assessment.tests`.

## 4. Backend

- **Domain:** `StudentTools/StudentToolEntities.cs` (`Bookmark`, `StudentNote`, `BookmarkTargetKind`,
  `StudentToolRules`).
- **Contracts:** `StudentTools/StudentToolContracts.cs` (list requests, `SaveStudentNoteRequest` with unknown fields
  refused, responses); `StudentUpcomingTestListRequest` in `Assessment/TestContracts.cs`.
- **Application:** `StudentTools/`:
  - the persistence interfaces (`IStudentToolTargetReads`, `IBookmarkRepository`, `IBookmarkReadQueries`,
    `INoteRepository`, `INoteReadQueries`);
  - `StudentToolTargets`, `StudentBookmarkHandlers`, `StudentNoteHandlers`, validators and errors;
  - `StudentTestHandlers.UpcomingAsync`, with `UpcomingWindow` 14 days and `TimeProvider`.
- **Infrastructure:** `StudentTools/StudentToolPersistence.cs`:
  - EF Core reads, `AsNoTracking` with projections;
  - explicit SQL writes inside `ITransactionRunner`: `INSERT … ON CONFLICT DO NOTHING` and the versioned `UPDATE`;
  - the configurations and `AdvisoryLocks.LockStudentToolsAsync`.
  - Trade-off: the target reads query the content and assessment tables directly (the published predicates are
    repeated), batched for performance, as the L7a and L8a reads do.
- **API:** `Controllers/V1/StudentTools/StudentToolsController.cs` (`/api/v1/me/bookmarks…`, `/api/v1/me/notes…`) and
  `GET /api/v1/me/tests/upcoming` in `StudentTestsController`. All are `StudentOnly` and `no-store`; the note body is
  limited to 64 KB. Reading a lesson's note answers `204` when the Student has none they may read: only their own
  notes are consulted, so the answer says nothing about the lesson. Every lesson page reads it, so "no note yet" is
  not a failed request (a `404` would be logged in the browser on each lesson page).
- **Errors:** the bn and en titles and details are in `ErrorMessages.resx` and `ErrorMessages.bn.resx`:
  `student_tools.bookmark.limit_reached` (422), `student_tools.note.not_found` (404),
  `student_tools.note.version_conflict` (409), `student_tools.note.limit_reached` (422).

## 5. Frontend

- **Feature folder:** `src/features/student-tools/` (`schemas.ts`, `api.ts`, `queries.ts`, `labels.ts`,
  `components/`).
- **Bookmark toggle** (`BookmarkToggle`, `aria-pressed`, the target named for screen readers) on:
  - the lesson page (also when it is Locked);
  - every practice quiz and test row;
  - the dashboard's upcoming tests.
- **Note panel** (`LessonNotePanel`) on the lesson page, also when it is Locked:
  - a plain-text textarea with a counter, and Zod validation mirroring the API;
  - on a version conflict, a "Load the latest version" action;
  - deleting asks for confirmation first.
- **Pages:** `/student/bookmarks` (kind and class filters, remove, Unavailable shown without a link or title) and
  `/student/notes` (class filter, full text, delete).
- **Dashboard `/student`:** progress (L7a), upcoming tests (at most 5, `TestEntry` rows with start or resume), mistakes
  per class with a start or resume link (L8a), recent bookmarks and recent notes (5 each).
- **Navigation:** "My bookmarks" and "My notes".
- **Text:** all in Bangla and English (`messages/*/studentTools.json`), with Western digits through the shared
  formatters. `src/lib/api/schema.ts` is regenerated from the real Swagger document.

## 5a. Review follow-up (2026-12-22, owner decisions after the independent review)

- **Limit unchanged:** at most 1,000 bookmarks per Student, counting **every** persisted row, including rows whose
  class is no longer approved or whose target is unavailable (owner decision; not reduced to approved classes).
- **Cleaning up unavailable bookmarks:** the unfiltered `GET /me/bookmarks` lists every row the Student owns. A row
  whose class is not approved is a bare placeholder: `state` `Unavailable`, with `targetId`, `classId`, `grade`,
  title, language and every content field `null`. The target is never resolved for it, so the placeholder reveals
  no target, class or content facts. The new `DELETE /me/bookmarks/{bookmarkId}` deletes `WHERE id = @id AND
  student_id = @session` and always answers `204` (`no-store`), so another Student's id changes and reveals
  nothing; it never reads the target or grants access to it. The `classId` filter and
  `DELETE /me/bookmarks/{kind}/{targetId}` keep their rules (`404` outside approved classes). No access-control
  rule changed: deleting one's own row needed no class check, and the placeholder exposes only the Student's own
  bookmark id, kind and creation time. The UI shows a generic "no longer available" row with a Remove button.
- **Whitespace (PostgreSQL vs .NET):** checked on a disposable Testcontainers database (`en_US.utf8`, libc). No
  character is whitespace to PostgreSQL's `[[:space:]]` but not to .NET; U+00A0, U+1680, U+2007 and U+202F are
  whitespace only to .NET, which trims them first, so a note of only them is a `400`, never a `500`. U+001C–U+001F
  are whitespace to neither here, so such a note is saved. There was no real failure, and the constraint is
  unchanged. A regression test covers both groups.
- **Note conflicts:** after a `409`, "Load the latest version (your text is kept)" reloads but keeps the unsaved text
  in the box, shows the latest saved text read-only, and offers "Discard my text". After a `404
  student_tools.note.not_found` (deleted in another window), "Keep my text as a new note" keeps the text, and Save
  creates a new note.
- **Validation text:** the note rule carries the error code `student_tools.note.invalid`. The API's validation
  handler uses the localized resource `validation.<code>` when one exists (Bangla and English), otherwise the
  validator's message.
- **Unreachable paths:** a bookmark insert or read-back failing under the lock is now an `InvalidOperationException`
  (a 500 for a broken invariant), and a note the normalization refuses is `validation.failed`, not `not_found`.
- **Database role:** a test runs the trigger SQL as the restricted `lp_api` role on the disposable database, inside
  a rolled-back transaction, and shows that revoking the trigger's column grants fails it (42501).
- **Quiz and test destinations** were checked against the existing routes: the subject page lists anchored quizzes
  and tests for the subject and inside its chapters, topics and subtopics, and the class page lists class-level
  ones. No new pages.

## 5b. Deleting notes of revoked classes (owner decision, 2026-12-23)

- **Limit unchanged:** at most 1,000 notes per Student, counting every stored note, including notes of classes no
  longer approved and of lessons no longer available.
- **Delete by id:** `DELETE /api/v1/me/notes/by-id/{noteId}` deletes `WHERE id = @id AND student_id = @session` (hard
  delete, inside the usual transaction) and always answers `204` with `no-store`. An unknown id and another Student's
  id get the same empty answer and delete nothing. The lesson and class are never read, so nothing is opened or
  revealed. CSRF, Origin and `StudentOnly` apply as on every write. A literal `by-id` segment keeps it apart from
  `DELETE /me/notes/{itemId}`.
- **List placeholders:** the unfiltered `GET /me/notes` lists every note the Student owns. A note whose class is no
  longer approved shows only its own `id`, `createdAt`, `updatedAt` and `lessonState` `Unavailable`, with `itemId`,
  `classId`, `grade`, `body`, `version` and every lesson field `null`. The class filter still needs an approved class.
  Every note now carries its `id`. The list query takes the approved classes and selects a note's text only for them
  (`CASE WHEN class_id = ANY(...) THEN body END` in SQL), so a placeholder's text is never loaded from the database.
  The single-note query does the same: reading a note asks for the text only in the approved classes, while deleting
  by lesson and the save's existence check ask for none. The save's answer asks for the lesson's own class, just
  checked. Status codes and bodies are unchanged. Integration tests check the rows and the SQL of both queries.
- **Unchanged:** reading a note (`204` outside an approved class), changing it (`404 content.item.not_found` when the
  lesson is not visible in an approved class now), and deleting it by its lesson (`404 student_tools.note.not_found`
  outside an approved class). No database, migration or grant changed: the API role already had `DELETE` on
  `student_tools.notes`.
- **UI:** "My notes" deletes each row by its id (with the same confirmation). A placeholder row shows the generic
  "Lesson no longer available" title and an explanation, with no text, class or link. The lesson page's note panel
  still deletes by lesson.

## 5c. PR #26 review fixes (2026-12-24, commit `880961c`)

The independent read-only review of PR #26 (APPROVE WITH NON-BLOCKING FINDINGS) found two defects, both fixed:

- **Bookmark kind letter case.** ASP.NET Core route constraints match case-insensitively, so `Lessons` or `QUIZZES`
  passed the `{kind:regex(^(lessons|quizzes|tests)$)}` route, but the controller compared exactly and treated any other
  value as Test (`DELETE …/Lessons/{id}` answered `204` and removed nothing; `PUT …/Quizzes/{id}` answered
  `404 assessment.test.not_found`). Now `lessons`, `quizzes` and `tests` map to their own kind in any letter case, and
  any other value is refused with `404` (`no-store`) with nothing read or written; nothing falls back to Test. The
  route, the OpenAPI document and `schema.ts` are unchanged, and the frontend still sends lowercase. A new integration
  test covers lowercase, mixed-case and unknown kinds for GET, PUT and DELETE; run against the original controller it
  failed with the reported symptom.
- **Paging after a deletion.** Deleting the last row of a later page of `/student/bookmarks` or `/student/notes`
  reloaded an empty page, which showed a false "No bookmarks/notes yet" and hid the paging control. Now
  `pageAfterEmptyPage` (`labels.ts`) steps back to the last page that still has rows, or page 1 when none is left.
  It acts only on data for the current page (never the previous page's data shown while the new one loads), always
  moves to a lower page (so it cannot loop), and keeps the kind and class filters; a loading skeleton shows meanwhile.
  Page 1's own empty state, loading and error states are unchanged. Tests: a unit test of the helper, and E2E tests
  for both lists (desktop and mobile, bn and en).

Verification (focused runs; the full integration, frontend unit and E2E suites were not rerun):

- backend build 0 errors (24 known NU1902/NU1903 advisories); backend unit 1435/1435;
- integration (disposable Testcontainers): StudentTools 15/15; API conventions, OpenAPI nullability, anonymous
  allowlist, CSRF and Origin 97/97;
- frontend typecheck, ESLint, `i18n:check` (1865 keys) and Prettier on the changed files pass; Student Tools unit 11/11;
- Student Tools E2E final run: 39 passed, 1 failed, 0 skipped. The failure was the unchanged mobile test "deleting a
  note asks first and removes it for good", a 30-second timeout with no failed assertion (it uses only page 1); rerun
  alone it passed 10/10 (5 repeats, desktop and mobile). The final full spec run was therefore not completely green.

## 6. Known limitations

- **Upcoming tests** load the 14-day window to show 5. This is not optimized (no correctness or measured
  performance problem).
- **Locked lessons:** a Student can bookmark and note them by design, so a lesson's title is visible to a Student
  without a subscription. This was already the case in the lesson lists.
- **Quiz and test bookmarks** open the subject page (or the class page for a class-level target), where they are
  listed; there is no quiz or test detail page.
- **The toggle reads each row's status separately**, one request per visible quiz or test. The lists are collapsed
  by default and paged at 20.
- **Trimming:** the frontend's `trim` also removes U+FEFF, which .NET's `Trim` keeps. The API is the authority; the
  only effect is that an almost-empty note is refused earlier.
- **The PR #25 revision-start race** (unmapped 23514 returned as 500) is unchanged: L9a does not touch revision start
  or reservations.
