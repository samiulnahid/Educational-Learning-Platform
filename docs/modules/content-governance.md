# Content Governance, Question Bank and Video Security (Learning & Content, L2–L9; Business Vision Expansion, 2026-11-19)

**Status: C0 (the workflow framework, versions and permissions, with the TextNote content type) is implemented and
verified (2026-11-28/29), committed and pushed as `52532ae`, and its migration `Content_Initial` was applied to
the development database on 2026-11-29; §7 and [the implementation notes](content-governance-c0-implementation.md). The owner decided the C0 governance
decisions OB-36–OB-40 on 2026-11-28 (§6). Every L2–L9 slice needs its own approval; the L2–L9 designs remain
proposals and are not implemented. No Student content endpoint and no Student lesson access exist.**
- **Business rules:** [MASTER_INSTRUCTION.md](../MASTER_INSTRUCTION.md) Part 22.9–22.10.
- **Boundary:** [business-modules.md](../architecture/business-modules.md) §2.3.
- **Invariants:** I-11–I-13.
- **Scope:** student-facing educational content of L2–L9. The **academic structure** (L1: classes, subjects, chapters,
  topics, subtopics) keeps its implemented lifecycle (Draft, Published, Archived; `academic.manage` and
  `academic.publish`). Whether structure changes also need independent review is OB-37 (**decided 2026-11-28: no**;
  L1 keeps its lifecycle and shipped workflows, separate from C0; §6).

## 1. Workflow (approved states)

```
Draft ──submit──▶ Submitted / Under Review ──approve & publish──▶ Approved & Published
  ▲                      │                                            │
  └──revise── Revision Requested ◀──request revision──┘               │
                                                                      ├──new version (Draft)
Archived ◀──archive── (any non-draft state, authorized)               └──emergency withdraw──▶ Withdrawn (audited)
```

- **Content types:** videos and lessons, notes and PDFs, MCQ questions and answers, CQ questions and model answers,
  quizzes and exams, and other student-visible resources.
- **Versioning:**
  - Each item has **versions**. A published version is never edited in place.
  - A correction is a new version that goes through the workflow. When the new version is approved, it becomes
    current and the previous published version is kept (superseded), as historical evidence.
  - Students see only the **current approved and published version** (I-12).
- **Emergency withdrawal:**
  - An authorized user can immediately unpublish (withdraw) a version, for example after an error report. It is
    audited with a reason.
  - The item then shows nothing, or the previous approved version if policy allows (OB-40). **Decided 2026-11-28:**
    it shows nothing; an older version is never restored automatically. Restoring an earlier eligible version is a
    separate, audited action, approved by someone other than that version's author.
  - Corrections follow the normal workflow.
- **Results and history:**
  - Student attempts and results reference the exact version they used, so later corrections never rewrite history.
  - Re-grading after a corrected answer key is an explicit, audited operation (OB-42).
- **Free preview lessons (owner requirement, approved 2026-11-25; design in PROJECT_STATUS "Student academic browsing"):** authorized academic administrators set or clear a preview designation on individual lessons from the backend, for a limited set of early lessons. Only the current approved and published version of a lesson whose ancestors are published can be previewed, and only within the Student's approved class access. A designation never extends to other lessons or the course, and changes to it are audited. Whether a preview covers a whole lesson or only explicitly designated assets is not decided (the safe default: only designated assets).

## 2. Who authors, reviews and publishes (reviewer independence)

**Rule (approved):** an author cannot approve their own submission (I-11). Reviewer permissions are explicit and
scoped, and AcademicAdmin authoring and publishing responsibilities are distinguished. A new global role is avoided if
scoped permissions and reviewer assignment suffice.

**Options evaluated:**

| Option | Pros | Cons |
|---|---|---|
| (a) A new global **Reviewer role** | Simple mental model | Conflicts with the fixed four roles (D12) and one role per user (D3); a reviewer often also authors in other subjects |
| (b) **Scoped permissions** (`content.author`, `content.review`, `content.publish`), delegable to AcademicAdmin, combined with class scope (S4) | Fits the existing permission model (S2) and class scope; no new role | On its own it does not stop one person holding both permissions from self-approving |
| (c) (b) plus a **per-version independence rule** (reviewer ≠ author of that version, enforced in the domain **and** by a database check), with an optional **reviewer assignment** queue | Guarantees independence regardless of permissions; assignment allows workload control | Small teams need at least two people per subject to publish |

**Recommendation: (c), decision OB-36.** **Approved by the owner on 2026-11-28** (§6): option (c) without a reviewer
assignment queue in C0; each version has exactly one author.
- The permissions decide **what** a user may do; class scope decides **where**; the independence rule decides **who
  else**.
- Approve and publish happen in one step ("Approved & Published") by the reviewer, unless OB-38 separates them.
  **OB-38 decided 2026-11-28:** one step; no separate publication permission and no scheduled publishing in C0.
- SuperAdmin is also bound by the independence rule.

**Permission catalog impact:** the new content permissions would join the catalog (seeded by a migration, checked at
startup, delegable to AcademicAdmin) when L2 starts. This is not part of S4. **Decided 2026-11-28 (OB-36, OB-38,
OB-40):**
- the permissions are `content.author`, `content.review` (the one-step Approve & Publish) and `content.withdraw`;
- they are delegable to AcademicAdmin only;
- SuperAdmin holds them implicitly but is bound by the independence rule.

When they join the catalog is part of the implementation plan of the first content slice, which needs its own
approval.

## 3. Audit

Every submission, review decision (with comments), approval and publication, revision request, withdrawal and archive
is audited with the item and version ids, the actor and the reason, in the same transaction (I-13).

## 4. Question Bank Management (L4)

- **Mapping:** every question maps to the Academic tree (class, subject, chapter, topic, optionally subtopic) by id,
  never by copied names.
- **Types:** MCQ (options, the correct option or options), CQ (stem, sub-questions, model answers, marking guide);
  further types later.
- **Attributes:** difficulty, tags, explanation, language translations (Part 21), and a review status through the
  workflow of §1.
- **Versioning:** as in §1. A quiz or exam pins question **versions**.
- **Duplicate detection (proposed):** normalized-text similarity at authoring time, flagged to the author and reviewer,
  never auto-merged (OB-41).
- **Exam reuse and randomization:** quizzes and exams select from approved questions by rules (count per topic and
  difficulty), with question and option randomization per attempt where the type allows (OB-42).
- **Question reporting:** students and staff report a problem with a reason. The report opens a correction task; a
  confirmed error leads to a new version (and, if needed, an emergency withdrawal). Reporters can be notified of the
  outcome.

## 5. Video Security (L3; existing Cloudflare Stream direction)

- **Provider:** **Cloudflare Stream** is the approved direction (Master Instruction §3.4 and §11; roadmap L3). It is
  reused, not replaced.
- **Private delivery:** videos are not publicly listed. Playback needs a **short-lived signed playback token**, issued by
  the API only after the content-access checks (business-modules.md §3) and bound to the session where the provider
  supports it.
- **Watermarking:** a visible watermark (for example, a masked account identifier) or session-bound playback where
  appropriate and supported (OB-43).
- **Abuse controls:**
  - rate limits on token issuance;
  - detection of suspicious patterns (many concurrent playbacks per account, unusual geography or device churn), feeding
    the fraud and monitoring process (operations-governance.md §8);
  - concurrent playback limits by policy (OB-44).
- **Honest limits:** screen recording and all copying **cannot be technically prevented**. The controls raise the cost
  and enable detection and response.
- **Implementation:** L3.1 (§14) added the provider-independent video workflow. The Cloudflare Stream integration design
  for L3.2a (upload, status synchronization, signed access for staff preview, cleanup in dry-run) is approved and
  recorded in §15. Student playback (short-lived address in a new tab, both checks, rate limits, audit) is L3.2b-1 (§16);
  signing keys, an embedded player, watermarking (OB-43) and concurrent playback limits (OB-44) remain later.

## 6. Open decisions (owner approval required)

