using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Academic.StudentBrowsing;
using LearningPlatform.Application.Platform.CacheGenerations;
using LearningPlatform.Infrastructure.Caching;

namespace LearningPlatform.Infrastructure.Academic;

/// <summary>
/// C.1b: the Redis cache around <see cref="IAcademicTreeReader"/> (registered only when
/// <c>StudentAcademicCache:Enabled</c> is true). It caches the visible academic rows, which are the same for every
/// Student who has the class, under keys from <see cref="StudentAcademicCachePolicy"/>, never anything about the Student.
/// <list type="bullet">
/// <item><b>Authorization stays per request.</b> The handlers resolve the class scope from Security on every request and
/// pass it in; every cache hit is checked again against it (the row's class must be approved), so an entry written for
/// one Student is never returned to another who lacks the class. A miss runs the database reader with the Student's
/// scope, exactly as without the cache.</item>
/// <item><b>Only positive, bounded results are stored:</b> a not-found answer is never cached, and lists only at the
/// Student page size and the pages a parent can fill.</item>
/// <item><b>Invalidation is durable:</b> every key includes the PostgreSQL generation token, read once per request and
/// replaced inside every academic write transaction. An entry written under an older token is unreachable, even when
/// Redis was down during the write and comes back with its old entries.</item>
/// <item><b>Redis is never required:</b> any Redis failure is a miss, and after the first one the rest of the request
/// does not use Redis at all (this reader is scoped to the request; nothing is shared between requests). A cached value
/// that is malformed, or that the handler could not show (no text in the request's fallback chain, an unknown subject
/// group), is a miss.</item>
/// </list>
/// </summary>
internal sealed class CachedAcademicTreeReader(
    AcademicTreeReader database,
    StudentAcademicCache cache,
    ICacheGenerationStore generations) : IAcademicTreeReader
{
    private Guid? _generation;

    /// <summary>Set by the first Redis failure of this request: the remaining lookups of the request read the database only.</summary>
    private bool _redisUnavailable;

    public async Task<(IReadOnlyList<VisibleSubjectRow> Items, int TotalCount)> ListVisibleSubjectsAsync(
        Guid classId, IReadOnlyCollection<Guid> approvedClassIds, IReadOnlyCollection<string> languages, int page, int pageSize,
        CancellationToken cancellationToken = default)
    {
        if (_redisUnavailable || !StudentAcademicCachePolicy.IsCacheablePage(page, pageSize) || !StudentAcademicCachePolicy.Permits(classId, approvedClassIds))
        {
            return await database.ListVisibleSubjectsAsync(classId, approvedClassIds, languages, page, pageSize, cancellationToken);
        }

        var key = StudentAcademicCachePolicy.SubjectsKey(await GenerationAsync(cancellationToken), classId, languages, page);
        if (await ReadAsync<CachedPage<VisibleSubjectRow>>(key, cancellationToken) is { } cached
            && IsValid(cached, row => IsValid(row, languages) && row.ClassId == classId))
        {
            return (cached.Items, cached.TotalCount);
        }

        var result = await database.ListVisibleSubjectsAsync(classId, approvedClassIds, languages, page, pageSize, cancellationToken);
        await WriteAsync(key, new CachedPage<VisibleSubjectRow>(result.Items, result.TotalCount), cancellationToken);
        return result;
    }

    public async Task<VisibleSubjectRow?> GetVisibleSubjectAsync(
        Guid subjectId, IReadOnlyCollection<Guid> approvedClassIds, IReadOnlyCollection<string> languages,
        CancellationToken cancellationToken = default)
    {
        if (_redisUnavailable || approvedClassIds.Count == 0)
        {
            return await database.GetVisibleSubjectAsync(subjectId, approvedClassIds, languages, cancellationToken);
        }

        var key = StudentAcademicCachePolicy.SubjectKey(await GenerationAsync(cancellationToken), subjectId, languages);
        if (await ReadAsync<VisibleSubjectRow>(key, cancellationToken) is { } cached && IsValid(cached, languages) && cached.Id == subjectId)
        {
            // The entry may have been written for another Student: it is returned only when its class is approved here.
            return StudentAcademicCachePolicy.Permits(cached.ClassId, approvedClassIds) ? cached : null;
        }

        var row = await database.GetVisibleSubjectAsync(subjectId, approvedClassIds, languages, cancellationToken);
        if (row is not null)
        {
            await WriteAsync(key, row, cancellationToken);
        }

        return row;
    }

    public async Task<(IReadOnlyList<VisibleNodeRow> Items, int TotalCount)> ListVisibleChaptersAsync(
        VisibleSubjectRow subject, IReadOnlyCollection<Guid> approvedClassIds, IReadOnlyCollection<string> languages, int page, int pageSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subject);
        if (_redisUnavailable || !StudentAcademicCachePolicy.IsCacheablePage(page, pageSize) || !StudentAcademicCachePolicy.Permits(subject.ClassId, approvedClassIds))
        {
            return await database.ListVisibleChaptersAsync(subject, approvedClassIds, languages, page, pageSize, cancellationToken);
        }

        var key = StudentAcademicCachePolicy.ChaptersKey(await GenerationAsync(cancellationToken), subject.Id, languages, page);
        if (await ReadAsync<CachedPage<VisibleNodeRow>>(key, cancellationToken) is { } cached
            && IsValid(cached, row => IsValid(row, languages, subject.EditionPrimaryLanguage)))
        {
            return (cached.Items, cached.TotalCount);
        }

        var result = await database.ListVisibleChaptersAsync(subject, approvedClassIds, languages, page, pageSize, cancellationToken);
        await WriteAsync(key, new CachedPage<VisibleNodeRow>(result.Items, result.TotalCount), cancellationToken);
        return result;
    }

    public async Task<VisibleChapterRow?> GetVisibleChapterAsync(
        Guid chapterId, IReadOnlyCollection<Guid> approvedClassIds, IReadOnlyCollection<string> languages,
        CancellationToken cancellationToken = default)
    {
        if (_redisUnavailable || approvedClassIds.Count == 0)
        {
            return await database.GetVisibleChapterAsync(chapterId, approvedClassIds, languages, cancellationToken);
        }

        var key = StudentAcademicCachePolicy.ChapterKey(await GenerationAsync(cancellationToken), chapterId, languages);
        if (await ReadAsync<VisibleChapterRow>(key, cancellationToken) is { } cached && IsValid(cached, languages) && cached.Id == chapterId)
        {
            // The entry may have been written for another Student: it is returned only when its class is approved here.
            return StudentAcademicCachePolicy.Permits(cached.Subject.ClassId, approvedClassIds) ? cached : null;
        }

        var row = await database.GetVisibleChapterAsync(chapterId, approvedClassIds, languages, cancellationToken);
        if (row is not null)
        {
            await WriteAsync(key, row, cancellationToken);
        }

        return row;
    }

    public async Task<(IReadOnlyList<VisibleTopicRow> Items, int TotalCount)> ListVisibleTopicsAsync(
        VisibleChapterRow chapter, IReadOnlyCollection<Guid> approvedClassIds, IReadOnlyCollection<string> languages, int page, int pageSize,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chapter);
        if (_redisUnavailable || !StudentAcademicCachePolicy.IsCacheablePage(page, pageSize) || !StudentAcademicCachePolicy.Permits(chapter.Subject.ClassId, approvedClassIds))
        {
            return await database.ListVisibleTopicsAsync(chapter, approvedClassIds, languages, page, pageSize, cancellationToken);
        }

        var key = StudentAcademicCachePolicy.TopicsKey(await GenerationAsync(cancellationToken), chapter.Id, languages, page);
        if (await ReadAsync<CachedPage<VisibleTopicRow>>(key, cancellationToken) is { } cached
            && IsValid(cached, row => IsValid(row, languages, chapter.Subject.EditionPrimaryLanguage)))
        {
            return (cached.Items, cached.TotalCount);
        }

        var result = await database.ListVisibleTopicsAsync(chapter, approvedClassIds, languages, page, pageSize, cancellationToken);
        await WriteAsync(key, new CachedPage<VisibleTopicRow>(result.Items, result.TotalCount), cancellationToken);
        return result;
    }

    /// <summary>
    /// The generation token of this request, read from PostgreSQL on its first cached read (the reader is scoped to the
    /// request; nothing is kept between requests).
    /// </summary>
    private async Task<Guid> GenerationAsync(CancellationToken cancellationToken) =>
        _generation ??= await generations.GetAsync(CacheGeneration.StudentAcademic, cancellationToken);

    /// <summary>A Redis read; the first Redis failure switches the rest of this request to the database.</summary>
    private async Task<T?> ReadAsync<T>(string key, CancellationToken cancellationToken)
        where T : class
    {
        var read = await cache.GetAsync<T>(key, cancellationToken);
        _redisUnavailable |= read.Unavailable;
        return read.Value;
    }

    /// <summary>A Redis write, skipped once Redis has failed in this request; a failure switches the rest of the request to the database.</summary>
    private async Task WriteAsync<T>(string key, T value, CancellationToken cancellationToken)
    {
        if (!_redisUnavailable && !await cache.SetAsync(key, value, cancellationToken))
        {
            _redisUnavailable = true;
        }
    }

    // ---- Shape checks: a cached value that the reader would never return is treated as a miss ----
    // Every item must have a text the handler can show for this request's fallback chain (the requested languages, then
    // the edition's primary language, as StudentAcademicText.Choose searches them), so a hit never makes it fail.

    private static bool IsValid<T>(CachedPage<T>? page, Func<T, bool> isValidItem) =>
        page?.Items is not null && page.TotalCount >= page.Items.Count && page.Items.All(item => item is not null && isValidItem(item));

    private static bool IsValid(VisibleSubjectRow? row, IReadOnlyCollection<string> languages) =>
        row is { Id: var id, ClassId: var classId, Texts: not null }
        && id != Guid.Empty && classId != Guid.Empty
        && StudentAcademicCachePolicy.AreKnownGroups(row.Groups)
        && row.Texts.All(IsValid)
        && StudentAcademicCachePolicy.HasUsableText(row.Texts, languages, row.EditionPrimaryLanguage);

    private static bool IsValid(VisibleNodeRow? row, IReadOnlyCollection<string> languages, string editionPrimaryLanguage) =>
        row is { Texts: not null } && row.Id != Guid.Empty && row.Texts.All(IsValid)
        && StudentAcademicCachePolicy.HasUsableText(row.Texts, languages, editionPrimaryLanguage);

    private static bool IsValid(VisibleChapterRow? row, IReadOnlyCollection<string> languages) =>
        row is { Texts: not null, Subject: not null } && row.Id != Guid.Empty && row.Texts.All(IsValid)
        && IsValid(row.Subject, languages)
        && StudentAcademicCachePolicy.HasUsableText(row.Texts, languages, row.Subject.EditionPrimaryLanguage);

    private static bool IsValid(VisibleTopicRow? row, IReadOnlyCollection<string> languages, string editionPrimaryLanguage) =>
        row is { Texts: not null, Subtopics: not null } && row.Id != Guid.Empty && row.Texts.All(IsValid)
        && StudentAcademicCachePolicy.HasUsableText(row.Texts, languages, editionPrimaryLanguage)
        && row.Subtopics.Count <= IAcademicTreeReader.MaxSubtopicsPerTopic
        && row.Subtopics.All(subtopic => subtopic is not null && IsValid(subtopic, languages, editionPrimaryLanguage));

    private static bool IsValid(VisibleText? text) =>
        text is { LanguageCode: not null, Name: not null } && text.LanguageCode.Length > 0 && text.Name.Length > 0;
}

/// <summary>A cached page: the rows and the exact total count.</summary>
internal sealed record CachedPage<T>(IReadOnlyList<T> Items, int TotalCount);
