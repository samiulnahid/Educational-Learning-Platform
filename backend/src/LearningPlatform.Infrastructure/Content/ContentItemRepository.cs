using LearningPlatform.Application.Content;
using LearningPlatform.Domain.Content;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Content;

/// <summary>
/// The content writes (C0) as explicit SQL statements, run one by one in the caller's transaction and in the order
/// given (never batched by change tracking), because the database checks some invariants immediately (the partial
/// unique indexes, the state-transition trigger) and others at commit (the published-version pointer). Every
/// statement names the state it expects; a statement that matches no row means the caller broke the lock protocol,
/// so it throws and the transaction rolls back.
/// </summary>
internal sealed class ContentItemRepository(AppDbContext db) : IContentItemRepository
{
    public async Task<Guid?> LocateItemAsync(Guid itemId, CancellationToken cancellationToken = default) =>
        await db.Set<ContentItem>().AsNoTracking()
            .Where(item => item.Id == itemId)
            .Select(item => (Guid?)item.ClassId)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<LockedContentItem?> LockItemAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var locked = await db.Database
            .SqlQuery<Guid>($"SELECT id AS \"Value\" FROM content.items WHERE id = {itemId} FOR UPDATE")
            .ToListAsync(cancellationToken);
        if (locked.Count != 1)
        {
            return null;
        }

        // Read after the lock: the committed state every later write of this item waits for.
        var item = await db.Set<ContentItem>().AsNoTracking().SingleAsync(row => row.Id == itemId, cancellationToken);
        var versions = await db.Set<ContentVersion>().AsNoTracking()
            .Where(version => version.ItemId == itemId)
            .OrderBy(version => version.Number)
            .ToListAsync(cancellationToken);
        // Only the languages: a write never needs every version's text (OB-39 keeps every version).
        var versionIds = versions.Select(version => version.Id).ToArray();
        var languages = await db.Set<TextNoteTranslation>().AsNoTracking()
            .Where(translation => versionIds.Contains(translation.VersionId))
            .Select(translation => new { translation.VersionId, translation.LanguageCode })
            .ToListAsync(cancellationToken);

