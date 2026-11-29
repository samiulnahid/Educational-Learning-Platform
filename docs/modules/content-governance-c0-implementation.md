# C0 Content Governance — Implementation Notes

Status: **implemented 2026-11-28/29; committed and pushed as `52532ae` (2026-11-29); migration applied to the
development database on 2026-11-29.** The approved design, owner decisions and rulings are in
[content-governance.md](content-governance.md) (OB-36(c), OB-37(a), OB-38(a), OB-39(a), OB-40(a), G1–G8, C1–C5, the
corrected decision model and the §6 read rules); its §7 summarizes the result, and the operational record (backup,
migration, API start) is in PROJECT_STATUS "C0: Content governance". This file records what was built and where.

Not in C0 (unchanged): Student content endpoints and Student lesson access (OB-7), file storage (OB-61), OB-3, OB-17.

## Backend

| Layer | Location |
|---|---|
| Domain | `Domain/Content/` — enums, the four mapped read models (private setters), `TextNoteText` (trim + NFC; title ≤ 200, body ≤ 50,000, decision text ≤ 2,000) |
| Contracts | `Contracts/Content/ContentContracts.cs` |
| Application | `Application/Content/` — `ContentWorkflowPolicy` (transitions, §6 `CanSee`, independence, strict enum parsing, tokens), `ContentCommands` (class lock → item lock → change → commit/rollback), item and version handlers, validators, errors, audit events; `Application/Academic/IAcademicAnchors.cs` |
| Infrastructure | `Infrastructure/Content/ContentItemRepository.cs` (ordered SQL writes), `ContentReadQueries.cs` (EF projections; §6 in SQL; I-12 reader `GetVisiblePublishedAsync`; `ContentAcademicReferenceCheck`), `Infrastructure/Academic/AcademicAnchors.cs`, `Persistence/Configurations/Content/` |
| API | `API/Controllers/V1/Content/ContentItemsController.cs`; error texts in `ErrorMessages.resx` / `.bn.resx` |
| Permissions | `content.author` (…112), `content.review` (…113), `content.withdraw` (…114), group `content`, delegable to AcademicAdmin only |

### Migration `20261128151522_Content_Initial`

Schema `content`: `items`, `versions`, `text_note_translations`, `version_decisions`; the three permissions and their
AcademicAdmin eligibility rows. The SQL part (`20261128151522_Content_Initial.Sql.cs`) adds what EF Core cannot model:

- composite keys: decision `(version_id, author_id) → versions (id, author_id)` with `CHECK actor_id <> author_id`
  (I-11 for every role); write-once `approval_decision_id`, `revision_decision_id` and the restore reference as
  `(decision, id, constant kind) → version_decisions (id, version_id, kind)`; a source version of the same item;
- the published pointer: `DEFERRABLE INITIALLY DEFERRED` FK `(id, published_version_id, 'Published') → versions
  (item_id, id, state)`, plus the deferred constraint triggers `trg_items_consistency` / `trg_versions_consistency`
  (a Published version is the pointer; an Archived item has no Draft, Submitted or Published version);
- partial unique indexes: one Published and one open (Draft/Submitted) version per item, one review outcome per version;
- row triggers: transition whitelist with the columns each transition may change (a Draft row is rewritten unchanged
  on every translation save so its token moves), immutable and write-once columns, submit needs a translation in the
  snapshotted required language, translations change only while the version is a Draft (`FOR SHARE`), decisions are
  append-only and only for a version in the matching state, only the author archives a version, an item's class is
  its non-deleted anchor's class, new versions only on Active items (`FOR SHARE`), no deletes or truncates;
- `Down` drops all of it, removes grants of the three permissions, and drops the schema.

Verified first against disposable PostgreSQL 18.6 Testcontainers on loopback (up, down to F4, up again, and the
idempotent script twice). Applied to the development database on 2026-11-29 with `npm run db:migrate`, after the
verified backup `learning_platform-pre-C0-20261129T113312Z.dump` (SHA-256 `1bb8625b8b2154534539138e6a37c9c71130ab25163f3788502b399adb312dd7`); read-only checks afterwards found 10 migrations,
the `content` schema with its four tables and the three permissions, and no change outside `content`.

## Frontend

`src/features/content/` (API client, runtime schemas, queries, labels, server routes, components) and the routes
`/admin/content/{class|subject|chapter|topic|subtopic}/{anchorId}` and `/admin/content/items/{itemId}`. Every route
needs one content permission (otherwise the localized 404 page). Entry links appear on the academic class and node
pages for holders of a content permission. Messages: `messages/{bn,en}/content.json`; permission and audit labels in
`roles.json` and `audit.json`; the audit filter knows the 11 `content.*` actions and the two entity types.

**Markdown:** `react-markdown` pinned to exactly `10.1.0` (78 new MIT/ISC packages, none changed or removed; the
`npm audit` result is the same 10 moderate dev-tooling advisories as before). The only renderer,
`components/markdown-preview.tsx`, uses `skipHtml`, the allowlist `p h1–h6 strong em ul ol li blockquote code pre a
br hr` with `unwrapDisallowed`, a URL transform that keeps only absolute `http:`, `https:` and `mailto:` URLs, and
links with `rel="noopener noreferrer nofollow"` and no `target`. No `rehype-raw`, no `remark-gfm`, no images, no raw
HTML injection.

## Known limitations (documented, not defects)

- **Entry for content-only roles:** the way to an anchor is the academic administration pages, which need
  `academic.manage`. A role with only content permissions can open content pages by URL but has no navigation to them.
  A content-scoped anchor picker would be a separate, small change.
- **L1 soft delete:** the database keeps content's foreign keys to academic nodes, but L1 deletes are soft. The
  `IAcademicReferenceCheck` refuses deleting a referenced node (`academic.node.referenced`); the database does not
  re-check a soft delete made by hand.
- **Default-language snapshot** uses the cached localization settings (up to 60 seconds behind a change), as approved
  in C1.
- **Whitespace classes:** .NET and PostgreSQL agree for the realistic cases; an exotic code point that one treats as
  whitespace and the other not would be refused by the database CHECK (a `500`, nothing stored).