| # | Decision |
|---|---|
| OB-36 | The reviewer model: (c) scoped permissions plus database-enforced reviewer ≠ author, with an optional assignment queue (recommended). **Decided 2026-11-28: option (c).** Scoped `content.author` and `content.review` permissions. Each content version has exactly one author. A reviewer never approves or requests revision on their own version, SuperAdmin included, enforced in the domain/application layer and in PostgreSQL. No reviewer assignment queue in C0 |
| OB-37 | Whether L1 academic-structure changes also need independent review. **Decided 2026-11-28: option (a).** L1 academic structure management and its Draft/Published/Archived lifecycle stay separate from C0; the shipped L1 workflows are not changed |
| OB-38 | Whether "approve" and "publish" are one step or separate permissions. **Decided 2026-11-28: option (a).** One independent-review action, Approve & Publish (`content.review`); no separate publication permission and no scheduled publishing in C0 |
| OB-39 | How many superseded published versions are kept, and for how long (retention). **Decided 2026-11-28: option (a).** All content version records are retained indefinitely in C0; audit history and version records are never purged under this decision. Media-file retention and purge rules are decided with L2/L3 |
| OB-40 | Emergency withdrawal: who may do it, and whether the previous approved version is restored automatically. **Decided 2026-11-28: option (a).** A `content.withdraw` permission and a mandatory withdrawal reason; no older version is restored automatically. Restoring an earlier eligible version is a separate audited action, approved by someone other than that version's author |
| OB-41 | The duplicate-detection approach and threshold for questions |
| OB-42 | Exam randomization rules, and re-grading after corrected answer keys |
| OB-43 | The watermarking approach (visible or forensic, depending on provider capability) |
| OB-44 | Concurrent playback limits |
| OB-61 | **Decided by the owner 2026-12-05.** S3-compatible object storage, target Cloudflare R2 (its SDK package needs separate approval), behind one `IFileStore` interface with a private local-disk backend outside the web root for development and tests; downloads only through the API, authorized on every request and streamed; PDF, PNG, JPEG and WebP up to 25 MB (owner-chosen limit), at most 20 files per version (owner decision 2026-12-06), type detected from the file signature and matched to the extension, the client MIME type ignored. **Part 1 implemented 2026-12-05 , part 2 (version copy, files in the item detail) and part 3 (the 20-file limit, the frontend file management) 2026-12-06, not committed:** see "OB-61 part 1" in PROJECT_STATUS.md. **Part 5 (2026-12-10, not committed):** database-backed object tracking (reservation before every write, attach/release in the asset row's transaction, permanent quarantine), enforced operation deadlines (upload 45 min, version copy 3 h 30 min) and the Worker's hourly cleanup (at most 10 rows a run, two deletes per orphan); backend-architecture.md §8.1.16 |

- **L3.2a (Cloudflare Stream integration):** the approved design decisions A1–A11 and the open owner decisions and
  prerequisites are in §15 (§15.2 and §15.7).
- **Permission eligibility (decided 2026-11-28):** `content.author`, `content.review` and `content.withdraw` are
  delegable to AcademicAdmin only. SuperAdmin holds them implicitly and remains subject to the reviewer ≠ author rule.
- **OB-7** ([student-access-and-registration.md](../architecture/student-access-and-registration.md) §8: the answer when
  an in-scope lesson is requested without an entitlement). **Owner, 2026-11-28:** a prerequisite for L2 Student lesson
  access, not a blocker for C0. **Decided 2026-12-14** (§8): a locked item is `403 content.subscription_required` with
  no partial content, and a free preview opens text only, never files; L2.1 (§13) applies it to Student files.

## 7. C0 as implemented (2026-11-28/29; committed as `52532ae`; migration applied locally 2026-11-29)

The approved decisions above (OB-36–OB-40, the database directions G1–G8, the rulings C1–C5, the corrected decision
model and the read rules) are implemented without change. Files, schema details and limitations:
[content-governance-c0-implementation.md](content-governance-c0-implementation.md). In short:

- **Content type:** TextNote: a title and a Markdown body per content language; the platform default language is
  required to submit (C1), other languages are optional. Anchored to a Class (C3) or an L1 subject, chapter, topic or
  subtopic; the item's class never changes.
- **Version states:** Draft → Submitted → Published, RevisionRequested (final for that version; the author starts a new
  version) or Retracted (C2: only the author, final); Published → Superseded (by a newer approval) or Withdrawn;
  Superseded → Published again only by restore; Draft and Retracted → Archived (only the author). A submitted version
  is never edited (G7). The §1 diagram is the general model; these are its C0 states.
- **Permissions:** `content.author` (create, edit own drafts, submit, retract, archive own versions, start a new
  version), `content.review` (request revision, Approve & Publish in one step, restore), `content.withdraw`
  (emergency withdrawal with a category and a reason, item archival). Any one of them opens the admin views. All three
  are delegable to AcademicAdmin only; SuperAdmin holds them implicitly. **Reviewer ≠ author for every role,
  SuperAdmin included** (`422 content.review.self_review_forbidden`, and a PostgreSQL CHECK through a composite key).
- **Read rules (C0 §6 model):** a Draft (and a version archived from Draft) only for its author and SuperAdmin;
  Retracted only for the author and `content.review` holders; every other state for any content role; class scope
  always applies; anything not visible is answered like a missing item (404).
- **Withdrawal and restore (OB-40):** withdrawing leaves nothing published; restore is a separate audited action by a
  non-author with `content.review`, only while nothing is published, and only for a Superseded (never a Withdrawn)
  version. Publishing and restoring need the anchor and every ancestor Published and the edition Active (G8); the
  I-12 reader re-checks the chain, so an L1 unpublish hides published content.
- **History (OB-39):** versions, translations of submitted versions and decisions are never deleted; decisions are
  append-only; approval and revision references are write-once. Every action writes one audit event in the same
  transaction.
- **PostgreSQL enforcement:** composite keys, partial unique indexes, row triggers (state machine with per-transition
  columns, immutability, draft-only translation changes, submit-language check) and a deferred pointer key plus
  deferred constraint triggers checked at COMMIT (backend-architecture.md §6.3).
- **Markdown:** `react-markdown` exactly `10.1.0`; `skipHtml`; the element allowlist of C4 with `unwrapDisallowed`;
  only absolute `http:`, `https:` and `mailto:` links, with `rel="noopener noreferrer nofollow"`; no images, no
  `rehype-raw`, no `remark-gfm`, no raw HTML injection; author headings render below the page outline (h4–h6).
- **Still open:** OB-61 (file storage; decided before L2), OB-7 (prerequisite for L2 Student lesson access), OB-41–
  OB-44. Free preview lessons are not implemented. Follow-ups: navigation for content-only roles (today the entry is
  on the academic pages, which need `academic.manage`).
- **Status (2026-11-29):** committed and pushed (`52532ae`); `Content_Initial` applied to the development database
  after a verified backup; the Development API starts (permission catalog 14/14) and `/health/ready` is healthy
  (PROJECT_STATUS "C0: Content governance").
- **Defect A (stale draft editor overwrites):** fixed in `ce08f44` (frontend only: the editing session keeps its
  original version token; the saved answer updates the item cache; `editor.conflict` text; new mocked spec
  `frontend/tests/e2e/content-workflow.spec.ts`). Previously reported verification, not rerun since: the mocked
  browser spec **72 passed, 0 failed, 0 skipped** (desktop and mobile, three repetitions), frontend unit 373 passed,
  typecheck, ESLint, Prettier and i18n passed; review PASS WITH FINDINGS, three Low findings deferred (test context
  cleanup, conflict wording, unsaved text when a version leaves Draft), fixed later in `a20f2b3` (below).
- **Frontend hardening (2026-11-30; committed and pushed as `a20f2b3`, `fix(content): harden frontend content
  workflows`; frontend only):** content request bodies hold exactly their contract's fields, with the item and version
  ids in the URL only (Defect B; since 2026-12-14 the API also rejects unknown fields in content request bodies with
  `400 validation.failed`, on `feature/c0-reject-unknown-json-fields`, implemented and committed); Restore and
  an open Restore form are offered only while the client-known restore conditions hold, so never on an archived item
  (the API stays the authority); Defect A L1 (test context cleanup after failures), L2 (the conflict text says the
  version was changed elsewhere, in Bangla and English) and L3 (a dismissible notice when a version leaves Draft while
  its editor is open; the unsaved text is not shown as saved). Targeted verification: content unit tests 33 passed,
  the mocked content-workflow spec 24 passed (0 failed, 0 skipped each); the full frontend unit suite 408 passed
  before the F1–F3 test hardening; the C0 real-API spec was not rerun (PROJECT_STATUS "C0: Content governance" →
  "Frontend hardening").
- **Repository transaction guard (2026-11-30; committed and pushed as `de48b9c403e6e1c7400426fd5a09471e115d3a22`,
  `fix(content): enforce transaction guard before writes`, to GitHub `main`; backend only, no migration):** the
  repository's `Update` helper received an already-started SQL task and only then checked for a transaction, so
  outside `ITransactionRunner` an `UPDATE` could commit before the guard threw (no caller did this; a defence-in-depth
  gap). `Update` now takes a statement factory and checks first, protecting `SubmitAsync`, `RetractAsync`,
  `RequestRevisionAsync`, `ArchiveVersionAsync` and `ArchiveItemAsync`; the SQL, its conditions, the one-row check
  and the lock order are unchanged. Evidence: five no-transaction tests failed before the fix and pass after it
  (database unchanged), five positive controls pass, `ContentApiTests` 47 of 47 (L1 race 8 of 8), architecture tests
  7 of 7, build 0 warnings. Review: PASS WITH FINDINGS, nothing Critical, High or Medium (PROJECT_STATUS "C0: Content
  governance" → "Repository transaction guard").
- **Real-API browser E2E (2026-11-29 UTC, i.e. 2026-11-30 local time; one isolated run):** `frontend/tests/e2e/integration/real-api-content.spec.ts`
  (committed in `5bdda6a`; untracked when it ran) passed **8 of 8** on a disposable stack: permissions and class scope, CSRF/Origin,
  author ≠ reviewer (AcademicAdmin and SuperAdmin), revision and supersede, withdrawal and restoration, archive
  rules, the real stale-save `409`, and the audit trail. The Development API and database were not touched
  (PROJECT_STATUS "C0: Content governance" → "Real-API E2E, isolated"). Separate from the backend Testcontainers
  tests and the mocked E2E specs above.
- **Targeted backend coverage (2026-11-30; committed in `1605679`):** two new tests in `ContentApiTests` (disposable
  Testcontainers PostgreSQL). Student and Marketing sessions get `403 auth.forbidden` from all 13 content endpoints
  through the real HTTP pipeline (Marketing holding only `marketing.manage`), with content and audit unchanged. Under
  a retired test edition the published-content reader hides the item, and Approve & Publish and Restore both answer
  `422 content.anchor.edition_not_active`, with content and audit unchanged. `dotnet build -warnaserror` 0 warnings;
  the filtered `ContentApiTests` class 29 passed, 0 failed, 0 skipped. The Development database was not used by the
  tests; the Development API was restarted afterwards and its `/health/live` and `/health/ready` checks are Healthy
  on port 15080. Separate from the real-API E2E run above; the
  complete backend and E2E suites were not rerun (PROJECT_STATUS "C0: Content governance" → "Targeted authorization
  and edition coverage").
- **L1 delete versus content create (2026-11-30; committed in `156e7fd`):** a deterministic concurrency test in `ContentApiTests`
  (8 cases: Subject, Chapter, Topic, Subtopic × each lock order; a held class lock and observed lock waiters decide
  the order, not timing). Create first: `201`, then `422 academic.node.referenced`, node kept. Delete first: `204`,
  then `404 content.anchor.not_found`, node soft-deleted. In both, exactly one operation took effect (item and audit
  counts), and no item has a soft-deleted anchor or ancestor. The filtered `ContentApiTests` class 37 passed, 0
  failed, 0 skipped, and the 8 race cases 8 of 8 in each of 3 consecutive separate runs, on disposable Testcontainers; the Development database was not used by the tests. The complete
  backend and E2E suites were not rerun.
- **Full real-API E2E (2026-11-30):** the complete `test:e2e:api` suite including the C0 spec passed 50 of 50 (one run,
  1 worker, 0 retries; the C0 spec 8 of 8) on a disposable stack with fake accounts (PROJECT_STATUS "C0: Content
  governance" → "Full real-API E2E suite"). **Still open (owner decision):** the L1
  soft-delete guard stays application-only; the database does not refuse a soft delete of an anchor in use. The real-API spec is committed (`5bdda6a`, `test(content): add isolated real-api content coverage`); its isolated run (8 of 8) and the complete suite (50 of 50) have passed.
- **Next approvals:** those tests and the review's Low findings; then L2 only after OB-61 (and OB-7 for Student
  lesson access).

## 8. C.2 Student published-content reading and free previews (implemented and verified 2026-12-14; not committed)

Owner decisions (2026-12-14): **OB-7** a locked item is `403 content.subscription_required` with no partial or preview
content; a preview covers **only the designated item's published text** (its files stay locked; no per-file preview);
**no numeric cap** on previews, but the designation is permission-gated and audited.

- **Permission:** `content.preview` (id `…0115`, group `content`, delegable to AcademicAdmin only, OB-59). Any of the
  four content permissions opens the admin content views.
- **Schema:** migration `20261214065352_Content_Preview` adds `content.items.is_preview` (boolean, default false),
  replaces `content.items_before_update()` so that `is_preview` may change (Down restores the earlier function), and
  seeds the permission and its AcademicAdmin eligibility. The proposed API grants (`grant-m1-api.PROPOSED.sql`) add
  `is_preview` to the `content.items` SELECT and UPDATE columns.
- **Designation:** `PUT /api/v1/content/items/{itemId}/preview` — needs a Published version on a publishable anchor
  (`422 content.preview.not_published`, anchor codes), the item token (`409`), class scope (`404`); archived items are
  final. Audited (`content.item_preview_set`, `content.item_preview_cleared`) with `{ preview, publishedVersionId }`;
  the same value again is a no-op without audit. A withdrawn item keeps the flag but is no longer readable (no
  Published version), and becomes readable again only when a version is published.
- **Student reads:** `GET /api/v1/me/content` (titles only) and `GET /api/v1/me/content/items/{itemId}` (text), Student
  role only. BV-4 order: approved class + visible anchor (else `404`), then entitlement. `ISubscriptionEntitlements`
  (Application) is implemented by `NoSubscriptionEntitlements` (Infrastructure), which grants nothing until milestone D
  replaces it; a test pins that. Access: `Preview`, `Subscribed` (entitlement, never instead of class access) or
  `Locked`. Reads use a fixed number of queries per request.
- **Frontend:** admin item page shows a "Free preview" badge (also in the list) and a set/clear control for
  `content.preview` holders; Student pages open each level's lessons on demand ("Lessons"), list previews as links and
  locked lessons with a lock and no link, and `/student/content/{itemId}` renders the published Markdown with the
  fallback note, or the "needs a subscription" state (403) or "not available" (404). The locked texts say only that
  subscriptions are not available yet; no price, plan or payment is invented. Bangla and English throughout.
- **Not in C.2:** files for Students, per-file previews, subscriptions/entitlements (D), preview caps.

## 9. L4 Question Bank and L5 Practice Quizzes (implemented 2026-12-14; merged into `main` by PR #14 at `2f678b0`)

Owner decisions of 2026-12-14: OB-42 (shuffle question and option order per attempt; select from the approved
published pool by the quiz's rules; pin the exact question versions and grades; a key correction is a new version and
historical attempts are never re-graded), OB-41 (an exact normalized-text duplicate warning only; no similarity
detection; never merged), quiz access (subscription-locked by default; explicitly designated free-preview quizzes under
the C.2 rules; until milestone D non-preview quizzes stay locked; never the key or explanations before submission) and
scope (MCQ only, single or multiple correct options; CQ/written answers deferred to L6).

**Questions (L4).** `ContentType.McqQuestion` content items reuse the whole C0 workflow and reviewer independence. The
version-scoped tables `content.question_details` (difficulty, tags), `question_options`, `question_option_translations`
and `question_explanations` change only while their version is a Draft and only for McqQuestion items (triggers); a
Draft → Submitted transition needs 2–8 options, a correct one and every option in the platform default language
(trigger and handler). A new version copies the question with new option ids, so a published key never changes.
Questions are never previews and have no files. The Student lesson reads stay TextNote-only.

**Quizzes (L5).** Schema `assessment`: `quizzes` (anchor, class, status, preview), `quiz_translations`, `quiz_rules`,
`quiz_attempts`, `attempt_questions`. Permission `quiz.manage` (group `quiz`, delegable to AcademicAdmin only, OB-59);
the preview designation needs `content.preview`. Reviewer ≠ author (PR #14 review finding L-3, 2026-12-14): only the
quiz's author edits its Draft (`403 assessment.quiz.author_only`); publishing is the review step and needs another
`quiz.manage` holder, never the author, SuperAdmin included (`422 assessment.quiz.self_publish_forbidden`); the
publisher of the current publication is `quizzes.published_by`: assigned only by Draft → Published and cleared only by
unpublish or archive (trigger); `ck_quizzes_status_fields` requires it exactly while Published, so every republish
assigns a new reviewer, even through a direct update of the API's granted columns; `ck_quizzes_publisher_not_author`
(`published_by <> created_by`) enforces reviewer ≠ author in the database, as `ck_version_decisions_actor_not_author`
does for content. Earlier publishers stay in the audit log (`quiz_published` actor; `publisherCleared` on
`quiz_unpublished` and `quiz_archived`). Audit:
`assessment.quiz_created|updated|published|unpublished|archived|preview_set|preview_cleared` in the same transaction
(`quiz_published` carries the author's id; its actor is the reviewer). The pool is the Published McqQuestion versions at or below
the anchor whose anchors are visible; rules with a difficulty are filled first, then the "any" rules; no item twice.

**Concurrency and integrity.** Admin writes take the class advisory lock, then the quiz `FOR UPDATE`; starts take the
quiz `FOR SHARE` and the chosen versions `FOR SHARE` (a version withdrawn meanwhile is `409
assessment.attempt.questions_changed`). One InProgress attempt per Student and quiz (partial unique index plus `ON
CONFLICT DO NOTHING`; the loser resumes the winner's attempt). Submit takes the attempt `FOR UPDATE`, grades on the
server (set equality), writes each answer once and finalizes; triggers verify that a pinned version is a Published
McqQuestion version of the attempt's class (composite FK `(item_id, version_id)`), the option order is a permutation of
the version's options, answers are write-once and `correct_count` matches. Nothing in `assessment` can be deleted or
truncated.

**Known limitation (accepted).** An attempt in progress keeps its pinned versions if they are later withdrawn; it can be
submitted while the quiz stays Published. Unpublishing or archiving the quiz hides attempts in progress (404) and blocks
their submission; submitted results stay readable with approved class access.

**Frontend.** Admin › content anchor page: type badges, a question editor (both languages, options with correct marks,
difficulty, tags, explanations), the question view with the key on the item page, the duplicate warning; a quiz
section (rules with available counts, lifecycle, preview) for `quiz.manage` or `content.preview` (`quiz.manage` alone
opens the page). Student: a "Practice quizzes" toggle at every academic level, start/continue, the attempt page and the
graded result page (`/student/quiz-attempts/{attemptId}`). All text in Bangla and English.

**Migration** `20261214093204_Assessment_QuestionBank` (not applied to any persistent database). `Down` refuses when
questions or quizzes exist, removes `quiz.manage` grants before its eligibility and permission rows, and drops the
`assessment` schema; rollback and re-apply are tested with a grant in place. Every new constraint is written in the
form PostgreSQL deparses, so the G3 backup verifier's manifest matches after restore (found and fixed for
`ck_attempt_questions_option_order`).

**Follow-up outside this milestone.** The C.2 migration `20261214065352_Content_Preview` `Down` deletes the
`content.preview` eligibility and permission rows without first deleting `identity.role_permissions` grants
(`fk_role_permissions_permission_role_eligibility` is RESTRICT), so rolling it back fails once `content.preview` has
been granted. It needs a separately approved one-line fix (delete the grants first) and a rollback test with a grant.

## 10. L6.1 Timed and Scheduled MCQ Tests (implemented 2026-12-15; merged into `main` by PR #15 at `7be6a6f`)

**Status:** merged on 2026-12-15 (merge commit `7be6a6f`; commits `17f8076` and the review follow-up `0535a84`). Not
deployed: the migration below is NOT applied to any persistent database, and `grant-m1-api.PROPOSED.sql` remains a
proposal, NOT deployed.

**Owner decisions (2026-12-15):**
- **Questions:** a fixed question set. Each question's exact `(item_id, version_id)` is pinned at publication.
- **Order:** each Student gets their own random question and option order.
- **Reserved questions:** a question reserved for tests is never in practice quizzes until it is explicitly released.
- **Time:** the server is the time authority. The deadline is `min(start + duration, window close)`, with no grace
  period.
- **Attempts:** 1 by default, configurable (1–10).
- **Results:** released only after the window closes.
- **Marking:** 1 mark per question, all-or-nothing, no negative marking.
- **Access:** approved class access first. Until milestone D, only free-preview tests can be started.
- **Permissions:** `exam.manage` and `exam.grade` (group `exam`), delegable to AcademicAdmin only (OB-59). Reviewer ≠
  author.
- **Times:** stored in UTC and shown in the viewer's labelled time zone.

Endpoints: `docs/api/README.md` ("Timed tests").

**Schema** (`assessment`):
- `tests`: anchor, class, status, preview, schedule, attempts, author and publisher;
- `test_translations`;
- `test_questions`: positions; `version_id` is set at publication and cleared by unpublish;
- `reserved_questions`;
- `test_attempts`;
- `test_attempt_answers`: the pinned version, the option order, the selection, the grade.

Triggers enforce the following (`check_violation`):
- texts, questions, schedule and attempt limit change only while the test is a Draft;
- a test publishes only with every question pinned to the Published version of a reserved McqQuestion of its class;
- a test with attempts never returns to Draft;
- an attempt starts inside the window, with deadline = min(start + duration, close), numbered in order within
  `max_attempts`;
- answers change only while the attempt is InProgress (the handler enforces the deadline);
- the L5 attempt trigger now refuses a reserved question.

Publisher ≠ author is the check constraint `ck_tests_publisher_not_author`.

Nothing is deleted or truncated.

**Concurrency:**
- Admin writes take the class advisory lock, then the test `FOR UPDATE`.
- A start takes a per-(test, Student) transaction advisory lock (`assessment.test_attempts.start`) before the test
  `FOR SHARE`, so concurrent starts resume one attempt instead of racing the attempt-number trigger.
- Pinned versions must still be the published ones (`409 assessment.test.questions_changed`).

**Lazy finalization:** an attempt past its deadline is finished as `Expired`, with its saved answers, when it is next
read, listed, answered or started. No Worker job does this yet. Every Student list (`GET /me/tests`) first finishes all
of the Student's expired attempts, on any test.

**Attempts of a test that can no longer be taken** (archived, anchor hidden, locked, or the Student's class access
revoked): no new status and no early termination. Before its deadline the attempt is refused as before (404, or 403
when locked); no answer is taken and no time is added. Once its original deadline has passed, a request for it (or any
Student list) first finishes it as `Expired` at that deadline, graded once from its saved answers (idempotent under the
row lock, audited as `test_attempt_expired`). It is then read as a finished attempt: results only after the window
closes; outside the approved classes it stays 404. Nothing is deleted.

**Audit:** 12 actions: test lifecycle and preview, `question_reserved` and `question_released`,
`test_attempt_started`, `test_attempt_submitted` and `test_attempt_expired`. Entity types: `test`, `test_attempt` and
`question_reservation`.

**Frontend**

Admin, on the anchor page, for `exam.manage` or `content.preview`:
- a "Timed tests" section with the schedule in the viewer's time zone (labelled);
- each test's questions, with reserved, pinned and newer-version markers and the attempt count;
- an editor with a question picker: exact questions, in order, with move and remove, and reserve or release;
- the lifecycle rules: only the author edits; only others publish; unpublish only with no attempts; preview only with
  `content.preview`.

Student:
- a "Tests" toggle at every academic level, with state, access, window and facts;
- the instructions before the start, then resume;
- `/student/test-attempts/{attemptId}`:
  - a display-only countdown, corrected by `serverNow`; at zero it asks the server;
  - an autosave per question (one request at a time, latest selection wins), with a visible save failure;
  - a finished state with no score before release;
  - the result with the key and explanations after release.

All text is in Bangla and English (`test` namespace); the audit and role labels are added.

**Migration** `20261214193351_Assessment_Tests` (with `.Sql.cs`). It is not applied to any persistent database, only to
disposable Testcontainers. `Down` refuses while tests or reservations exist, restores the L5 attempt trigger,
deletes the `exam.*` grants before their eligibility and permission rows, and drops the new tables. Rollback and re-apply are tested.

**Known risks and limitations:**
- **Reservation race:** a quiz attempt that started just before a reservation keeps the question.
- **Earlier exposure:** questions that were practised before being reserved may be known to Students.
- **No autosave rate limit:** autosave currently has no dedicated rate limit. The existing named rate-limit
  policies (sign-in, CSRF, token refresh and similar) protect only their own endpoints, not authenticated endpoints in
  general. A platform-wide per-user rate limiter is a follow-up requirement before public launch.
- **No Worker finalization:** expired attempts are finalized lazily, never by a Worker job.
- **`lp_api` triggers untested:** no trigger test runs under the `lp_api` role for L6.1.
- **`exam.grade` has no effect yet:** it is for L6.3.

## 11. L6.2 CQ Authoring (implemented 2026-12-15; merged into `main` by PR #16 at `3d99a83`)

**Status:** merged into `main` by PR #16 (merge commit `3d99a834841a5077011b73ee017d4043b8492402`); not deployed. Migration
`20261215035605_Content_CqQuestions` is applied only to disposable Testcontainers, never to a persistent database.
`grant-m1-api.PROPOSED.sql` remains a proposal, NOT deployed.

**Owner decision L6-D11 (approved 2026-12-15):**
- a CQ has 1–10 configurable sub-questions, each with whole marks from 1 to 20;
- each sub-question needs a prompt and a model answer in the platform default language at submission; the marking
  guide is optional;
- difficulty and tags are the MCQ ones (`question_details`);
- limits: prompt 2,000, model answer 10,000, marking guide 5,000 characters (after trimming and NFC);
- OB-41 duplicate warnings stay MCQ-only.

L6-D12, L6-D13 and L6-D14 were not part of L6.2. L6-D12 and L6-D13 were approved for L6.3 (§12); L6-D14 is deferred.

**Model.** A CQ is a content item (`contentType: "CqQuestion"`) with the unchanged C0 workflow: Draft → Submitted →
Published, reviewer ≠ author, withdraw, restore, archive, new versions (a new version copies the CQ with new part
ids). The translation `title` is the admin label and `body` the stimulus. Each version carries `cqQuestion`
(`difficulty`, `tags`, `totalMarks`, `parts` with `position`, `marks`, `prompts`, `modelAnswers`, `markingGuides`).
No new permission (`content.author` writes, the C0 permissions read) and no new audit action (`item_created`,
`draft_updated` and the lifecycle actions).

**Schema** (`content`): `cq_parts` (position 1–10, marks 1–20, unique per version), `cq_part_prompts` and
`cq_part_answers` (model answer and marking guide; at least one present). Prompts and answers are in separate tables
so a future Student read never needs to touch the answers. Text rows reference their part with a composite
`(part_id, version_id)` foreign key, so a text never points at another version's part. `ck_items_content_type` now
allows `CqQuestion`.

Triggers (`check_violation`):
- CQ rows change only while their version is a Draft, and belong to CqQuestion items only; no `TRUNCATE`;
- `question_details` may now also belong to a CqQuestion; MCQ option and explanation rows stay McqQuestion-only;
- Draft → Submitted requires details, 1–10 contiguous parts, and per part a prompt and a model answer in the required
  language (the handler answers `422 content.cq_question.incomplete` first).

`Down` refuses while any CqQuestion item exists, then restores the L4 function exactly. Rollback and re-apply are
tested.

**Confidentiality.** Model answers and marking guides are returned only by the admin content endpoints (behind the C0
read rules and class scope). Every Student surface is type-filtered and returns no CQ: browse and read (TextNote only),
free previews (`422 content.preview.not_supported`), files (`422 content.item.wrong_content_type`), quiz pools,
test question pickers and reservations (McqQuestion only, also enforced by the reservation trigger). Audit entries
record only languages, difficulty, tags, part count and total marks, never CQ text.

**Frontend.** On the anchor page, `content.author` gets "New CQ". The CQ editor has per-language label and stimulus,
difficulty, tags, and sub-questions with marks (running total), prompt, model answer and optional marking guide per
language; sub-questions can be added (up to 10), moved and removed. A Draft may be saved before its model answers are
written; the admin view then says how many are missing. The read-only view shows every language, marks, total marks
and the model answers and guides, marked as admin-only. A CQ shows no preview, files or duplicate warning. Text in
Bangla and English (`content.cq`, `content.cqValidation`).

**Known limitations:**
- No CQ quizzes (L6-D16). Student answering, grading and CQ tests came in L6.3 (§12).
- `lp_api` CQ trigger tests: added in L6.3 (the CQ authoring, answering and grading classes run under `lp_api`).
- Model answers are plain text (no Markdown rendering, images or files).

## 12. L6.3 CQ Student Answering and Manual Grading (implemented 2026-12-15; on `feature/l6-3-cq-answering-grading`; not committed)

**Status:** implemented and verified locally on `feature/l6-3-cq-answering-grading` (from `origin/main` at `3d99a83`);
not committed, pushed or merged. Migration `20261215063011_Assessment_CqGrading` is applied only to disposable
Testcontainers. `grant-m1-api.PROPOSED.sql` remains a proposal, NOT deployed.

**Owner decisions (approved 2026-12-15):**
- **L6-D12 (answer format):** typed plain text only, one answer per CQ sub-question, at most 5,000 characters (after
  NFC; NUL refused); no images, PDFs or files; answers autosave and are recoverable while the attempt is in progress.
- **L6-D13 (grading):**
  - one assigned grader per attempt, holding `exam.grade` and access to the test's class;
  - blind grading (graders never see the Student's identity);
  - the author of a CQ never grades answers to it;
  - whole marks from 0 to the sub-question's marks, and an optional comment of at most 2,000 characters;
  - grades may change until the results are released, then they are final;
  - every grading and grade change is audited without answer or comment text.
- **L6-D14 (previous exam papers):** deferred; not part of L6.3.
- **L6-D16:** CQs appear only in timed tests, mixed with MCQs; practice quizzes stay MCQ-only.
- **L6-D17:** a test with CQs is never released automatically when its window closes. `exam.manage` releases it
  explicitly, only after the window has closed, no attempt is in progress and every CQ answer is graded.
- **L6-D18:** after the release Students see the model answers; marking guides are never shown to Students.
- **L6-D19:** MCQ results and CQ marks are reported separately; there is no combined percentage or weighting.
- **L6-D20:** MCQ-only tests keep the L6.1 release (results once the window closes).

(L6-D15 was already used for time zones in L6.1.)

**Changes to L6.1 rules** (they apply only to tests with CQs; MCQ-only tests are unchanged):
- "results after the window closes" becomes "results after the explicit release";
- publishing requires reservations only for MCQs (CQs are never in practice quizzes, so there is nothing to reserve);
- the attempt-finish check counts and marks only MCQ rows; `correct_count` and the score cover MCQs only.

**Model and schema** (`assessment`):
- A CQ test question is a `test_attempt_answers` row with an empty `option_order`.
- `test_attempt_cq_parts`: one row per CQ part, created when the attempt starts. It holds the answer text, marks,
  comment, `graded_by` and `graded_at`, copies the part's position and marks, and has no delete.
- `test_attempt_graders`: one grader per attempt (`xmin` version token).
- `test_result_releases`: one append-only row per released test.
- Triggers (`check_violation`):
  - answers change only while the attempt is InProgress, and only the answer and the grade change;
  - grading happens only after the attempt has finished and only by the assigned grader, never by a CQ author;
  - grades and graders are final after the release;
  - a release needs a test with CQs, a closed window, no attempt in progress and every part graded;
  - no DELETE or TRUNCATE on the new tables.
- Model answers reach Students only through `assessment.released_cq_model_answers` (SECURITY INVOKER), which returns
  rows only for released tests and never returns marking guides.
- `Down` refuses while CQ tests, answers, graders or releases exist; rollback and re-apply are tested.

**Security:**
- **Answer saves (MCQ and CQ):** limited per user by a shared counter (`TestAnswerSave`, 120 per 60 s, `429` with
  `Retry-After`), checked after authentication. Request size is capped at 16 KB (MCQ) and 64 KB (CQ).
- **Grading:** class-scoped (`404` outside the scope); a Student gets `403`.
- **Release:** the release is audited with its attempt count only.
- **Audit:** `assessment.test_attempt_grader_assigned|unassigned`, `assessment.cq_part_graded` and
  `assessment.test_results_released` record ids and marks, never answer or comment text.

**Frontend:**
- **Students:** the test form shows a text box per CQ sub-question, with a character counter, a save status and
  autosave (1.2 s debounce, flushed on blur and before submit). After the release, results show MCQ and CQ separately,
  with marks, the grader's comment and the model answer per sub-question.
- **Graders:** the anchor page shows a grading panel on published CQ tests. It lists attempts blind ("Attempt n"),
  with claim, open and unassign, and a grading form per sub-question.
- **`exam.manage`:** releases the results once every CQ answer is graded.
- All text is in Bangla and English.

**Known limitations:**
- Request-size caps are enforced by `RequestBodyLimitMiddleware` (`413 request.too_large`, before binding, with or
  without `Content-Length`) and by Kestrel natively; they are tested over a real Kestrel socket. A refused body uses no
  rate-limit permit.
- The mocked E2E stub models release and grading simply.
- Answers are plain text only (no rich text, images or files).

## 13. L2.1 Lesson Kinds, Audited Lesson Order and Student Files (implemented 2026-12-17; merged into `main` by PR #18 at `92257b2`)

**Status:** implemented on `feature/l2-chapter-content` (from `main` at `2766bdd`), committed as `7bb9956` with the
post-review follow-up `72ee7aa`, and merged into `main` by PR #18 on 2026-12-18 (merge commit `92257b2`). NOT
deployed. Migration
`20261217172958_Content_LessonStructure` is applied only to disposable Testcontainers. `grant-m1-api.PROPOSED.sql`
remains a proposal, NOT deployed.

**Owner decisions (approved 2026-12-17):**
- **A, lesson kinds:** a fixed list of eleven kinds: Note, Overview, Learning objectives, Explanation, Definition,
  Formula, Formula sheet, Example, Application, Common mistakes, Step-by-step (API names `Note`, `Overview`,
  `LearningObjectives`, `Explanation`, `Definition`, `Formula`, `FormulaSheet`, `Example`, `Application`,
  `CommonMistakes`, `StepByStep`).
  - The kind belongs to each TextNote version; existing content defaults to Note.
  - A new version inherits its source's kind.
  - A kind changes only in Draft, and the change goes through the normal review and publish workflow.
  - MCQ and CQ versions never have a kind.
  - The rules are enforced in Application and in PostgreSQL.
- **B, reordering:** any `content.author` holder reorders lessons within their class scope.
  - A reorder is not reviewed, and every successful reorder is audited.
  - The request carries the full ordered id list and an optimistic version token.
  - Missing, duplicated, foreign-scope or invalid ids are refused, and stale concurrent reorders are refused.
- **C, formula rendering:** deferred. No KaTeX, remark-math or rehype-katex; the C4 Markdown restrictions are unchanged.

**Model and schema (`content`):**
- **`versions.kind`:** `varchar(30)` with a check constraint on the eleven names.
  - The `versions_before_insert` trigger requires a kind for a TextNote version, copies it from the source version when
    none is given, and refuses one that differs from the source.
  - The trigger refuses any kind on an MCQ or CQ version.
  - The `versions_before_update` trigger allows a kind change only in a Draft→Draft update, and never between null and
    non-null.
  - The backfill sets Note on every existing TextNote version. It runs under a one-statement update function, because
    the regular one refuses changes to submitted versions.
- **`items.sort_order`:** an int, set by the `items_before_insert` trigger to the anchor's highest value + 1. The
  column has no default.
  - The `items_before_update` trigger now allows `sort_order` (as well as `is_preview`) to change on an Active item.
  - Existing Active items are numbered per anchor by creation time.
- **Rollback:** `Down` refuses (`check_violation`) while any version has a kind other than Note, or while any
  anchor's Active items are not in creation order (`created_at`, then `id`; follow-up fix, 2026-12-18), so a rollback
  never loses an author's kind or order.
  - The order check compares the relative order, not the numbers, so the gaps an archive leaves do not count.
  - Otherwise `Down` restores the previous trigger functions and drops both columns.
  - Tested over seeded content: an allowed rollback, then a re-apply; a refused rollback for a kind and for a custom
    order; and an allowed rollback after an archive gap.
- **Deferred trigger events:** no `ALTER TABLE` runs after a backfill in the same migration, because the deferred
  consistency triggers would leave pending events.

**Lesson order:**
- **Endpoints:** `GET` and `PUT /api/v1/content/anchors/{anchorKind}/{anchorId}/lessons[/order]` (`docs/api/README.md`).
- **Which lessons:** Active TextNote items anchored exactly to the anchor (descendants are not included). Archived
  items keep their position and are not ordered.
- **Lock order (G8):** the academic class lock, then the anchor is located again, then the lessons are locked
  `FOR UPDATE` in id order.
- **Token:** SHA-256 over the visible lessons' `id:sortOrder` pairs in order (32 hex characters). It is
  viewer-dependent, because the caller sees only the versions the C0 visibility rules allow.
- **What moves:** only the caller's visible lessons, among the positions they already hold. Lessons the caller cannot
  see (for example another author's unsubmitted Draft) keep their positions.
- **No-op:** an unchanged order commits nothing and writes no audit.
- **Limit:** a reorder takes at most 200 ids (`LESSON_ORDER_MAX_ITEMS` in the frontend). With more visible lessons,
  the admin panel still lists them all, explains in Bangla and English that the order cannot be saved, and disables
  Save (follow-up fix, 2026-12-18).
- **Audit:** `content.items_reordered`, entity type `content_anchor`, with `changes.from` and `changes.to` (item ids
  only).
- **Students:** `GET /api/v1/me/content` lists items by `sortOrder`, then creation time and id.

**Student files (OB-61 + OB-7):**
- **Detail:** the Student detail lists the published version's files only when the access is `Subscribed`.
- **Download:** `GET /api/v1/me/content/items/{itemId}/files/{assetId}` checks, in this order:
  - approved class access and a readable published item (`404`);
  - an active entitlement (`403 content.subscription_required`; a preview never opens files);
  - that the file belongs to the published version (`404 content.asset.not_found`).

  It then streams the file with the admin download's hardening headers.
- **Subscriptions:** until milestone D, `ISubscriptionEntitlements` grants nothing, so no Student can download yet. No
  paid-access behaviour was invented.

**Frontend:**
- **Admin:**
  - a kind `<select>` in the TextNote editor (new item and Draft edit);
  - kind badges in the list, item header and version metadata;
  - a kind filter on the anchor page;
  - a "Lesson order" panel (move up/down, save, undo; read-only without `content.author`; a conflict reloads the list);
  - a "How students see it" preview of the published version.
- **Students:** lessons are grouped by kind (one group per kind, in the order each kind first appears, keeping the
  authors' order); a single all-Note list stays a plain list. The reader shows the kind and, for subscribers, the files
  with downloads. A download first re-reads the lesson, then the browser follows the attachment URL.
- **Text:** all new text is in Bangla and English; the audit labels are added.

**Known limitations:**
- Student grouping applies within one page of 20 lessons.
- The order panel moves one place at a time (no drag and drop).
- The kind filter uses the published version's kind, or, for an unpublished item, the newest visible version's kind.
- Formula rendering is deferred (decision C).

## 14. L3.1 Provider-Independent Video Lessons (implemented 2026-12-18; merged into `main` by PR #19 at `c7f00d7`; not deployed)

**Status:** committed as `24da48e` on `feature/l3-1-video-content` (from `main` at `92257b2`) and merged into `main` by
PR #19 on 2026-12-19 (merge commit `c7f00d7`). NOT deployed. Migration `20261218124144_Content_Videos` is applied only
to disposable Testcontainers, never to a persistent database. `grant-m1-api.PROPOSED.sql` and
`grant-g1-6-worker.PROPOSED.sql` remain proposals, NOT deployed. No Cloudflare integration and no external provider
call.

**Owner decisions (approved 2026-12-18; they authorize L3.1 only):**
- **D1:** a video is a C0-governed content type (`ContentType.Video`). It reuses the Draft → Review → Approve & Publish
  lifecycle, versioning, authorization, class scope, audit and the database-enforced governance; there is no parallel
  lifecycle.
- **D2:** videos are anchored only to a Topic or Subtopic: Application (`422 content.video.anchor_not_allowed`) and
  the `ck_items_video_anchor` check constraint.
- **D3:** at most 2 GiB and 60 minutes per video, as configurable defaults (`Video:MaxUploadBytes`,
  `Video:MaxDurationSeconds`, validated at start-up within fixed bounds). Each video records the limits it was reserved
  with, so a later configuration change never changes an existing video's verdict.

**Model and schema (`content`):**
- **`videos`:** one row per provider video (reservation): item, version, class (copied for scope; never returned),
  `provider_video_id` (written once, from the provider's answer only; format-checked; unique), status
  `Reserved|AwaitingUpload|Processing|Ready|Failed|Abandoned`, `failure_code`
  `ProviderError|TooLarge|TooLong|Missing|NotAttached`, the limits, size, duration, upload expiry and timestamps.
  - Check constraints tie the provider id, failure code and ready fields to the status.
  - `ux_videos_version_id_reserved` (partial, `status = 'Reserved'`) allows at most one reservation in progress per
    Draft, so a concurrent second reservation fails cleanly (`409 content.video.upload_in_progress`).
  - Triggers: an insert must be a bare `Reserved` row for a Draft of an Active Video item in the same class (rows locked
    `FOR SHARE`); an update keeps the identity columns immutable, writes the provider id once and allows only the
    status machine Reserved → AwaitingUpload | Abandoned; AwaitingUpload → Processing | Ready | Failed; Processing →
    Ready | Failed. Rows are never deleted or truncated (`content.reject_change`), so L3.2 can always find a provider
    copy to delete.
- **`version_videos`:** the link from a version to its video (primary key `version_id`). A trigger allows a change only
  on a Draft of a Video item, and only to a video of the same item in AwaitingUpload, Processing or Ready. A link is
  replaced by delete then insert (the API role has no UPDATE).
- **`content.record_video_status(...)`:** the only way a status changes after the reservation. It is `SECURITY DEFINER`
  (OB-61 convention: fixed `search_path`, `REVOKE ALL … FROM PUBLIC`), idempotent (a repeated report changes
  nothing), fails an over-limit report as `TooLarge` or `TooLong`, ignores reports for a finished video, and returns
  the previous and current status so only real changes are audited.
- **`trg_versions_video_ready`:** a Video version moves to Submitted or Published only with a linked `Ready` video, so
  nothing processing, failed or incomplete can be submitted, approved, published or restored, even past Application.
- **Rollback:** `Down` refuses (`check_violation`) while any Video item or `content.videos` row exists, so a rollback
  never loses video data; otherwise it drops the triggers, function and tables. Rollback, refused rollback and
  re-apply are tested.

**Upload workflow (provider-independent):**
- `IVideoProvider` (Application) has create-upload, status, preview and name; no provider type leaks into Domain or
  Application.
- Infrastructure provides `FakeVideoProvider` (in memory; Development and Testing environments only, enforced at
  start-up) and `UnavailableVideoProvider` (the default: every call answers `503 content.video.provider_unavailable`).
- **Reserve, in three steps, so no provider call runs inside a database transaction:**
  1. Under the class and item locks, the author's Draft (with its token) gets a `Reserved` row (audited as
     `content.video_upload_reserved`).
  2. The provider creates the video and a one-time upload address (with a timeout).
  3. Under the locks again, the provider's id and expiry are recorded through the status function, and the video is
     linked to the Draft in place of any earlier one. If the Draft changed meanwhile, or the provider failed, the
     reservation ends `Abandoned` (`NotAttached`) and is kept. A stale reservation (older than its timeout) is
     abandoned before a new one.
- The upload address is a credential: returned once, never stored, logged or audited. The browser never supplies a
  provider id; the API derives it from the provider's answer and the reservation.
- **Refresh:** any content-permission holder who can see the version asks the provider for a pending video's state;
  the status function records it (audited as `content.video_status_changed` only on a change).
- **Remove:** the author unlinks the Draft's video (`content.video_removed`); the row stays for the L3.2 clean-up.
- **New version:** links its source's video while it is AwaitingUpload, Processing or Ready (one provider video serves
  every version that links it).
- **Preview:** a short-lived staff preview of a `Ready` video, for anyone who may see the version (so a reviewer sees
  exactly what was submitted). Not audited; never for Students.

**API:** `docs/api/README.md` ("Video lessons (L3.1, admin only)"). All video responses are `no-store`; CSRF and
Origin checks, permission policies, scope (404 outside it) and ProblemDetails localization are the existing ones.

**Grants (proposed, NOT deployed):**
- `grant-m1-api.PROPOSED.sql`: `lp_api` gets column-level SELECT and INSERT on `content.videos` (never UPDATE or
  DELETE; `class_id` and `created_by` are insert-only), SELECT, INSERT and DELETE on `content.version_videos`, and
  EXECUTE on `content.record_video_status(uuid, text, text, timestamp with time zone, bigint, integer, text, timestamp
  with time zone)`. The DELETE grant list grows to twenty-two tables; the approved definer functions to twelve.
- `grant-g1-6-worker.PROPOSED.sql`: the function is in the approved definer list, but the Worker gets **no** EXECUTE
  until the L3.2 status job exists.

**Frontend (admin):**
- A "New video" form on Topic and Subtopic pages only (title and description; no lesson kind).
- On the item page, a video panel: status, failure reason, size, duration, upload expiry and limits; file upload with
  progress and cancel; "Check status" (and, while processing, an automatic check 5 s after the previous one has
  settled: never two at once, at most 60 per video, stopped by unmounting or hiding the page, another video or
  another status); remove;
  reviewer preview (the fake provider shows a placeholder; a real `https` address opens in a new tab with `noopener`).
- The browser sends the file only to the API's own upload path (`/api/v1/content/video-uploads/<provider>/<token>`);
  any other address is refused before anything is sent.
  (L3.2a B1, §15.10: the upload is now resumable (tus) and a provider's absolute `https` address is also accepted,
  without the session.)
- No free preview and no "How students see it" for videos. All new text is in Bangla and English; the three audit
  labels are added.

**Not in L3.1 (L3.2 or later, each needs approval):** a real provider (Cloudflare Stream) and its credentials and
webhooks; the Worker status job and its EXECUTE grant; deleting abandoned or replaced provider videos; a CSP for an
embedded player; Student playback, signed playback tokens, watch progress, watermarking and concurrent playback limits.
L3.2a's approved design for the first four is in §15.

## 15. L3.2a Cloudflare Stream Integration (design approved 2026-12-19; batch B1 merged by PR #20 at `f29ad44`; batch B2 merged by PR #21 at `90822e5`; Cloudflare use deferred, §15.12; B3 not implemented)

### 15.1 Status and scope

- **Status:** the owner approved the decisions in §15.2 on 2026-12-19, on the basis of a read-only readiness assessment
  of the merged L3.1 code (`main` at `c7f00d7`). **Batch B1** (the Cloudflare provider and the resumable upload) was
  approved and implemented on 2026-12-19 (§15.10), with the owner's five Cloudflare design corrections; it was
  committed as `9f1316e` and merged into `main` by PR #20 (`f29ad44`); not deployed. **Batch B2** (Worker status
  synchronization, §15.11) was approved with decisions D1–D4 and implemented on 2026-12-19; it is NOT committed, merged
  or deployed, and its migration `20261219104252_Content_VideoStatusSync` is applied to no persistent database. B3 is
  not implemented. No Cloudflare account, credential or paid service has been created or used.
- **In scope (L3.2a):** a Cloudflare Stream provider behind the existing `IVideoProvider`; resumable direct uploads from
  the browser to Cloudflare; status synchronization by the Worker; signed-only videos with a server-side staff preview;
  a cleanup that only reports (dry-run).
- **Out of scope:** webhooks (deferred, A3); deleting anything at Cloudflare (A5); Student playback, signing keys,
  embedded player and its CSP, watermarking (OB-43), concurrent playback limits (OB-44), watch progress and the
  subscription check for paid lessons (milestone D): L3.2b or later, each with its own approval.
- **Master Instruction fit:** video bytes never pass through the API (the browser uploads straight to Cloudflare);
  Cloudflare Stream is the approved provider; access is signed and private from the first upload (A8).
- **Unverified provider facts (⚠):** Cloudflare behaviour quoted here (endpoints, limits, states, token permissions,
  pricing) comes from the assessment, which did not contact Cloudflare. Each ⚠ item is checked against Cloudflare's
  current documentation at the start of implementation, before any code depends on it.

### 15.2 Approved design decisions (owner, 2026-12-19)

| # | Decision | What it means in this code base |
|---|---|---|
| **A1** | **Upload protocol: tus** (resumable), for large uploads. The application limit stays **2 GiB** (D3; `Video:MaxUploadBytes`, default 2,147,483,648 bytes). | Cloudflare's simple direct upload accepts at most 200 MB ⚠, below D3's default; tus removes that ceiling. The API creates the tus upload server-side (Cloudflare needs the file size, `Upload-Length`), so the reservation request gains the file size and the API refuses a file over the limit before calling Cloudflare. No upload-method field: the fake provider speaks tus too (B1, owner approval of 2026-12-19), so Development and the end-to-end tests exercise the browser flow production uses. |
| **A2** | **Browser tus client: `tus-js-client`.** | Approved 2026-12-19: **`tus-js-client` 4.3.1**, pinned exactly, MIT; its `url-parse` resolves to 1.5.10 (versions below 1.5.9 are vulnerable). The client sends no cookie and no CSRF token to Cloudflare (`withCredentials` off); the session goes only to the API's own fake path. |
| **A3** | **Status synchronization: Worker polling only. Webhooks deferred.** | No anonymous endpoint, no webhook secret and no change to the Origin/CSRF middleware (both have no opt-out by design, security-zone §5.2). The manual "Check status" and the page's bounded automatic checks (§14) stay. |
| **A4** | **Worker status changes and their audit events are written atomically by one database function.** | A new SECURITY DEFINER function records the status change (the same rules as `content.record_video_status`) and, only when the status changed, inserts the `content.video_status_changed` audit row in the same transaction. The Worker gets EXECUTE on it and needs **no** table privilege and **no** INSERT on `audit.audit_logs`. See §15.4 for the row it must produce. The API path (manual refresh) is unchanged. |
| **A5** | **Cleanup starts in dry-run only.** | A Worker job reports the provider videos that would be deleted, by reason, as counts. It never calls Cloudflare's delete. No deletion until the owner approves the retention policy and grace periods (§15.7, O1). The provider's delete operation is not implemented in L3.2a. |
| **A6** | **Retention: never delete a video referenced by any content version.** Videos of published or archived versions are kept. | "Referenced" means any `content.version_videos` row, whatever the version's state. The links of submitted, published, archived and withdrawn versions never change (§14 triggers), so every non-Draft version keeps its video. Combined with OB-39 (versions are kept indefinitely), those videos are kept indefinitely at Cloudflare, and their storage is a running cost (§15.5). |
| **A7** | **A separate Cloudflare account for production. Development keeps the fake provider.** | `Video:Provider = Fake` remains the Development and Testing default (the host refuses `Fake` elsewhere). Production uses its own account and credentials; non-production credentials can never reach production data. A non-production Cloudflare account for opt-in manual checks falls under the provisional budget (§15.5); whether it is created is O3. |
| **A8** | **Signed URLs from the start. Staff preview uses an authenticated server-side token flow.** | Every upload is created with the `requiresignedurls` metadata flag (verified 2026-12-19), so no video is ever publicly playable. The existing preview endpoint keeps its authorization (any content permission, class scope, visible version) and asks Cloudflare server-side for a short-lived token (L3.1 `PreviewLifetime`, 10 minutes; the endpoint's required token permission is still unverified ⚠); the browser receives only the tokenized address `https://customer-<CODE>.cloudflarestream.com/<TOKEN>/iframe`, opened in a new tab (`noopener`), so no player CSP is needed yet. A tokenized address is a credential: never stored, logged or audited. Signing keys (self-signed tokens at scale) are L3.2b. |
| **A9** | **Separate API and Worker tokens, each scoped to what it needs.** | API token: Stream **Write** on the one account (create uploads, read status, create preview tokens; the permission is named "Stream Write", not "Edit", verified 2026-12-19). Worker token: Stream **Read** while cleanup is dry-run (status polling only); Write only when deletion is approved. Both are secrets: environment variables or user-secrets only, never `appsettings`, logs or responses. |
| **A10** | **One shared `HttpClient`; no new backend package.** | A singleton `HttpClient` over `SocketsHttpHandler` (with a pooled-connection lifetime) and `System.Text.Json`. No Cloudflare SDK (none exists for .NET), no `Microsoft.Extensions.Http`, no Polly: retries come from the job schedule and the database leases (the OB-61 pattern). |
| **A11** | **Polling: every minute, at most 10 videos per run. An upload becomes Missing only after its upload link has expired plus 15 minutes.** | A recurring Hangfire job (UTC, `Attempts = 0`), claiming at most 10 pending videos with a lease. A provider "not found" or a still-waiting upload before `upload_expires_at + 15 min` changes nothing; after it, the video becomes `Failed` (`Missing`). The rule lives in the shared status mapping (`ChangeOf`, `ContentVideoHandlers.MissingGrace`), so the manual refresh and the Worker agree; implemented in B1. |

### 15.3 The readiness blockers and how the decisions address them

| Blocker (readiness assessment, 2026-12-19) | Resolution |
|---|---|
| Cloudflare's simple upload stops at 200 MB ⚠; D3 allows 2 GiB | **A1** tus; the reservation carries the file size; **A2** `tus-js-client` (approval pending). |
| Webhooks would be refused by the Origin and CSRF checks, which have no opt-out | **A3** no webhooks in L3.2a; nothing in the security middleware changes. A later webhook needs its own security design and approval. |
| No place to record cleanup or polling state (the `content.videos` update trigger allows status columns only) | A new migration adds a separate table for polling claims (and later deletion state); `content.videos` and its trigger stay as they are. **A5** keeps cleanup report-only. |
| The Worker has no grants for videos, status or audit | **A4** the Worker executes two or three SECURITY DEFINER functions only (claim, audited status change, dry-run report); no table privileges. |
| The browser refuses any upload address that is not the API's own | **A2** a separate tus uploader without credentials for Cloudflare; the API-only guard stays for the fake provider; the frontend CSP `connect-src` gains Cloudflare's upload origin ⚠, **pending**: the host is not guessed; it is established by a real non-production upload, and B1 adds no CSP entry. |
| The provider interface has no delete | **A5** not needed in L3.2a; added with the approved deletion. |
| Upload and preview addresses are credentials | **A8** never logged, stored or audited; the L1/F1 redaction covers only the API's own fake path, so the adapter must not log them. |

### 15.4 Design details

- **Upload (B1):**
  - `POST .../upload` gains the file size (`ReserveVideoUploadRequest { version, sizeBytes }`); the API refuses a size
    over the reservation's limit (`400 content.video.too_large`), then creates the tus upload at Cloudflare
    (`POST /accounts/{id}/stream?direct_user=true`, `Tus-Resumable: 1.0.0`, `Upload-Length`, and `Upload-Metadata` with
    `maxDurationSeconds`, `expiry`, the bare flag `requiresignedurls` and `name` = our reservation id; tus metadata
    takes no custom keys, so the id goes in `name`) and records the Cloudflare video id (the `stream-media-id` header)
    and expiry as today. The upload address is the `Location` header (absolute `https`).
  - The response is unchanged (no upload-method field): both the fake provider and Cloudflare speak tus. The address is
    returned once and never stored.
  - The link lifetime is configurable (`Video:CloudflareStream:UploadLifetimeSeconds`, 300–21,600 seconds, default
    3,600) and must cover a slow 2 GiB upload.
  - The browser sends 50 MiB chunks (52,428,800 bytes: Cloudflare's recommendation, a multiple of 256 KiB, at least
    5 MiB; only the last chunk is smaller).
- **Status mapping (B1, used by B2):** `pendingupload` → AwaitingUpload; `downloading`, `queued`, `inprogress` →
  Processing; `ready` → Ready only when `readyToStream` is true and the duration is known (Cloudflare reports -1 until
  then); `error` → Failed (`ProviderError`); not found → Missing, after the A11 grace only. HTTP 401, 403, 429, 5xx,
  timeouts and malformed answers become `VideoProviderUnavailableException` (503, no detail) ⚠.
- **Worker status job (B2):**
  - Every minute; claims at most 10 AwaitingUpload or Processing videos with a provider id, oldest check first, with a
    lease (`FOR UPDATE SKIP LOCKED`), so overlapping or interrupted runs are safe; no Hangfire retries.
  - For each, asks Cloudflare and calls the audited status function (A4). Logs counts only.
  - At 10 per minute the job checks up to 600 videos an hour; a larger backlog only delays updates.
- **The audit row of A4:** the database function must produce the row `EfAuditLog` produces for the API path: action
  `content.video_status_changed`, the version's entity type and id (the video's reservation version), the same change
  fields (`videoId`, `from`, `to`, `failureCode`, `sizeBytes`, `durationSeconds`), actor `null` (the Worker's
  `SystemCurrentUser`), the Worker's correlation id and trace id passed as arguments. Only fixed fields are written, so no
  free text needs redaction. A parity test compares it with an API-written row.
- **Cleanup dry-run (B3):** hourly; a SECURITY DEFINER function returns candidates (no `version_videos` row references
  the video, and it is Abandoned with a provider id, Failed, or a Ready video no version links any more), counted by
  reason in the log. It never lists the Cloudflare account and never deletes.
- **Configuration (placeholders only):**

  ```
  Video__Provider=CloudflareStream
  Video__MaxUploadBytes=2147483648                 Video__MaxDurationSeconds=<D3, default 3600>
  Video__CloudflareStream__AccountId=<ACCOUNT_ID>
  Video__CloudflareStream__CustomerCode=<CODE>        (the <CODE> of customer-<CODE>.cloudflarestream.com)
  Video__CloudflareStream__ApiToken=<SECRET: environment variable or user-secrets only>
  Video__CloudflareStream__UploadLifetimeSeconds=<n>
  Worker: the same section with its own ApiToken=<SECRET>; VideoCleanup (DryRun=true) settings (B3)
  Frontend: CSP connect-src gains the Cloudflare upload origin ⚠ (pending a real non-production upload)
  ```

  The B2 status synchronization has no settings of its own: its limits (10 videos, 5 s per provider call, 40 s per
  run, 5-minute lease, 1-minute re-check) are fixed in code and in the migration's functions (§15.11); only
  `Video__Provider` decides whether it runs (D1).

  The `Video` section rejects unknown keys, so every setting is added to the options class with its validation;
  `Provider = CloudflareStream` requires the account id (32 lowercase hex digits), the customer code (lowercase
  letters and digits), the token (20–200 visible characters) and the upload lifetime at startup; the refusal message
  names the rules, never a value.

### 15.5 Provisional budget (planning only)

- **Ceiling:** USD 10 per month for development and testing, for planning only. Nothing is purchased, activated or
  created; delivery is billed after use. **The production budget needs its own approval.**
- **Assumed prices ⚠:** about USD 5 per 1,000 stored video minutes and USD 1 per 1,000 delivered minutes.
- **What USD 10 covers:** for example 1,000 stored minutes (USD 5) and 5,000 delivered minutes (USD 5); with short test
  clips (1–2 minutes) that is several hundred test videos, or about 80–100 of the Master Instruction's 10–12-minute videos.
- **Cautions:**
  - Cleanup is dry-run (A5), so test videos accumulate; deleting them in a non-production account is a manual step.
  - Cloudflare may count each pending direct upload's `maxDurationSeconds` against the storage capacity until it
    finishes or expires ⚠; with the 60-minute default, a 1,000-minute capacity allows about 16 pending reservations. A
    non-production account should use a lower `Video:MaxDurationSeconds`.
  - The production order of magnitude for planning: 1,000+ videos of 10–12 minutes is about 10,000–12,000 stored
    minutes, about USD 50–60 per month for storage before delivery ⚠. Not approved; for the production budget decision.

### 15.6 Prerequisites (items 3 and 5 met for B1 on 2026-12-19)

1. **Cloudflare account setup by the owner:** a production account (A7) and, if O3 is approved, a non-production one;
   Stream enabled on the chosen plan; two-factor sign-in and at least two administrators; usage alerts. Recorded: the
   Account ID and the customer subdomain.
2. **Scoped credentials (A9):** an API token (Stream Write; Cloudflare has no "Stream Edit", §15.10) and a Worker token
   (Stream Read ⚠) per account, limited to
   that account, stored in the secret manager; never pasted into chat, files or tickets.
3. **Package approval (A2):** met: `tus-js-client` 4.3.1 (MIT), approved 2026-12-19.
4. **Production budget approval** (§15.5) before any production Cloudflare use.
5. **Verification of every ⚠ fact** against Cloudflare's current documentation at the start of B1: done 2026-12-19,
   with five design corrections (§15.10); the facts still marked ⚠ need a real account (§15.10, "Unresolved").
- Not a prerequisite for implementing L3.2a, but for using it anywhere: deploying the L3.1 migration and grants, and the
  new L3.2a migrations and grants, each with its own approval.

### 15.7 Open owner decisions

- **O1, retention and deletion:** which unreferenced videos are deleted (Abandoned, Failed, unlinked Ready), after
  which grace periods, and when deletion is enabled (A5, A6). Until then, cleanup only reports.
- **O2, production budget and plan** (§15.5).
- **O3, a non-production Cloudflare account** for opt-in manual checks within the provisional budget, and its
  `Video:MaxDurationSeconds`. **Deferred (2026-12-19) until the platform is substantially complete (§15.12).** A7 keeps the fake provider for Development; whether real-provider checks happen before
  production is open.
- **O4, `tus-js-client` approval** (A2): resolved 2026-12-19 (4.3.1, MIT, pinned exactly).
- **Later, not blocking L3.2a:** webhooks and their security design (A3); OB-43 watermarking; OB-44 concurrent playback
  limits; Student playback and signing keys (L3.2b); the entitlement check for paid lessons (milestone D).

### 15.8 Implementation sequence (logically complete batches, each its own approval and PR)

| Batch | Content | Depends on |
|---|---|---|
| **B1: Cloudflare provider and resumable upload** | ⚠ facts verified; options and validation; the Cloudflare provider (create tus upload, status, server-side preview token, A10 client, error mapping, no credential in logs); the reservation carries the file size; frontend tus uploader without credentials (the fake provider speaks tus too), Bangla and English text (CSP `connect-src` pending the real host); the A11 grace in `ChangeOf`; tests; docs; and the stale L3.1 status corrections. Authors can upload to Cloudflare, check status and preview. | O4 approved; §15.6 items 1–2 only for the optional manual check |
| **B2: Worker status synchronization** | Migration: polling-claim table, claim function, audited status function (A4); the minute job (A11); proposed `lp_worker` grants (EXECUTE only) and `WorkerGrantsTests`; the audit parity test; docs. | B1 |
| **B3: Cleanup dry-run** | Migration: the candidate report function; the hourly dry-run job; grants; docs. No provider delete. | B2 |
| *Later* | Deletion (after O1); webhooks (after their design); L3.2b playback. | separate approvals |

### 15.9 Test strategy

- **Provider failures:** a stub HTTP handler answers 401, 403, 404, 429 (with `Retry-After`), 5xx, timeouts and
  malformed JSON; each fails closed (503, no detail, nothing attached), and no token or tokenized address appears in a
  log, exception or response.
- **Status transitions:** a table test of every Cloudflare state against every L3.1 status, including `ready` before
  `readyToStream`, a -1 duration, over-limit reports (TooLarge, TooLong), out-of-order and repeated reports, and the A11
  grace (before and after `upload_expires_at + 15 min`).
- **Retries and duplicates:** overlapping Worker runs claim each video once; an interrupted run is recovered by the
  lease; a repeated status report writes one change and one audit row; no Hangfire retries.
- **Audit atomicity and parity:** a failed status write leaves no audit row and the reverse; the Worker's row matches an
  API-written row field by field.
- **Cleanup safety:** dry-run calls no provider operation; videos referenced by any version (Draft, published,
  archived, withdrawn, restored) are never candidates; only ids from our database are considered.
- **Webhook authenticity:** not applicable in L3.2a (A3); the Origin and CSRF tests keep proving that no endpoint is
  exempt.
- **Grants:** exact privilege sets for `lp_api` and `lp_worker`, including the new functions.
- **Frontend:** the Cloudflare upload carries no cookie or CSRF header; resume after an interruption; the CSP allows
  only the configured upload origin; mocked end-to-end tests with a stub tus server.
- **Real Cloudflare:** an optional manual check in a non-production account (if O3 is approved), never in the normal
  test runs.

### 15.10 B1 implementation (2026-12-19; NOT committed, merged or deployed)

- **Approval (owner, 2026-12-19):** `tus-js-client` 4.3.1 pinned exactly (MIT); B1 with the five Cloudflare design
  corrections below; tus support in the fake provider so Development and the end-to-end tests exercise the same browser
  upload flow. Branch `feature/l3-2a-b1-cloudflare-upload` (worktree `Educational-Learning-Platform-l3-2a`), from a
  freshly fetched `origin/main` at `c7f00d7`. No Cloudflare account, credential or resource was used; every Cloudflare
  answer in the tests is a stub.
- **The five design corrections** (Cloudflare's documentation, verified 2026-12-19):
  1. The token permission is **Stream Write** (there is no "Stream Edit"); Stream Read exists (A9).
  2. tus `Upload-Metadata` takes no custom keys: the reservation id goes in **`name`**.
  3. The browser's chunk size is **50 MiB (52,428,800 bytes)**; chunks are at least 5,242,880 bytes, at most
     209,715,200, a multiple of 256 KiB and all the same size except the last.
  4. The staff preview address is **`https://customer-<CODE>.cloudflarestream.com/<TOKEN>/iframe`**; the setting is the
     customer code (`Video:CloudflareStream:CustomerCode`), not a subdomain.
  5. The metadata key is spelled **`maxDurationSeconds`** (Cloudflare's example spelling).
- **Backend:**
  - `ReserveVideoUploadRequest { version, sizeBytes }` (unknown fields refused; `sizeBytes` > 0); the handler refuses a
    size over the video limit before the provider is called (`400 content.video.too_large`, nothing reserved).
  - `IVideoProvider.CreateUploadAsync(videoId, limits, sizeBytes)`; `CloudflareStreamVideoProvider` and its one shared
    `HttpClient` (`CloudflareStreamTransport`: `SocketsHttpHandler`, 5-minute pooled connections, 10 s connect, 30 s
    request timeout, no redirects; A10). It validates the provider's video id (`^[A-Za-z0-9_-]{1,100}$`, the database's
    rule) before using it in a path, accepts only an absolute `https` `Location` and exactly one `stream-media-id`, and
    turns every unexpected answer (401, 403, 404 on create, 429, 5xx, timeouts, malformed or unsuccessful JSON, an
    unknown state, an unexpected token) into `VideoProviderUnavailableException` with a fixed message: no response
    body, address, token or credential reaches an exception or a log.
  - Status mapping as in §15.4; `ready` counts only with `readyToStream`, a known duration (rounded up) and a size.
  - The A11 grace in `ChangeOf`: a Missing report, or a still-waiting upload, fails the video (`Missing`) only from
    `upload_expires_at + 15 minutes`; a processing video still reported as waiting is never failed.
  - The fake provider speaks tus 1.0.0 at `/api/v1/content/video-uploads/fake/{token}`: `HEAD` answers
    `Upload-Offset` and `Upload-Length`; `PATCH` (`Tus-Resumable: 1.0.0`, `Upload-Offset`,
    `application/offset+octet-stream`) appends a chunk under Cloudflare's chunk rules; `409
    content.video.upload_offset_mismatch` for a wrong offset, `400 content.video.invalid_upload_chunk` for a bad header
    or chunk or a chunk past the declared length; the last byte starts processing and spends the token. Session,
    `content.author`, Origin and CSRF (`PATCH`) as before; the token redaction (L1, F1) covers both methods. CORS
    exposes `Location`, `Upload-Offset`, `Upload-Length` and `Tus-Resumable`.
  - `VideoOptions`: `Provider` = `CloudflareStream` (any environment) with `CloudflareStreamOptions` validated at
    startup.
  - Three new error codes (`content.video.too_large`, `content.video.upload_offset_mismatch`,
    `content.video.invalid_upload_chunk`), each with Bangla and English text (API resources and frontend catalogs).
- **Frontend:**
  - `video-upload.ts`: the tus uploader (`tus-js-client`): resumes from the server's offset (`uploadUrl`, never an
    `endpoint`, so it never creates an upload), 50 MiB chunks, retries after 0, 1, 3 and 5 seconds,
    `storeFingerprintForResuming: false` (the address, a credential, is never written to `localStorage`).
  - The API's own fake path gets cookies (`withCredentials`), the page language, a correlation id and the CSRF token,
    and is tried once more after a refreshed session or a renewed CSRF token (the client's rule). A provider address
    (absolute `https`, no credentials in the URL, no fragment) gets no cookie and no header of ours, its answer is
    never read into the error, and it is never retried with the session. Any other address is refused unsent.
  - The reservation sends the file's size; the e2e stub API speaks tus like the API.
  - **CSP not changed:** the Cloudflare upload host is not guessed; until a real non-production upload establishes it,
    the browser cannot reach Cloudflare's upload address (the fake provider is same-API and unaffected).
- **Unresolved, need a real (non-production) Cloudflare account, each before production use:**
  - the browser upload host returned in `Location`, for the CSP `connect-src` (no permissive workaround);
  - the permission the `/stream/{id}/token` endpoint needs (Stream Write is assumed for the API token);
  - what Cloudflare reports for an expired, never-finished upload (404, `pendingupload` or `error`); the A11 grace
    handles all three, but the status table test uses the documented states only;
  - whether the account's plan has any requirement for Stream or direct creator uploads;
  - an end-to-end upload, status and preview against a real non-production account (O3).

### 15.11 Batch B2: Worker status synchronization (implemented 2026-12-19; not committed)

- **Approval (owner, 2026-12-19):** B2 with decisions D1–D4 below. Branch `feature/l3-2a-b2-video-status-sync`
  (worktree `Educational-Learning-Platform-l3-2b2`), from a freshly fetched `origin/main` at `f29ad44`. No Cloudflare
  call is made anywhere in the tests; no migration or grant script was run against a persistent database.
- **Decisions:**
  - **D1 (conditional registration):** the minute job `content-video-status-sync` is registered only when
    `Video:Provider = CloudflareStream`; otherwise the Worker removes it (`RemoveIfExists`), and a run that starts anyway
    returns without polling. Development and unconfigured environments never poll.
  - **D2 (mass-Missing safeguard):** when a run's answers contain at least 3 Missing reports **and** Missing is more than
    half of the answers, none of that run's Missing reports is applied (each video is only marked checked); every other
    answer is applied normally, and the Worker logs a critical, sanitized event (counts only).
  - **D3 (budget):** the whole run at most 40 s; each provider call at most 5 s; the claim at most 5 s and each record at
    most 2 s. A call starts only if the call and every pending record still fit the run. The first provider failure
    (any `VideoProviderUnavailableException` or a call timeout) stops polling; already received answers are recorded,
    the rest keep their claim until the lease ends. Failures are logged as a fixed category
    (`VideoProviderFailure`: `Unauthorized`, `RateLimited`, `ServerError`, `UnexpectedStatus`, `Network`, `Timeout`,
    `MalformedResponse`, `UnexpectedState`, `InvalidVideoId`, `NotConfigured`, `Unknown`), never a body, address or token.
  - **D4 (audit):** the audit row is written against the video's reservation version (`videos.version_id`) with the
    metadata `itemId`, `classId`, `anchorKind`, `anchorId`, `contentType`, `versionNumber` and `traceId`; actor and actor
    role are null; each run creates its own correlation id (32 hex digits) and trace (W3C activity), passed to the
    database function and used in the log scope.
- **Migration `20261219104252_Content_VideoStatusSync`** (SQL only; the EF model is unchanged):
  - Table `content.video_status_checks` (`video_id` PK and FK to `content.videos` `ON DELETE RESTRICT`, `claim_id`,
    `claimed_at`, `checked_at`, `next_check_at`; a check keeps the claim id and its time together). It is outside the EF
    model, as `content.asset_objects` (OB-61).
  - Indexes `ix_video_status_checks_next_check_at` and the partial `ix_videos_pending_status_changed_at` (pending videos
    with a provider id).
  - `content.claim_video_status_checks(p_limit integer)`, `SECURITY DEFINER`, owner `lp_schema_owner`,
    `search_path = pg_catalog, pg_temp`, not executable by PUBLIC: 1–10 AwaitingUpload or Processing videos with a
    provider id whose check is new, due (`next_check_at`) or whose lease (5 minutes) has ended, oldest check first
    (`FOR NO KEY UPDATE OF v SKIP LOCKED`); each gets a fresh claim id.
  - `content.record_video_status_check(video, claim, status, size, duration, failure, at, correlation id, trace id)`,
    hardened the same way: validates every argument (only Processing, Ready, Failed with `ProviderError` or `Missing`, or
    no change); locks the video, then the check row, and returns `LostClaim` unless the claim id still matches (the
    fence); calls `content.record_video_status` internally; inserts the audit row in the same transaction only when the
    status changed; releases the claim and schedules the next check one minute later; returns `Changed`, `Unchanged` or
    `LostClaim`.
  - **Lock order:** the API locks class → item → video; every B2 path locks video → check row, so they cannot deadlock.
- **Grants (PROPOSED, not deployed):** `grant-g1-6-worker.PROPOSED.sql` gives `lp_worker` EXECUTE on the two new
  functions only; the Worker has no privilege on `content.videos`, `content.video_status_checks`, `audit.audit_logs` or
  `content.record_video_status` (refused if found). `grant-m1-api.PROPOSED.sql` lists the two functions as approved
  definer functions and grants `lp_api` nothing new. Both scripts count fourteen approved definer functions.
- **Code:** `Application/Content/Videos/StatusSync/` (`IVideoStatusSyncStore`, `SyncVideoStatusesHandler`,
  `VideoStatusSyncSettings` validated at startup); `Infrastructure/Content/VideoStatusSyncStore.cs` (SQL calls only);
  `Infrastructure/Hosting/VideoStatusSyncJob.cs` (no Hangfire retries; sanitized failures). The status mapping and the
  15-minute Missing grace are L3.1/B1's `ChangeOf`, unchanged.
- **Limitations (documented, no timeout invented):** a video that stays Processing at the provider and never reaches a
  terminal state is checked every minute indefinitely; at 10 per minute a backlog only delays updates; a video
  suppressed by D2 is checked again a minute later and stays suppressed while the condition holds.
- **Backup verification fix (same batch):** `database/scripts/backup/inventory.sql` now applies its varchar IN-list
  rewrite to trigger WHEN conditions as well (L3.1's `trg_versions_video_ready` was re-rendered after a restore, so
  `BackupRestoreVerificationTests` failed on `main`); a regression test covers a trigger WHEN condition.

### 15.12 Cloudflare Stream deferred; the fake provider for development and tests (2026-12-19)

- **Owner decision (2026-12-19):** paid Cloudflare Stream storage is deferred until the platform is substantially
  complete. The account's Cloudflare Images & Stream **$0/month plan** is active, but **no Stream storage has been
  purchased**. No real Cloudflare upload or API call is made, and **O3 is not approved**: it needs its own explicit
  approval before any execution.
- **Development and tests use the fake provider** (`FakeVideoProvider`, in memory, no network, no credential):
  - the API's `appsettings.Development.json` sets `Video:Provider = Fake`; every other environment has no provider
    and every provider operation fails closed (503); the fake provider is refused outside Development and Testing;
  - the Worker sets no provider anywhere, so its status job is never registered and never polls (D1); in
    Development the status changes through the API's refresh (the editor's own checks);
  - the browser runs the same tus upload as with Cloudflare (50 MiB chunks, Cloudflare's chunk rules) against the
    API's fake endpoint, and the upload ends Ready after `Video:Fake:ProcessingSeconds`;
  - a restart of the API forgets every fake video: a pending video then reports Missing and fails (Missing) after
    its upload address expired plus 15 minutes; a Ready video keeps its status but its preview answers 503.
- **Automated coverage without Cloudflare** (integration tests on disposable databases, the fake provider and stubbed
  Cloudflare answers): reservation, the resumable upload, processing, Ready, Failed (`ProviderError`, `Missing`,
  `TooLong`; a too-large size is refused at reservation), the status refresh, one audit row per change, the Staff
  preview (the fake provider returns a placeholder address) and the Worker's synchronization (claims, fencing, D2,
  D3, audit parity). The Cloudflare provider itself is tested only against stubbed HTTP answers.
- **Guard added with this deferral:** a non-empty `Video:CloudflareStream:ApiToken` in any loaded
  `appsettings*.json` file stops the API or the Worker, whatever the provider and even when an environment variable
  (empty or not) or user-secrets overrides it. A test checks
  the shipped API and Worker files: Development is Fake without any Cloudflare setting, and no file holds a token.
- **The switch to Cloudflare Stream (when O3 or production is approved)** is configuration only, in the API and the
  Worker: `Video__Provider=CloudflareStream`, `Video__CloudflareStream__AccountId`, `__CustomerCode`, `__ApiToken`
  (environment variable or user-secrets; the API's token Stream Write, the Worker's own token Stream Read, both limited
  to the one account) and, for a test account, low `Video__MaxUploadBytes` / `Video__MaxDurationSeconds`
  (`.env.example` lists the keys). **Manual steps that remain:**
  1. the owner's approval of O3 (or of production use, O2) and the purchase of Stream storage;
  2. the Cloudflare account set-up and the two scoped tokens (§15.6), stored in the secret manager;
  3. a **separate non-production database** with every migration up to `20261219104252_Content_VideoStatusSync` and
     the Hangfire schema, and without fake-provider videos (video rows do not record their provider; a Worker
     polling Cloudflare would report the fake ids Missing). **The L3.1 and B2 migrations and the PROPOSED grant
     scripts are not deployed to any persistent database;**
  4. the frontend CSP `connect-src` gains the exact Cloudflare upload origin observed in O3 (Report-Only in the
     development server; enforced in a production build);
  5. the manual deletion of test videos in the Cloudflare dashboard (deletion waits for O1);
  6. the O3 checks of §15.10 "Unresolved" and the readiness checklist (expired uploads, preview token permission,
     upload host, end-to-end).

## 16. L3.2b-1 Student Video Playback (implemented 2026-12-19; on `feature/l3-2b-1-student-video-playback`; not committed)

### 16.1 Status and scope

- Worktree `Educational-Learning-Platform-l3-2b1`, branch `feature/l3-2b-1-student-video-playback`, from `main` at
  `35bb93a` (PR #22 merged). **Not committed, pushed, merged or deployed.** No migration, no grant change, no Cloudflare
  call, nothing purchased. Development and tests use the fake provider (§15.12).
- In scope: Students see published video lessons in their approved classes and, with an active entitlement, get a
  short-lived address to watch the published version's video. Out of scope: signing keys, an embedded player and its
  CSP (`frame-src`), the R2 guard, OB-3/OB-17, OB-43 (watermarking), OB-44 (concurrent playback limits), watch progress.

### 16.2 Owner decisions (2026-12-19)

- **P1:** playback reuses the provider interface (`IVideoProvider.CreatePreviewAsync`) and, at Cloudflare, the token
  endpoint already used for the staff preview; no signing keys. The fake provider serves development and tests.
- **P2:** an address lives **10 minutes**, passed to the provider as the token lifetime (Cloudflare: the token's
  `exp`). It is a constant (`StudentVideoPlaybackHandlers.PlaybackLifetime`), like the staff preview's
  `PreviewLifetime`: a setting would have needed a new Application options type and its validation for one value, so
  it was not added (P2 allowed this).
- **P3:** the browser opens the address in a **new tab** (`target="_blank" rel="noopener noreferrer"`); no iframe, no
  `frame-src` change.
- **P4:** OB-7 (b) is preserved: a video is **never** a free preview. The designation (`content.items.is_preview`)
  never unlocks a video, in the list, the reader or playback, even if it were stored; `ISubscriptionEntitlements`
  (`NoSubscriptionEntitlements` until milestone D) is unchanged, so no Student plays a video before D.
- **P5:** 5 requests per Student per video and 20 per Student per minute, through the existing keyed fixed-window
  limiter (`HashedKeyRateLimiter`; settings `RateLimiting:VideoPlaybackPerVideo` / `VideoPlaybackPerStudent`); `429
  rate_limit.exceeded` with `Retry-After`; each issued address audited with metadata only; violations recorded as
  security events; `Cache-Control: no-store`; the address, token and secrets never stored or logged.

### 16.3 Rules as implemented

- **Listing and reading:** `GET /api/v1/me/content` and `GET /api/v1/me/content/items/{itemId}` include published
  video lessons (`contentType` `Video`; the text is the title and description; `kind` is `Note`; `files` empty). Access
  is `Subscribed` or `Locked`, never `Preview`; a locked video is `403 content.subscription_required` with nothing of
  its text. The video's ids and status are never sent to a Student.
- **`POST /api/v1/me/content/items/{itemId}/video-playback`** (`StudentOnly`, CSRF; `docs/api/README.md`), checked
  in this order, the C.2 chain first:
  1. approved class access and a visible, published **video** lesson (`404 content.item.not_found`: random id, draft,
     withdrawn, archived, hidden anchor, other class, a text note, a Student without approved classes);
  2. an active entitlement for the lesson's class (`403 content.subscription_required`; a preview designation changes
     nothing);
  3. the **published** version's video is `Ready` with a provider id (`422 content.video.playback_not_ready`); a newer
     draft version's video is never played;
  4. the provider, within the staff preview's timeout (`503 content.video.provider_unavailable`; also with no
     provider configured).
  Only then is the success audited and the address returned.
- **Rate limits:** checked in the endpoint, after authentication and CSRF (the rate-limiting middleware runs before
  authentication). The per-Student limit is taken first, so every request counts against it; then the per-lesson
  limit. A refused request runs nothing else.
- **Audit:** `content.video_playback_issued` (Success; actor the Student, entity the content item, time; no metadata
  beyond the audit writer's `traceId`, no changes). `content.video_playback_rate_limited` (Failure; metadata `rule` =
  `per_student` or `per_video`), written at most once per Student, rule and window, so a burst does not flood the log.
  A refused request (404/403/422/503) is not audited. The address is in no audit row, log, metric or table.
- **Frontend:** in a topic's lessons, videos form their own group (play icon); a locked video shows only its title. The
  video lesson page shows the description and a "Play video" button with loading, locked (the C.2 needs-a-subscription
  page), not ready, too many requests, service unavailable and error states, in Bangla and English. A real provider's
  address is a link that opens a new tab, with its expiry time, only when it is `https:` on a Cloudflare Stream
  customer host (`customer-<code>.cloudflarestream.com`, default port, no credentials; defense in depth); the fake provider's address is a placeholder ("the
  development video service has nothing to play"), never a link.

### 16.4 Tests

- Integration (`VideoContentApiTests`, disposable Testcontainers): the list and reader show a video only as
  `Subscribed`/`Locked` (preview designation stored by SQL is ignored); a fresh 10-minute address per request, audited
  with metadata only, the address absent from audit rows and captured logs; `no-store`; the 404 cases above, Staff
  `403`, anonymous `401`; the published version's Ready video only (a draft v2 with a pending video still plays v1;
  `Processing` and a removed link are `422`); provider unavailable `503` and nothing audited; 5 per lesson and 20 per
  Student, `429` with `Retry-After`, each violation recorded once; CSRF refused before anything runs.
- Host startup (PR #22 review Low 1, `WorkerHostTests`): a Cloudflare token in an appsettings file stops the Worker at
  `StartAsync`, also when another source overrides it; a token from another source passes the startup validation.
- Frontend: unit tests (video parsing, the POST route, the error mapping, the openable-address rule, the Video group,
  messages in both languages); mocked E2E `student-video.spec.ts` (both languages, desktop and mobile: list, locked,
  placeholder, new-tab link with no iframe, not ready, 429, 503, the locked reader, no console errors).

### 16.5 Limits and what remains

- The limiter is in memory, per API instance (as every existing limit); several instances would each allow the limits.
- No Student plays a video until milestone D supplies entitlements; with the fake provider nothing plays at all.
- Before real use: O3 (or production, O2) approval and Stream storage (§15.12); an O3 check that Cloudflare
  refuses an address after its `exp`; signing keys and an embedded player (with its CSP) only if the owner decides so;
  OB-43 and OB-44 stay open.

## 17. L7a Student Results and Progress (implemented 2026-12-20; merged into `main` by PR #24 at `2cfb516`)

The first slice of L7 (module roadmap §1). The owner approved it on 2026-12-20 with decisions D1–D6:
- **D1:** practice quizzes and tests only. There is no lesson-reading or video-watching tracking.
- **D2:** the latest counted attempt sets the progress. The full attempt history stays available.
- **D3:** MCQ and CQ scores stay separate.
- **D4:** coverage and accuracy only. There are no invented mastery labels or thresholds.
- **D5:** Students see their own results with approved class access, without a subscription. The attempt-detail
  endpoints keep their entitlement checks.
- **D6:** reads use EF Core `AsNoTracking` projections, with no Dapper and no new package. This replaces the roadmap's
  "Dapper read models" for this slice.

### 17.1 Rules as implemented

- **Who and where:**
  - The Student is the session's user.
  - The classes are the Student's current approved classes, resolved on every request (`StudentClassScope`) and
    applied to every read.
  - A class outside them is `404 academic.class.not_found`.
  - When a class is revoked, its progress and history disappear immediately; nothing is deleted.
- **What counts:**
  - A practice quiz counts as attempted when it has a submitted attempt; a test, when it has a finished attempt
    (submitted or expired).
  - The latest one counts: by submission time for quizzes, by finish time for tests. It is the latest, not the best.
  - Attempts past their deadline are finished first, through the existing audited path (`StudentTestHandlers`).
- **Release:**
  - A test adds its numbers only once its results are released (`TestSchedule.ResultsReleased`). Until then it counts
    as `awaitingResults`.
  - An MCQ-only test is released when its window closes. A test with CQs is released only by the explicit release,
    which needs every CQ graded.
  - Ungraded or unreleased CQ marks are never shown.
- **Separate scores:** MCQ correct counts and CQ marks are separate fields, summed separately.
- **Coverage:**
  - Only Published quizzes and tests whose anchor is visible count. Visible means the C.1a rules (Published, not
    deleted, an Active edition, a translation in the Student's chain), for the anchor and every ancestor.
  - A test counts once its window has opened.
  - An archived item, or one below a hidden node, leaves the coverage. Its attempts stay in the history.
- **Roll-up:**
  - Each item counts for its anchor and every ancestor: subtopic → topic → chapter → subject → class.
  - Subtopics are not separate rows; their items count for their topic.
  - Class-anchored items count for the class only.
- **Output:** raw counts only, never a percentage. The frontend computes coverage (attempted ÷ available) and accuracy
  (correct ÷ questions). It never shows a value without a denominator.
- **Never sent:** question text, options, keys, explanations, model answers, grader comments or the Student's answers.
  Every response is `no-store`.

### 17.2 Implementation

- **Application:**
  - `Assessment/Progress/` holds:
    - `IStudentProgressReadQueries` (published quizzes and tests of the classes; the history page);
    - `StudentProgressCalculator`, the pure aggregation (`PracticeTally`, `TestTally`);
    - `StudentProgressHandlers`;
    - `StudentAttemptListRequestValidator`.
  - `Academic/IAcademicTreeReader.cs` adds `IVisibleClassTreeReader`: the whole visible tree of one class in one read,
    uncached.
  - `StudentTestHandlers.FinishExpiredAttemptsAsync` is now `internal`, so the progress reads reuse it.
- **Infrastructure:**
  - `AcademicTreeReader` implements `IVisibleClassTreeReader` with its existing private visibility predicates: four
    queries, one per level.
  - `Assessment/StudentProgressPersistence.cs`: the history pages both attempt kinds together in SQL (`UNION ALL` of
    keys ordered by start time, then id). It then loads only that page's rows, MCQ counts, CQ totals and titles.
  - The published quizzes and tests are projected to the columns progress needs (class, anchor columns and, for tests,
    the window). Each test also gets an `EXISTS` for a CQ question and its explicit release time, all in one statement
    per kind. Texts and question rows are not loaded. The projected `ProgressTest` uses the same release rule as
    `TestRow` (`TestSchedule.ResultsReleased`).
  - The latest results reuse `IQuizAttemptReadQueries.GetStatesAsync` and `ITestAttemptReadQueries.GetStatesAsync`.
  - No migration: the existing indexes on the Student and class ids are used.
- **API:** `StudentProgressController` serves `GET /api/v1/me/progress`, `GET /api/v1/me/progress/classes/{classId}`
  and `GET /api/v1/me/attempts` (`docs/api/README.md`, "Student results and progress").
- **Frontend:**
  - `features/student-progress/` (api, schemas, queries, labels, components).
  - The Student dashboard shows one card per approved class, replacing the empty state.
  - `/student/progress` has a class chooser, the subject → chapter → topic breakdown and the attempt history. The
    history has kind filters and paging, and each attempt links to its existing attempt page.
  - Navigation has "My progress". Messages live in `messages/{en,bn}/studentProgress.json`.
  - Headings never skip a level going down. Each subject's `<summary>` holds only its name, and its totals follow as a
    group named after the subject, shown while collapsed. Totals in the tree use plain labels, not headings.
  - A test with only CQs shows its CQ marks and no MCQ line, in the history and in the totals.

### 17.3 Tests

- **Integration** (`StudentProgressApiTests`, against a disposable database):
  - the latest attempt is counted, not the best, and in-progress attempts are not results;
  - roll-up through the tree;
  - an MCQ-only test is hidden until its close;
  - a CQ test is hidden even when closed and fully graded, until the release; then MCQ and CQ appear separately;
  - history order, filters and paging;
  - an archived quiz and a hidden topic leave the coverage but keep their history;
  - another Student without an entitlement sees the coverage but not the first Student's attempts;
  - out-of-scope and revoked classes return 404;
  - no approved class gives empty answers;
  - Staff get 403, anonymous callers 401, invalid requests 400;
  - every response is `no-store` and contains no question content.
- **Unit:**
  - `StudentProgressCalculatorTests`: roll-up, class anchors, hidden anchors, release gating, MCQ and CQ apart, tests
    not yet open, kind parsing, and the projected test's release rule matching `TestRow`'s in every case;
  - frontend `tests/unit/student-progress.spec.ts`, including the result display for tests with only CQs.
- **E2E:** the mocked spec `tests/e2e/student-progress.spec.ts` runs in both languages, on desktop and mobile. The
  stub's numbers are seeded, not computed.

### 17.4 Interpretations to confirm and remaining work

- **Interpretations (confirmed by the owner, 2026-12-20):**
  - "Available" includes quizzes and tests the Student can see but cannot take yet without a subscription. They are
    listed as locked, like the existing lists.
  - A test counts as available once its window opens.
  - The class breakdown is a path segment (`/me/progress/classes/{classId}`).
- **Not in L7a:**
  - lesson and video tracking (D1);
  - mistakes and revision (L8);
  - the L9 dashboard aggregations (continue watching, upcoming tests);
  - analytics (G5).

## 18. L8a My Mistakes and Revision Practice (implemented 2026-12-20; on `feature/l8a-mistakes-revision`; not committed)

The first slice of L8 (module roadmap §1). The owner approved it on 2026-12-20 with decisions 1–9:
1. A mistake is created when a Student answers an MCQ incorrectly in any eligible submitted attempt.
2. Mistakes are tracked per question edition (version).
3. A mistake is resolved by a correct answer to that same version in a later eligible attempt. Repeated wrong answers
   update the existing mistake; there are never duplicate unresolved records.
4. Test mistakes stay hidden until the test's results are released.
5. Questions reserved for tests never appear in revision practice.
6. Revision follows the practice-quiz access rules: approved class, entitlement, and the free-preview exception.
7. Both the mistake log and revision practice are in this milestone.
8. No spaced-revision scheduling.
9. MCQ only; no CQ.

### 18.1 Rules as implemented

- **Derived, not stored:** mistakes are computed on every read from the immutable graded answers (quiz
  `attempt_questions`, test `test_attempt_answers`, `revision_attempt_questions`). There is no mistake table, so:
  - there is one record per (version, class) by construction (decision 3), with `wrongCount` the number of wrong
    answers;
  - the release rule applies automatically (decision 4): a test's answers are read only when the attempt is finished
    and the test is released (explicit release row, or closed with no CQ question), the same rule as
    `TestSchedule.ResultsReleased`;
  - nothing needs a backfill, and existing attempts count from the start.
- **Eligible answers:** MCQ answers with a grade, in a submitted quiz attempt, a finished (submitted or expired) and
  released test attempt, or a submitted revision. An unanswered question graded incorrect counts as wrong. CQ answers
  (empty option order, no grade) never count.
- **Open or resolved:** open when the latest eligible answer of the version is wrong. Answers at the same instant count
  as wrong first (a tie never resolves a mistake). `resolvedAt` is the first correct answer after the latest wrong one.
- **Revision availability** (open mistakes only; the summary's `revisable` counts `Available`):
  - `Unavailable`: the item is not in the class's practice pool (the L5 pool: Published McqQuestion of an Active item on a
    visible anchor, never reserved for tests; decision 5);
  - `Updated`: the pool holds a newer version of the item (decision 2: the old version cannot be practised);
  - `Locked`: no active entitlement for the class and the Student did not meet the version in a quiz or test that is a
    free preview now (decision 6);
  - `Available` otherwise.
- **Revision attempts:**
  - one InProgress revision per Student and class (a partial unique index; starting again resumes it, and a concurrent
    start loses and resumes the winner's);
  - `questionCount` 1–50: a random selection of the `Available` mistakes (fewer if fewer exist), options shuffled, versions
    pinned and locked `FOR SHARE` while starting (`409 assessment.revision.questions_changed` if one changed);
  - nothing available: `403 content.subscription_required` when some are `Locked`, else
    `422 assessment.revision.no_questions`;
  - graded on submission under a row lock with the practice-quiz rules (`QuizSelection.IsCorrect`), once; the key and
    explanations only once submitted; the answers then feed the mistakes.
- **Access:**
  - the log and the summary need only the approved class (the Student's own results, like L7a D5);
  - starting a revision, and reading or submitting one in progress, also need the entitlement, or every question
    preview-sourced (the free-preview exception);
  - a submitted revision needs only the approved class; a revoked class's revisions are `404`.
- **Never in the log:** options, keys, explanations or the Student's answers. Every response is `no-store`.

### 18.2 Implementation

- **Domain:** `Assessment/RevisionEntities.cs` (`RevisionAttempt`, `RevisionAttemptQuestion`, `RevisionRules`).
- **Database:** migration `20261220130718_Assessment_Revision` (schema `assessment`):
  - `revision_attempts` (status, `question_count` 1–50, status fields, a unique InProgress index per Student and class);
  - `revision_attempt_questions` (one row per position, unique item per attempt, composite FK to `content.versions`);
  - triggers: no delete or truncate; an attempt starts InProgress and is submitted once with every answer and a matching
    correct count; each question is answered once while InProgress; a new question must be a Published McqQuestion of
    an Active item of the attempt's class, not reserved, previously answered wrongly by the Student in an eligible
    attempt, with a permutation of the version's options;
  - the Down migration refuses while revision attempts exist.
  - `grant-m1-api.PROPOSED.sql`: SELECT, INSERT and UPDATE column grants for the two tables, no DELETE (PROPOSED, not
    deployed).
- **Application:** `Assessment/Mistakes/` (`IStudentMistakeReadQueries`, `IRevisionAttemptRepository`,
  `IRevisionAttemptReadQueries`, `MistakeAvailability`, `StudentMistakeHandlers`, `StudentRevisionHandlers`,
  validators). `Assessment/Attempts/AttemptQuestionView.cs` is the question view shared with practice quizzes
  (extracted from `StudentQuizHandlers`, unchanged behaviour).
- **Infrastructure:** `Assessment/StudentMistakePersistence.cs`: one SQL statement for the mistakes (`UNION ALL` of the
  three answer sources, then per-version totals, latest answer and latest wrong answer); the revision repository and
  reads mirror the practice-quiz ones.
- **API:** `StudentMistakesController` (`docs/api/README.md`, "Student mistakes and revision practice (L8a)"); Bangla
  and English problem texts for the five revision error codes.
- **Frontend:**
  - `features/student-mistakes/` (api, schemas, queries, labels, components);
  - `/student/mistakes`: class chooser (kept in `?class=`), open, resolved and revisable counts, a revision starter (or
    resume), and the mistake log with Open, Resolved and All filters and paging; each mistake links to the attempt
    where it was last made and says why it cannot be practised;
  - `/student/revision-attempts/[attemptId]`: answering and the graded result, reusing the practice-quiz form and
    result (`AttemptAnswerForm`, `GradedAttempt`, extracted with identical markup);
  - navigation has "My mistakes"; messages in `messages/{en,bn}/studentMistakes.json`.

### 18.3 Tests

- **Integration** (`StudentMistakesApiTests`, disposable database):
  - one mistake per version across repeated wrong answers, `wrongCount`, newest first, stems only;
  - revision start, resume, no key before submission, submit once (409 after); a correct answer resolves, a wrong one
    keeps it open with the revision as its latest source; a later correct quiz resolves, a later wrong quiz reopens;
  - a corrected question is `Updated` and a reserved one `Unavailable`; then `422`;
  - an MCQ-only test is hidden until it closes; a test with a CQ is hidden after the close and the grading until the
    explicit release; a CQ is never a mistake; reserved test questions are `Unavailable`;
  - the free-preview exception lets an unsubscribed Student revise; when the preview ends the log stays and the revision
    needs a subscription (403) until an entitlement is granted;
  - another Student sees nothing; outside and revoked classes are 404; Staff 403; anonymous 401; validation 400;
  - the database refuses a reserved question, a version never answered wrongly, deletes, a second submission and
    rewriting an answer.
  - `MigrationSafetyTests`: the migration rolls back without its tables or functions and is reapplied; `ApiGrantsTests`:
    the two tables' column grants and no DELETE.
- **Unit:** `MistakeRulesTests` (availability and validators); frontend `tests/unit/student-mistakes.spec.ts`.
- **E2E:** the mocked spec `tests/e2e/student-mistakes.spec.ts` (both languages, desktop and mobile). The stub's mistakes
  are seeded, not derived.

### 18.4 Confirmed interpretations and remaining work

- **Interpretations (confirmed by the owner, 2026-12-20):**
  - an unanswered question graded incorrect counts as a mistake;
  - a mistake belongs to the class of the attempt in which it was made;
  - the log needs only the approved class, like L7a; revision needs an active entitlement or the applicable
    free-preview exception (the practice access rules);
  - an `Updated` mistake stays open (the Student cannot practise that version again); answering the new version
    correctly does not resolve it.
- **Not in L8a:** spaced-revision scheduling (decision 8); CQ mistakes (decision 9); mistakes by subject or chapter.
- **Independent review of `9450f78` (2026-12-21) and the owner's decisions on it:**
  - *Finding 1 (fixed):* starting a revision again resumed an InProgress revision without the access check of reading
    it; both resume paths (including the one after losing a concurrent start) now use that check, so a lapsed
    entitlement or ended preview gives 403 `content.subscription_required` on start too.
    The concurrent-start path has no dedicated race test; it uses the same helper as the tested resume path.
  - *Finding 4 (fixed as defence in depth):* the free-preview exception counts a quiz or test only while it is
    Published. Archiving or unpublishing already clears the flag, and `ck_quizzes_preview_published` /
    `ck_tests_preview_published` refuse a preview flag on any other status, so the case could not occur.
  - *Finding 5 (fixed):* every step of the mistake query is per version and class.
  - *Known limitation (finding 2, accepted):* an InProgress revision never expires and cannot be discarded. While it
    is inaccessible (for example the entitlement lapsed), it blocks a new revision of that class until access is
    restored. Expiry, discard or replacement are for future consideration.
  - *Accepted behaviour (finding 3):* the questions are fixed when a revision starts, like a quiz attempt; a later
    reservation for a test or hiding does not change an already started revision.
