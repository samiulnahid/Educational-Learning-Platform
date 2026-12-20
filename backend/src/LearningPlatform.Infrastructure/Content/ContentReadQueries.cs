using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Content;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Assessment;
using LearningPlatform.Domain.Content;
using LearningPlatform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace LearningPlatform.Infrastructure.Content;

/// <summary>The admin content reads (C0): no tracking, projected, the read rules applied in SQL.</summary>
internal sealed class ContentReadQueries(AppDbContext db, IAcademicAnchors anchors) : IContentReadQueries
{
    public async Task<(IReadOnlyList<ContentItemListRow> Items, int TotalCount)> ListItemsAsync(
        ContentAnchorKind anchorKind, Guid anchorId, ContentType? contentType, TextNoteKind? kind, ContentViewer viewer, int page, int pageSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        var versions = Visible(db.Set<ContentVersion>().AsNoTracking(), viewer);
        var items = Anchored(db.Set<ContentItem>().AsNoTracking(), anchorKind, anchorId)
            .Where(item => versions.Any(version => version.ItemId == item.Id));
        if (contentType is { } type)
        {
            items = items.Where(item => item.ContentType == type);
        }

        if (kind is { } lessonKind)
        {
            // L2.1: the kind of the version the list shows (ContentItemReads.Title): the published one, else the newest
            // version the viewer may see.
            var all = db.Set<ContentVersion>().AsNoTracking();
            items = items.Where(item => item.ContentType == ContentType.TextNote
                && (item.PublishedVersionId != null
                    ? all.Any(version => version.Id == item.PublishedVersionId && version.Kind == lessonKind)
                    : versions.Where(version => version.ItemId == item.Id)
                        .OrderByDescending(version => version.Number)
                        .Select(version => version.Kind)
                        .FirstOrDefault() == lessonKind));
        }

        var total = await items.CountAsync(cancellationToken);
        var pageItems = await items
            .OrderByDescending(item => item.CreatedAt)
            .ThenByDescending(item => item.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        return (await WithVisibleVersionsAsync(pageItems, versions, cancellationToken), total);
    }

    public async Task<IReadOnlyList<ContentItemListRow>> ListLessonsAsync(
        ContentAnchorKind anchorKind, Guid anchorId, ContentViewer viewer, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(viewer);
        var versions = Visible(db.Set<ContentVersion>().AsNoTracking(), viewer);
        var lessons = await Anchored(db.Set<ContentItem>().AsNoTracking(), anchorKind, anchorId)
            .Where(item => item.Status == ContentItemStatus.Active && item.ContentType == ContentType.TextNote
                && versions.Any(version => version.ItemId == item.Id))
            .ToListAsync(cancellationToken);
        // Ordered in memory with the same keys as the reorder's locked read (ContentItemRepository.LockLessonsAsync), so
        // both compute the same order token.
        var ordered = lessons.OrderBy(item => item.SortOrder).ThenBy(item => item.CreatedAt).ThenBy(item => item.Id).ToList();
        return await WithVisibleVersionsAsync(ordered, versions, cancellationToken);
    }

    /// <summary>The given items, in the given order, each with its visible versions (newest first) and their titles and kinds.</summary>
    private async Task<IReadOnlyList<ContentItemListRow>> WithVisibleVersionsAsync(
        IReadOnlyList<ContentItem> pageItems, IQueryable<ContentVersion> versions, CancellationToken cancellationToken)
    {
        if (pageItems.Count == 0)
        {
            return [];
        }

        var itemIds = pageItems.Select(item => item.Id).ToArray();
        var pageVersions = await versions
            .Where(version => itemIds.Contains(version.ItemId))
            .Select(version => new
            {
                version.Id, version.ItemId, version.Number, version.State, version.AuthorId, WasSubmitted = version.SubmittedAt != null, version.Kind,
            })
            .ToListAsync(cancellationToken);
        var versionIds = pageVersions.Select(version => version.Id).ToArray();
        var titles = await db.Set<TextNoteTranslation>().AsNoTracking()
            .Where(translation => versionIds.Contains(translation.VersionId))
            // The list shows titles only; bodies are read with the item.
            .Select(translation => new { translation.VersionId, translation.LanguageCode, translation.Title })
            .ToListAsync(cancellationToken);

        return pageItems.Select(item => new ContentItemListRow(
            item,
            pageVersions.Where(version => version.ItemId == item.Id)
                .OrderByDescending(version => version.Number)
                .Select(version => new ContentVersionListRow(
                    version.Id,
                    version.Number,
                    version.State,
                    version.AuthorId,
                    version.WasSubmitted,
                    titles.Where(title => title.VersionId == version.Id)
                        .Select(title => new TextNoteContent(title.LanguageCode, title.Title, string.Empty))
                        .ToArray(),
                    version.Kind))
                .ToArray())).ToArray();
    }

    public async Task<ContentItemDetailRow?> GetItemAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        var item = await db.Set<ContentItem>().AsNoTracking().SingleOrDefaultAsync(row => row.Id == itemId, cancellationToken);
        if (item is null)
        {
            return null;
        }

        var versions = await db.Set<ContentVersion>().AsNoTracking().Where(version => version.ItemId == itemId).ToListAsync(cancellationToken);
        var versionIds = versions.Select(version => version.Id).ToArray();
        // Titles only: bodies are read for the versions the response carries in full (GetTranslationsAsync).
        var titles = await db.Set<TextNoteTranslation>().AsNoTracking()
            .Where(translation => versionIds.Contains(translation.VersionId))
            .Select(translation => new ContentVersionTitle(translation.VersionId, translation.LanguageCode, translation.Title))
            .ToListAsync(cancellationToken);
        var decisions = await db.Set<ContentVersionDecision>().AsNoTracking()
            .Where(decision => versionIds.Contains(decision.VersionId)).ToListAsync(cancellationToken);
        return new ContentItemDetailRow(item, versions, titles, decisions);
    }

