# Content Governance, Question Bank and Video Security (Learning & Content, L2–L9; Business Vision Expansion, 2026-11-19)

**Status: planned, not implemented. Design proposed, awaiting approval.**
- **Business rules:** [MASTER_INSTRUCTION.md](../MASTER_INSTRUCTION.md) Part 22.9–22.10.
- **Boundary:** [business-modules.md](../architecture/business-modules.md) §2.3.
- **Invariants:** I-11–I-13.
- **Scope:** student-facing educational content of L2–L9. The **academic structure** (L1: classes, subjects, chapters,
  topics, subtopics) keeps its implemented lifecycle (Draft, Published, Archived; `academic.manage` and
  `academic.publish`). Whether structure changes also need independent review is OB-37.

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
  - The item then shows nothing, or the previous approved version if policy allows (OB-40).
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

**Recommendation: (c), decision OB-36.**
- The permissions decide **what** a user may do; class scope decides **where**; the independence rule decides **who
  else**.
- Approve and publish happen in one step ("Approved & Published") by the reviewer, unless OB-38 separates them.
- SuperAdmin is also bound by the independence rule.

**Permission catalog impact:** the new content permissions would join the catalog (seeded by a migration, checked at
startup, delegable to AcademicAdmin) when L2 starts. This is not part of S4.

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

## 6. Open decisions (owner approval required)

| # | Decision |
|---|---|
| OB-36 | The reviewer model: (c) scoped permissions plus database-enforced reviewer ≠ author, with an optional assignment queue (recommended) |
| OB-37 | Whether L1 academic-structure changes also need independent review |
| OB-38 | Whether "approve" and "publish" are one step or separate permissions |
| OB-39 | How many superseded published versions are kept, and for how long (retention) |
| OB-40 | Emergency withdrawal: who may do it, and whether the previous approved version is restored automatically |
| OB-41 | The duplicate-detection approach and threshold for questions |
| OB-42 | Exam randomization rules, and re-grading after corrected answer keys |
| OB-43 | The watermarking approach (visible or forensic, depending on provider capability) |
| OB-44 | Concurrent playback limits |