        return new LockedContentItem(
            new ContentItemRow(item.Id, item.ClassId, item.AnchorKind, item.AnchorId, item.ContentType, item.Status, item.PublishedVersionId, item.Version, item.IsPreview),
            versions.Select(version => new ContentVersionRow(
                version.Id,
                version.Number,
                version.State,
                version.AuthorId,
                version.RequiredLanguageCode,
                version.SubmittedAt,
                version.RetractedAt,
                version.Version,
                languages.Where(language => language.VersionId == version.Id)
                    .Select(language => language.LanguageCode)
                    .Order(StringComparer.Ordinal)
                    .ToArray(),
                version.Kind)).ToArray());
    }

    public async Task<IReadOnlyList<TextNoteContent>> GetTranslationsAsync(Guid versionId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        var translations = await db.Set<TextNoteTranslation>().AsNoTracking()
            .Where(translation => translation.VersionId == versionId)
            .Select(translation => new TextNoteContent(translation.LanguageCode, translation.Title, translation.Body))
            .ToListAsync(cancellationToken);
        return translations.OrderBy(translation => translation.LanguageCode, StringComparer.Ordinal).ToArray();
    }

    public async Task InsertItemAsync(NewContentItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(item);
        RequireTransaction();
        Guid? subject = item.AnchorKind == ContentAnchorKind.Subject ? item.AnchorId : null;
        Guid? chapter = item.AnchorKind == ContentAnchorKind.Chapter ? item.AnchorId : null;
        Guid? topic = item.AnchorKind == ContentAnchorKind.Topic ? item.AnchorId : null;
        Guid? subtopic = item.AnchorKind == ContentAnchorKind.Subtopic ? item.AnchorId : null;
        await ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO content.items (id, class_id, anchor_kind, subject_id, chapter_id, topic_id, subtopic_id, content_type, status, created_by, created_at)
            VALUES ({item.Id}, {item.ClassId}, {item.AnchorKind.ToString()}, {subject}, {chapter}, {topic}, {subtopic},
                    {item.ContentType.ToString()}, {nameof(ContentItemStatus.Active)}, {item.CreatedBy}, {item.CreatedAt})
            """, cancellationToken), "insert item");
    }

    public async Task InsertVersionAsync(NewContentVersion version, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(version);
        RequireTransaction();
        await ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO content.versions (id, item_id, number, state, author_id, source_version_id, created_at, kind)
            VALUES ({version.Id}, {version.ItemId}, {version.Number}, {nameof(ContentVersionState.Draft)}, {version.AuthorId},
                    {version.SourceVersionId}, {version.CreatedAt}, {version.Kind?.ToString()})
            """, cancellationToken), "insert version");
    }

    public async Task ReplaceTranslationsAsync(Guid versionId, IReadOnlyList<TextNoteContent> translations, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(translations);
        RequireTransaction();
        var languages = translations.Select(translation => translation.LanguageCode).ToArray();
        await db.Database.ExecuteSqlAsync(
            $"DELETE FROM content.text_note_translations WHERE version_id = {versionId} AND NOT (language_code = ANY ({languages}))",
            cancellationToken);
        foreach (var translation in translations)
        {
            // Unchanged rows are not rewritten (their updated_at stays).
            await db.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO content.text_note_translations (version_id, language_code, title, body, created_at)
                VALUES ({versionId}, {translation.LanguageCode}, {translation.Title}, {translation.Body}, {at})
                ON CONFLICT (version_id, language_code) DO UPDATE SET title = EXCLUDED.title, body = EXCLUDED.body, updated_at = {at}
                WHERE content.text_note_translations.title IS DISTINCT FROM EXCLUDED.title
                   OR content.text_note_translations.body IS DISTINCT FROM EXCLUDED.body
                """, cancellationToken);
        }

        // The version row is rewritten (no value changes) so its xmin token moves: a later save with the old token
        // is refused, like any other stale change.
        await Update(() => db.Database.ExecuteSqlAsync(
            $"UPDATE content.versions SET state = state WHERE id = {versionId} AND state = 'Draft'", cancellationToken), "touch draft");
    }

    public async Task InsertDecisionAsync(NewContentDecision decision, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(decision);
        RequireTransaction();
        await ExpectOneAsync(db.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO content.version_decisions (id, version_id, author_id, actor_id, kind, text, created_at)
            VALUES ({decision.Id}, {decision.VersionId}, {decision.AuthorId}, {decision.ActorId}, {decision.Kind.ToString()},
                    {decision.Text}, {decision.CreatedAt})
            """, cancellationToken), "insert decision");
    }

    public Task SubmitAsync(Guid versionId, string requiredLanguageCode, DateTimeOffset at, CancellationToken cancellationToken = default) =>
        Update(() => db.Database.ExecuteSqlAsync(
            $"""
            UPDATE content.versions SET state = 'Submitted', submitted_at = {at}, required_language_code = {requiredLanguageCode}
            WHERE id = {versionId} AND state = 'Draft'
            """, cancellationToken), "submit");

    public Task RetractAsync(Guid versionId, DateTimeOffset at, CancellationToken cancellationToken = default) =>
        Update(() => db.Database.ExecuteSqlAsync(
            $"UPDATE content.versions SET state = 'Retracted', retracted_at = {at} WHERE id = {versionId} AND state = 'Submitted'",
            cancellationToken), "retract");

    public Task RequestRevisionAsync(Guid versionId, Guid decisionId, CancellationToken cancellationToken = default) =>
        Update(() => db.Database.ExecuteSqlAsync(
            $"UPDATE content.versions SET state = 'RevisionRequested', revision_decision_id = {decisionId} WHERE id = {versionId} AND state = 'Submitted'",
            cancellationToken), "request revision");

    public async Task PublishAsync(Guid itemId, Guid versionId, Guid? currentPublishedVersionId, Guid decisionId, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        // 1. The current version leaves Published first (one Published per item is an immediate unique index).
        if (currentPublishedVersionId is { } current)
        {
            await Update(() => db.Database.ExecuteSqlAsync(
                $"UPDATE content.versions SET state = 'Superseded', superseded_at = {at} WHERE id = {current} AND item_id = {itemId} AND state = 'Published'",
                cancellationToken), "supersede");
        }

        // 2. The approved version becomes Published with its approval decision (write-once).
        await Update(() => db.Database.ExecuteSqlAsync(
            $"""
            UPDATE content.versions SET state = 'Published', published_at = {at}, approval_decision_id = {decisionId}
            WHERE id = {versionId} AND item_id = {itemId} AND state = 'Submitted'
            """, cancellationToken), "publish");

        // 3. The pointer moves (checked at commit: it must name this item's Published version).
        await MovePointerAsync(itemId, versionId, cancellationToken);
    }

    public async Task WithdrawAsync(Guid itemId, Guid versionId, Guid by, WithdrawalReasonCategory category, string reason, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        await Update(() => db.Database.ExecuteSqlAsync(
            $"""
            UPDATE content.versions
            SET state = 'Withdrawn', withdrawn_by = {by}, withdrawn_at = {at}, withdrawal_reason_category = {category.ToString()}, withdrawal_reason = {reason}
            WHERE id = {versionId} AND item_id = {itemId} AND state = 'Published'
            """, cancellationToken), "withdraw");
        await MovePointerAsync(itemId, null, cancellationToken);
    }

    public async Task RestoreAsync(Guid itemId, Guid versionId, Guid decisionId, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        await Update(() => db.Database.ExecuteSqlAsync(
            $"""
            UPDATE content.versions SET state = 'Published', published_at = {at}, restore_decision_id = {decisionId}
            WHERE id = {versionId} AND item_id = {itemId} AND state = 'Superseded'
            """, cancellationToken), "restore");
        await MovePointerAsync(itemId, versionId, cancellationToken);
    }

    public Task ArchiveVersionAsync(Guid versionId, Guid by, DateTimeOffset at, CancellationToken cancellationToken = default) =>
        Update(() => db.Database.ExecuteSqlAsync(
            $"UPDATE content.versions SET state = 'Archived', archived_by = {by}, archived_at = {at} WHERE id = {versionId} AND state IN ('Draft', 'Retracted')",
            cancellationToken), "archive version");

    public Task ArchiveItemAsync(Guid itemId, Guid by, DateTimeOffset at, CancellationToken cancellationToken = default) =>
        Update(() => db.Database.ExecuteSqlAsync(
            $"""
            UPDATE content.items SET status = 'Archived', archived_by = {by}, archived_at = {at}
            WHERE id = {itemId} AND status = 'Active' AND published_version_id IS NULL
            """, cancellationToken), "archive item");

    public Task SetPreviewAsync(Guid itemId, bool preview, CancellationToken cancellationToken = default) =>
        Update(() => db.Database.ExecuteSqlAsync(
            $"UPDATE content.items SET is_preview = {preview} WHERE id = {itemId} AND status = 'Active'",
            cancellationToken), "set preview");

    public Task SetDraftKindAsync(Guid versionId, TextNoteKind kind, CancellationToken cancellationToken = default) =>
        Update(() => db.Database.ExecuteSqlAsync(
            $"UPDATE content.versions SET kind = {kind.ToString()} WHERE id = {versionId} AND state = 'Draft' AND kind IS NOT NULL",
            cancellationToken), "set draft kind");

    public async Task<IReadOnlyList<LockedOrderItem>> LockLessonsAsync(ContentAnchorKind anchorKind, Guid anchorId, CancellationToken cancellationToken = default)
    {
        RequireTransaction();
        // In id order, so two writers locking overlapping sets never wait for each other in opposite orders (the class
        // lock already serializes them; this keeps the rows stable against any other writer).
        FormattableString lockSql = anchorKind switch
        {
            ContentAnchorKind.Class => $"""
                SELECT id AS "Value" FROM content.items
                WHERE anchor_kind = 'Class' AND class_id = {anchorId} AND status = 'Active' AND content_type = 'TextNote' ORDER BY id FOR UPDATE
                """,
            ContentAnchorKind.Subject => $"""
                SELECT id AS "Value" FROM content.items
                WHERE anchor_kind = 'Subject' AND subject_id = {anchorId} AND status = 'Active' AND content_type = 'TextNote' ORDER BY id FOR UPDATE
                """,
            ContentAnchorKind.Chapter => $"""
                SELECT id AS "Value" FROM content.items
                WHERE anchor_kind = 'Chapter' AND chapter_id = {anchorId} AND status = 'Active' AND content_type = 'TextNote' ORDER BY id FOR UPDATE
                """,
            ContentAnchorKind.Topic => $"""
                SELECT id AS "Value" FROM content.items
                WHERE anchor_kind = 'Topic' AND topic_id = {anchorId} AND status = 'Active' AND content_type = 'TextNote' ORDER BY id FOR UPDATE
                """,
            _ => $"""
                SELECT id AS "Value" FROM content.items
                WHERE anchor_kind = 'Subtopic' AND subtopic_id = {anchorId} AND status = 'Active' AND content_type = 'TextNote' ORDER BY id FOR UPDATE
                """,
        };
        var ids = await db.Database.SqlQuery<Guid>(lockSql).ToListAsync(cancellationToken);
        if (ids.Count == 0)
        {
            return [];
        }

        // Read after the lock: the committed state.
        var lessons = await db.Set<ContentItem>().AsNoTracking()
            .Where(item => ids.Contains(item.Id))
            .Select(item => new { item.Id, item.SortOrder, item.CreatedAt })
            .ToListAsync(cancellationToken);
        var versions = (await db.Set<ContentVersion>().AsNoTracking()
                .Where(version => ids.Contains(version.ItemId))
                .Select(version => new { version.ItemId, version.State, version.AuthorId, WasSubmitted = version.SubmittedAt != null })
                .ToListAsync(cancellationToken))
            .ToLookup(version => version.ItemId);
        return lessons
            .OrderBy(item => item.SortOrder).ThenBy(item => item.CreatedAt).ThenBy(item => item.Id)
            .Select(item => new LockedOrderItem(
                item.Id,
                item.SortOrder,
                item.CreatedAt,
                versions[item.Id].Select(version => new ContentVersionVisibility(version.State, version.AuthorId, version.WasSubmitted)).ToArray()))
            .ToArray();
    }

    public Task SetSortOrderAsync(Guid itemId, int sortOrder, CancellationToken cancellationToken = default) =>
        Update(() => db.Database.ExecuteSqlAsync(
            $"UPDATE content.items SET sort_order = {sortOrder} WHERE id = {itemId} AND status = 'Active'",
            cancellationToken), "set sort order");

    private Task MovePointerAsync(Guid itemId, Guid? versionId, CancellationToken cancellationToken) =>
        Update(() => db.Database.ExecuteSqlAsync(
            $"UPDATE content.items SET published_version_id = {versionId} WHERE id = {itemId} AND status = 'Active'",
            cancellationToken), "move pointer");

    /// <summary>
    /// Runs one write that must change exactly one row. The statement is passed as a factory so the transaction check
    /// runs before it starts: outside a transaction nothing is sent to the database (a started statement would commit
    /// on its own before the check could refuse it).
    /// </summary>
    private Task Update(Func<Task<int>> statement, string what)
    {
        RequireTransaction();
        return ExpectOneAsync(statement(), what);
    }

    private static async Task ExpectOneAsync(Task<int> statement, string what)
    {
        var rows = await statement;
        if (rows != 1)
        {
            throw new InvalidOperationException($"Content write '{what}' changed {rows} rows instead of one; the lock protocol was not followed.");
        }
    }

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Content writes must run inside ITransactionRunner.");
        }
    }
}