    public async Task<IReadOnlyList<ContentVersionText>> GetTranslationsAsync(IReadOnlyCollection<Guid> versionIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(versionIds);
        if (versionIds.Count == 0)
        {
            return [];
        }

        var ids = versionIds.ToArray();
        return await db.Set<TextNoteTranslation>().AsNoTracking()
            .Where(translation => ids.Contains(translation.VersionId))
            .Select(translation => new ContentVersionText(translation.VersionId, new TextNoteContent(translation.LanguageCode, translation.Title, translation.Body)))
            .ToListAsync(cancellationToken);
    }

    public async Task<ContentVersionDetailRow?> GetVersionAsync(Guid itemId, Guid versionId, CancellationToken cancellationToken = default)
    {
        var version = await db.Set<ContentVersion>().AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == versionId && row.ItemId == itemId, cancellationToken);
        if (version is null)
        {
            return null;
        }

        var translations = await db.Set<TextNoteTranslation>().AsNoTracking()
            .Where(translation => translation.VersionId == versionId)
            .Select(translation => new TextNoteContent(translation.LanguageCode, translation.Title, translation.Body))
            .ToListAsync(cancellationToken);
        var decisions = await db.Set<ContentVersionDecision>().AsNoTracking()
            .Where(decision => decision.VersionId == versionId).ToListAsync(cancellationToken);
        return new ContentVersionDetailRow(version, translations, decisions);
    }

    public async Task<PublishedTextNote?> GetVisiblePublishedAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        var published = await (
            from item in db.Set<ContentItem>().AsNoTracking()
            join version in db.Set<ContentVersion>().AsNoTracking() on item.PublishedVersionId equals version.Id
            // L4: only lessons; a question is never read on its own by a Student (its key is part of it). L3.2b-1: a video
            // lesson too (its title and description; the caller never treats it as a preview).
            where item.Id == itemId && item.Status == ContentItemStatus.Active
                && (item.ContentType == ContentType.TextNote || item.ContentType == ContentType.Video)
                && version.ItemId == item.Id && version.State == ContentVersionState.Published
            select new
            {
                item.AnchorKind, item.ClassId, item.SubjectId, item.ChapterId, item.TopicId, item.SubtopicId, item.ContentType, item.IsPreview,
                VersionId = version.Id, version.PublishedAt, version.Kind,
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (published is null)
        {
            return null;
        }

        // The anchor chain must be visible now (an L1 unpublish, archive or edition retirement hides the content).
        var (kind, anchorId) = published.AnchorKind switch
        {
            ContentAnchorKind.Class => ((AcademicNodeKind?)null, published.ClassId),
            ContentAnchorKind.Subject => (AcademicNodeKind.Subject, published.SubjectId!.Value),
            ContentAnchorKind.Chapter => (AcademicNodeKind.Chapter, published.ChapterId!.Value),
            ContentAnchorKind.Topic => (AcademicNodeKind.Topic, published.TopicId!.Value),
            _ => (AcademicNodeKind.Subtopic, published.SubtopicId!.Value),
        };
        if (await anchors.CheckPublishableAsync(kind, anchorId, cancellationToken) != AnchorPublishability.Publishable)
        {
            return null;
        }

        var translations = await db.Set<TextNoteTranslation>().AsNoTracking()
            .Where(translation => translation.VersionId == published.VersionId)
            .OrderBy(translation => translation.LanguageCode)
            .Select(translation => new TextNoteContent(translation.LanguageCode, translation.Title, translation.Body))
            .ToListAsync(cancellationToken);
        return new PublishedTextNote(
            itemId, published.VersionId, translations, published.ClassId, published.AnchorKind, anchorId, published.ContentType,
            published.IsPreview, published.PublishedAt, published.Kind ?? TextNoteKind.Note);
    }

    public async Task<(IReadOnlyList<PublishedContentRow> Items, int TotalCount)> ListPublishedAsync(
        ContentAnchorKind anchorKind, Guid anchorId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        // Active items whose pointer names their Published version (the pointer FK guarantees both; checked again here).
        var published =
            from item in Anchored(db.Set<ContentItem>().AsNoTracking(), anchorKind, anchorId)
            join version in db.Set<ContentVersion>().AsNoTracking() on item.PublishedVersionId equals version.Id
            where item.Status == ContentItemStatus.Active
                && (item.ContentType == ContentType.TextNote || item.ContentType == ContentType.Video)
                && version.ItemId == item.Id && version.State == ContentVersionState.Published
            select new { item.Id, item.ClassId, item.ContentType, item.IsPreview, item.SortOrder, item.CreatedAt, VersionId = version.Id, version.Kind };

        var total = await published.CountAsync(cancellationToken);
        // L2.1: the authors' order, then creation.
        var rows = await published
            .OrderBy(row => row.SortOrder)
            .ThenBy(row => row.CreatedAt)
            .ThenBy(row => row.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        if (rows.Count == 0)
        {
            return ([], total);
        }

        // Titles of the published versions only: never a body, never another version.
        var versionIds = rows.Select(row => row.VersionId).ToArray();
        var titles = (await db.Set<TextNoteTranslation>().AsNoTracking()
                .Where(translation => versionIds.Contains(translation.VersionId))
                .Select(translation => new ContentVersionTitle(translation.VersionId, translation.LanguageCode, translation.Title))
                .ToListAsync(cancellationToken))
            .ToLookup(title => title.VersionId);
        return (rows.Select(row => new PublishedContentRow(
            row.Id, row.ClassId, anchorKind, anchorId, row.ContentType, row.IsPreview, row.VersionId, titles[row.VersionId].ToArray(),
            row.Kind ?? TextNoteKind.Note)).ToArray(), total);
    }

    /// <summary>The SQL form of <see cref="ContentWorkflowPolicy.CanSee"/> (C0 §6).</summary>
    private static IQueryable<ContentVersion> Visible(IQueryable<ContentVersion> versions, ContentViewer viewer)
    {
        if (viewer.IsSuperAdmin)
        {
            return versions;
        }

        var userId = viewer.UserId;
        return viewer.CanReview
            ? versions.Where(version => version.AuthorId == userId
                || (version.State != ContentVersionState.Draft
                    && (version.State != ContentVersionState.Archived || version.SubmittedAt != null)))
            : versions.Where(version => version.AuthorId == userId
                || (version.State != ContentVersionState.Draft
                    && version.State != ContentVersionState.Retracted
                    && version.State != ContentVersionState.Archived));
    }

    private static IQueryable<ContentItem> Anchored(IQueryable<ContentItem> items, ContentAnchorKind kind, Guid anchorId) => kind switch
    {
        ContentAnchorKind.Class => items.Where(item => item.AnchorKind == ContentAnchorKind.Class && item.ClassId == anchorId),
        ContentAnchorKind.Subject => items.Where(item => item.AnchorKind == ContentAnchorKind.Subject && item.SubjectId == anchorId),
        ContentAnchorKind.Chapter => items.Where(item => item.AnchorKind == ContentAnchorKind.Chapter && item.ChapterId == anchorId),
        ContentAnchorKind.Topic => items.Where(item => item.AnchorKind == ContentAnchorKind.Topic && item.TopicId == anchorId),
        _ => items.Where(item => item.AnchorKind == ContentAnchorKind.Subtopic && item.SubtopicId == anchorId),
    };
}

/// <summary>
/// L1 deletion is refused while any content item or quiz (L5) (any status, archived ones included: their history is
/// kept) is anchored to the node (<see cref="IAcademicReferenceCheck"/>; the foreign keys would refuse a hard delete too).
/// </summary>
internal sealed class ContentAcademicReferenceCheck(AppDbContext db) : IAcademicReferenceCheck
{
    public async Task<bool> IsReferencedAsync(AcademicNodeKind kind, Guid id, CancellationToken cancellationToken = default)
    {
        var items = db.Set<ContentItem>().AsNoTracking();
        var quizzes = db.Set<Quiz>().AsNoTracking();
        return kind switch
        {
            AcademicNodeKind.Subject => await items.AnyAsync(item => item.SubjectId == id, cancellationToken)
                || await quizzes.AnyAsync(quiz => quiz.SubjectId == id, cancellationToken),
            AcademicNodeKind.Chapter => await items.AnyAsync(item => item.ChapterId == id, cancellationToken)
                || await quizzes.AnyAsync(quiz => quiz.ChapterId == id, cancellationToken),
            AcademicNodeKind.Topic => await items.AnyAsync(item => item.TopicId == id, cancellationToken)
                || await quizzes.AnyAsync(quiz => quiz.TopicId == id, cancellationToken),
            _ => await items.AnyAsync(item => item.SubtopicId == id, cancellationToken)
                || await quizzes.AnyAsync(quiz => quiz.SubtopicId == id, cancellationToken),
        };
    }
}
