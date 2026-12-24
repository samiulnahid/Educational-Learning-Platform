using System.Net;
using System.Text.Json;
using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Assessment;
using LearningPlatform.Application.Assessment.Attempts;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.StudentTools;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.Content;
using LearningPlatform.Contracts.StudentTools;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Identity;
using LearningPlatform.IntegrationTests.Academic;
using LearningPlatform.IntegrationTests.Assessment;
using LearningPlatform.IntegrationTests.Infrastructure;
using System.Data.Common;
using LearningPlatform.Infrastructure.Persistence;
using LearningPlatform.Infrastructure.StudentTools;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using static LearningPlatform.IntegrationTests.Academic.AcademicTestClient;

namespace LearningPlatform.IntegrationTests.StudentTools;

/// <summary>
/// L9a "Student tools and learning dashboard" (owner decisions, 2026-12-22) through the real API against a DISPOSABLE
/// database: bookmarks of lessons, practice quizzes and tests (a Locked target may be bookmarked; idempotent; an Unavailable
/// target stays listed without its title); plain-text notes on lessons with optimistic concurrency; at most 1,000 of each
/// per Student under concurrency; the Student is the session's user, only current approved classes are read, other
/// Students and staff see nothing; never cached; the database guards ownership and target integrity; and the upcoming tests
/// across the approved classes (Published, visible anchor, open now or within 14 days, by opening time, no question or
/// unreleased result).
/// </summary>
public sealed class StudentToolsApiTests(TimedTestApiFactory factory) : IClassFixture<TimedTestApiFactory>, IDisposable
{
    private const string Items = "/api/v1/content/items";
    private const string Quizzes = "/api/v1/quizzes";
    private const string Tests = "/api/v1/tests";
    private const string Mine = "/api/v1/me";

    // Each fact has its own classes (the facts share one disposable database).
    private static readonly Guid Class5 = AcademicReferenceData.ClassId(5);
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class7 = AcademicReferenceData.ClassId(7);
    private static readonly Guid Class8 = AcademicReferenceData.ClassId(8);
    private static readonly Guid Class9 = AcademicReferenceData.ClassId(9);
    private static readonly Guid Class10 = AcademicReferenceData.ClassId(10);
    private static readonly Guid Class11 = AcademicReferenceData.ClassId(11);
    private static readonly Guid Class12 = AcademicReferenceData.ClassId(12);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly AssessmentTestKit _kit = new(factory);

    private AcademicTestClient Api => _kit.Api;

    private DateTimeOffset Now => factory.Clock.GetUtcNow();

    public void Dispose() => factory.Clock.Reset();

    // ---------------------------------------------------------------- bookmarks

    [Fact]
    public async Task Bookmarks_OfLessonsQuizzesAndTests_AreIdempotent_ListedWithTheirStateNow_AndUnavailableTargetsShowNothing()
    {
        var setup = await SetupAsync(Class6);
        var lesson = await PublishedLessonAsync(setup, "Bookmark lesson MARK-LESSON");
        var question = await PublishedQuestionAsync(setup, reserve: false);
        var quiz = await PublishedQuizAsync(setup);
        var test = await PublishedTestAsync(setup, Now.AddMinutes(-1), Now.AddDays(2));
        Assert.NotNull(question);
        var student = await _kit.StudentAsync(Class6); // no entitlement: every target is Locked, and may still be bookmarked
        factory.Clock.Advance(TimeSpan.FromSeconds(1));

        var first = await AddAsync(student, "lessons", lesson.Item.Id);
        var again = await AddAsync(student, "lessons", lesson.Item.Id);
        Assert.Equal(first.Id, again.Id);
        Assert.Equal(("Lesson", "Locked", (short)6, "Note"), (first.Kind, first.State, first.Grade, first.LessonKind));
        Assert.Equal(setup.Subject, first.SubjectId);
        Assert.Contains("MARK-LESSON", first.Title, StringComparison.Ordinal);
        factory.Clock.Advance(TimeSpan.FromSeconds(1));
        var quizBookmark = await AddAsync(student, "quizzes", quiz.Id);
        Assert.Equal(("Quiz", "Locked", (Guid?)setup.Subject, (string?)null), (quizBookmark.Kind, quizBookmark.State, quizBookmark.SubjectId, quizBookmark.LessonKind));
        factory.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal("Test", (await AddAsync(student, "tests", test.Id)).Kind);

        // Status, newest first, the kind and class filters; an entitlement makes them Available.
        var status = await ReadAsync<StudentBookmarkStatusResponse>(await NoStoreAsync(HttpMethod.Get, $"{Mine}/bookmarks/lessons/{lesson.Item.Id}", student));
        Assert.Equal((true, (Guid?)first.Id), (status.Bookmarked, status.BookmarkId));
        Assert.False((await ReadAsync<StudentBookmarkStatusResponse>(await NoStoreAsync(HttpMethod.Get, $"{Mine}/bookmarks/quizzes/{Guid.NewGuid()}", student))).Bookmarked);
        var all = await ListBookmarksAsync(student, string.Empty);
        Assert.Equal(["Test", "Quiz", "Lesson"], all.Items.Select(item => item.Kind));
        Assert.Equal(["Quiz"], (await ListBookmarksAsync(student, "?kind=Quiz")).Items.Select(item => item.Kind));
        Assert.Equal(3, (await ListBookmarksAsync(student, $"?classId={Class6}")).TotalCount);
        factory.Entitlements.Grant(student.UserId, Class6);
        Assert.All((await ListBookmarksAsync(student, string.Empty)).Items, item => Assert.Equal("Available", item.State));

        // Withdrawn: still listed, as Unavailable, with no title or other fact of the lesson; adding it again is 404.
        await WithdrawAsync(setup, lesson);
        using (var listed = await NoStoreAsync(HttpMethod.Get, $"{Mine}/bookmarks?kind=Lesson", student))
        {
            var body = await listed.Content.ReadAsStringAsync();
            Assert.DoesNotContain("MARK-LESSON", body, StringComparison.Ordinal);
            var unavailable = Assert.Single(JsonSerializer.Deserialize<PagedResponse<StudentBookmarkResponse>>(body, Json)!.Items);
            Assert.Equal(("Unavailable", (string?)null, (Guid?)null, (string?)null), (unavailable.State, unavailable.Title, unavailable.SubjectId, unavailable.LessonKind));
        }

        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Put, $"{Mine}/bookmarks/lessons/{lesson.Item.Id}", student), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);

        // A hidden anchor: the quiz and the test become Unavailable too.
        _kit.Api.Db.Execute($"UPDATE academic.subjects SET status = 'Archived' WHERE id = '{setup.Subject}'");
        Assert.All((await ListBookmarksAsync(student, string.Empty)).Items, item => Assert.Equal(("Unavailable", (string?)null), (item.State, item.Title)));

        // Removing: 204, also when nothing is left to remove.
        Assert.Equal(HttpStatusCode.NoContent, (await NoStoreAsync(HttpMethod.Delete, $"{Mine}/bookmarks/quizzes/{quiz.Id}", student)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await NoStoreAsync(HttpMethod.Delete, $"{Mine}/bookmarks/quizzes/{quiz.Id}", student)).StatusCode);
        Assert.Equal(2, (await ListBookmarksAsync(student, string.Empty)).TotalCount);
    }

    [Fact]
    public async Task Bookmarks_UnknownHiddenOrOtherClassTargets_AreTheTargetsNotFound_AndUnknownKindsAre404()
    {
        var setup = await SetupAsync(Class7);
        var other = await SetupAsync(Class8);
        var otherLesson = await PublishedLessonAsync(other, "Other class lesson");
        var draft = await _kit.Api.SendAsync(HttpMethod.Post, Items, setup.Author,
            new CreateTextNoteRequest("Subject", setup.Subject, [new(_kit.DefaultLanguage, "Draft lesson", "Body")]));
        var draftItem = await ReadAsync<ContentItemDetailResponse>(draft, HttpStatusCode.Created);
        var student = await _kit.StudentAsync(Class7);

        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Put, $"{Mine}/bookmarks/lessons/{otherLesson.Item.Id}", student), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Put, $"{Mine}/bookmarks/lessons/{draftItem.Item.Id}", student), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Put, $"{Mine}/bookmarks/quizzes/{Guid.NewGuid()}", student), HttpStatusCode.NotFound, AssessmentErrorCodes.QuizNotFound);
        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Put, $"{Mine}/bookmarks/tests/{Guid.NewGuid()}", student), HttpStatusCode.NotFound, AssessmentErrorCodes.TestNotFound);
        Assert.Equal(HttpStatusCode.NotFound, (await Api.SendAsync(HttpMethod.Put, $"{Mine}/bookmarks/videos/{Guid.NewGuid()}", student)).StatusCode);

        // A question id is not a lesson (only TextNote and Video items are lessons).
        var question = await PublishedQuestionAsync(setup, reserve: false);
        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Put, $"{Mine}/bookmarks/lessons/{question.Item.Id}", student), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);

        // The filters are validated; another class's list is 404.
        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Get, $"{Mine}/bookmarks?kind=lesson", student), HttpStatusCode.BadRequest, "validation.failed");
        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Get, $"{Mine}/bookmarks?pageSize=101", student), HttpStatusCode.BadRequest, "validation.failed");
        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Get, $"{Mine}/bookmarks?classId={Class8}", student), HttpStatusCode.NotFound, AcademicErrorCodes.ClassNotFound);
    }

    [Fact]
    public async Task BookmarkKinds_InAnyLetterCase_AreTheirOwnKind_AndUnknownKindsAre404_ReadingAndWritingNothing()
    {
        var setup = await SetupAsync(Class6);
        var lesson = await PublishedLessonAsync(setup, "Kind case lesson");
        Assert.NotNull(await PublishedQuestionAsync(setup, reserve: false));
        var quiz = await PublishedQuizAsync(setup);
        var test = await PublishedTestAsync(setup, Now.AddMinutes(-1), Now.AddDays(2));
        var unbookmarkedTest = await PublishedTestAsync(setup, Now.AddMinutes(-1), Now.AddDays(2));
        var student = await _kit.StudentAsync(Class6);

        // Lowercase, as the frontend sends; mixed or upper case names the same kind (before the fix, anything but the exact
        // lowercase "lessons" and "quizzes" fell through to Test).
        Assert.Equal("Lesson", (await AddAsync(student, "lessons", lesson.Item.Id)).Kind);
        var quizBookmark = await AddAsync(student, "Quizzes", quiz.Id);
        Assert.Equal("Quiz", quizBookmark.Kind);
        Assert.Equal(quizBookmark.Id, (await AddAsync(student, "qUiZzEs", quiz.Id)).Id); // the same bookmark: idempotent
        Assert.Equal("Test", (await AddAsync(student, "TESTS", test.Id)).Kind);
        foreach (var (kind, targetId) in new[] { ("lessons", lesson.Item.Id), ("LESSONS", lesson.Item.Id), ("Quizzes", quiz.Id), ("Tests", test.Id) })
        {
            Assert.True((await ReadAsync<StudentBookmarkStatusResponse>(await NoStoreAsync(HttpMethod.Get, $"{Mine}/bookmarks/{kind}/{targetId}", student))).Bookmarked, kind);
        }

        Assert.Equal(["Lesson", "Quiz", "Test"], (await ListBookmarksAsync(student, string.Empty)).Items.Select(item => item.Kind).Order());

        // Unknown kinds are 404 for every method: no status is read, no test is bookmarked, and no bookmark is removed.
        foreach (var kind in new[] { "lesson", "quiz", "test", "Test", "videos", "testsx", "xtests", "notes" })
        {
            foreach (var (method, targetId) in new[] { (HttpMethod.Get, test.Id), (HttpMethod.Put, unbookmarkedTest.Id), (HttpMethod.Delete, test.Id) })
            {
                using var refused = await Api.SendAsync(method, $"{Mine}/bookmarks/{kind}/{targetId}", student);
                Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
                Assert.DoesNotContain("bookmarked", await refused.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
            }
        }

        Assert.False((await ReadAsync<StudentBookmarkStatusResponse>(await NoStoreAsync(HttpMethod.Get, $"{Mine}/bookmarks/tests/{unbookmarkedTest.Id}", student))).Bookmarked);
        Assert.Equal(3, (await ListBookmarksAsync(student, string.Empty)).TotalCount);

        // Removing in another letter case removes that kind's bookmark (before the fix: 204 with nothing removed).
        Assert.Equal(HttpStatusCode.NoContent, (await NoStoreAsync(HttpMethod.Delete, $"{Mine}/bookmarks/Quizzes/{quiz.Id}", student)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await NoStoreAsync(HttpMethod.Delete, $"{Mine}/bookmarks/LESSONS/{lesson.Item.Id}", student)).StatusCode);
        Assert.Equal(["Test"], (await ListBookmarksAsync(student, string.Empty)).Items.Select(item => item.Kind));
        Assert.Equal(HttpStatusCode.NoContent, (await NoStoreAsync(HttpMethod.Delete, $"{Mine}/bookmarks/tests/{test.Id}", student)).StatusCode);
        Assert.Equal(0, (await ListBookmarksAsync(student, string.Empty)).TotalCount);
    }

    // ---------------------------------------------------------------- notes

    [Fact]
    public async Task Notes_AreCreatedReadUpdatedAndDeleted_WithOptimisticConcurrency_AsPlainNfcText()
    {
        var setup = await SetupAsync(Class9);
        var lesson = await PublishedLessonAsync(setup, "Note lesson MARK-NOTE");
        var student = await _kit.StudentAsync(Class9);

        // No note yet: exactly 204, with no body and no content type.
        using (var none = await NoStoreAsync(HttpMethod.Get, $"{Mine}/notes/{lesson.Item.Id}", student))
        {
            Assert.Equal(HttpStatusCode.NoContent, none.StatusCode);
            Assert.Empty(await none.Content.ReadAsByteArrayAsync());
            Assert.Null(none.Content.Headers.ContentType);
        }

        // Created on a Locked lesson: trimmed, NFC, markup kept as text.
        var created = await SaveNoteAsync(student, lesson.Item.Id, "  café <b>bold?</b> ", null);
        Assert.Equal(("café <b>bold?</b>", 1, "Locked", (short)9), (created.Body, created.Version, created.LessonState, created.Grade));
        Assert.Contains("MARK-NOTE", created.LessonTitle, StringComparison.Ordinal);

        // Creating again, or updating from a stale version, is a conflict (bn and en messages); the right version steps it.
        var conflict = await AssertProblemAsync(await NoStoreAsync(HttpMethod.Put, $"{Mine}/notes/{lesson.Item.Id}", student, new SaveStudentNoteRequest("again", null), "bn"),
            HttpStatusCode.Conflict, StudentToolErrorCodes.NoteVersionConflict);
        Assert.Matches("[ঀ-৿]", conflict);
        factory.Clock.Advance(TimeSpan.FromSeconds(1));
        var updated = await SaveNoteAsync(student, lesson.Item.Id, "second", 1);
        Assert.Equal(("second", 2), (updated.Body, updated.Version));
        Assert.True(updated.UpdatedAt > updated.CreatedAt);
        var stale = await AssertProblemAsync(await NoStoreAsync(HttpMethod.Put, $"{Mine}/notes/{lesson.Item.Id}", student, new SaveStudentNoteRequest("SECRET-STALE", 1)),
            HttpStatusCode.Conflict, StudentToolErrorCodes.NoteVersionConflict);
        Assert.DoesNotContain("SECRET-STALE", stale, StringComparison.Ordinal);
        Assert.Equal("second", (await ReadAsync<StudentNoteResponse>(await NoStoreAsync(HttpMethod.Get, $"{Mine}/notes/{lesson.Item.Id}", student))).Body);

        // Validation: empty, too long, unknown fields; the text is never echoed.
        var tooLong = "SECRET-LONG" + new string('x', 5000);
        var invalid = await AssertProblemAsync(await NoStoreAsync(HttpMethod.Put, $"{Mine}/notes/{lesson.Item.Id}", student, new SaveStudentNoteRequest(tooLong, 2)),
            HttpStatusCode.BadRequest, "validation.failed");
        Assert.DoesNotContain("SECRET-LONG", invalid, StringComparison.Ordinal);
        Assert.Equal("The note must have 1 to 5,000 characters of text.", BodyMessage(invalid));
        var invalidBn = await AssertProblemAsync(await NoStoreAsync(HttpMethod.Put, $"{Mine}/notes/{lesson.Item.Id}", student, new SaveStudentNoteRequest(tooLong, 2), "bn"),
            HttpStatusCode.BadRequest, "validation.failed");
        Assert.Equal("নোটে 1 থেকে 5,000 অক্ষরের লেখা থাকতে হবে।", BodyMessage(invalidBn));
        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Put, $"{Mine}/notes/{lesson.Item.Id}", student, new SaveStudentNoteRequest("   ", 2)), HttpStatusCode.BadRequest, "validation.failed");
        await AssertProblemAsync(await Api.SendRawAsync(HttpMethod.Put, $"{Mine}/notes/{lesson.Item.Id}", student, """{"body":"x","version":2,"studentId":"00000000-0000-0000-0000-000000000001"}"""),
            HttpStatusCode.BadRequest, "validation.failed");
        await AssertProblemAsync(await Api.SendRawAsync(HttpMethod.Put, $"{Mine}/notes/{lesson.Item.Id}", student, """{"version":2}"""), HttpStatusCode.BadRequest, "validation.failed");

        // Listed newest change first; the lesson withdrawn: the Student keeps the text, without the lesson's title.
        var second = await PublishedLessonAsync(setup, "Second note lesson");
        factory.Clock.Advance(TimeSpan.FromSeconds(1));
        await SaveNoteAsync(student, second.Item.Id, "other", null);
        Assert.Equal([second.Item.Id, lesson.Item.Id], (await ListNotesAsync(student, string.Empty)).Items.Select(note => note.ItemId));
        await WithdrawAsync(setup, lesson);
        using (var listed = await NoStoreAsync(HttpMethod.Get, $"{Mine}/notes?classId={Class9}", student))
        {
            var body = await listed.Content.ReadAsStringAsync();
            Assert.DoesNotContain("MARK-NOTE", body, StringComparison.Ordinal);
            var withdrawn = JsonSerializer.Deserialize<PagedResponse<StudentNoteResponse>>(body, Json)!.Items.Single(note => note.ItemId == lesson.Item.Id);
            Assert.Equal(("second", "Unavailable", (string?)null, (Guid?)null), (withdrawn.Body, withdrawn.LessonState, withdrawn.LessonTitle, withdrawn.SubjectId));
        }

        // Its note can no longer change, but can be read and deleted for good.
        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Put, $"{Mine}/notes/{lesson.Item.Id}", student, new SaveStudentNoteRequest("third", 2)),
            HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        Assert.Equal("Unavailable", (await ReadAsync<StudentNoteResponse>(await NoStoreAsync(HttpMethod.Get, $"{Mine}/notes/{lesson.Item.Id}", student))).LessonState);
        Assert.Equal(HttpStatusCode.NoContent, (await NoStoreAsync(HttpMethod.Delete, $"{Mine}/notes/{lesson.Item.Id}", student)).StatusCode);
        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Delete, $"{Mine}/notes/{lesson.Item.Id}", student), HttpStatusCode.NotFound, StudentToolErrorCodes.NoteNotFound);
        Assert.Equal("0", Api.Db.Single($"SELECT count(*) FROM student_tools.notes WHERE content_item_id = '{lesson.Item.Id}'"));

        // PostgreSQL's [[:space:]] (the ck_notes_body check) and .NET's whitespace: control characters only are text and
        // are saved; no-break spaces, whitespace only to .NET, are trimmed away and refused as empty. Neither is a 500.
        var spaces = await PublishedLessonAsync(setup, "Whitespace lesson");
        Assert.Equal("\u001C\u001D\u001E\u001F", (await SaveNoteAsync(student, spaces.Item.Id, "\u001C\u001D\u001E\u001F", null)).Body);
        Assert.Equal(HttpStatusCode.NoContent, (await NoStoreAsync(HttpMethod.Delete, $"{Mine}/notes/{spaces.Item.Id}", student)).StatusCode);
        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Put, $"{Mine}/notes/{spaces.Item.Id}", student, new SaveStudentNoteRequest("\u00A0\u1680\u2007\u202F", null)),
            HttpStatusCode.BadRequest, "validation.failed");

        // The note text never reaches the audit log.
        Assert.Equal("0", Api.Db.Single("SELECT count(*) FROM audit.audit_logs WHERE changes::text LIKE '%second%' OR changes::text LIKE '%SECRET%'"));
    }

    [Fact]
    public async Task ConcurrentNoteEdits_OneWins_TheOtherIsAConflict()
    {
        var setup = await SetupAsync(Class10);
        var lesson = await PublishedLessonAsync(setup, "Concurrent note lesson");
        var student = await _kit.StudentAsync(Class10);
        await SaveNoteAsync(student, lesson.Item.Id, "start", null);
        factory.Clock.Advance(TimeSpan.FromSeconds(1));

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(index =>
            Api.SendAsync(HttpMethod.Put, $"{Mine}/notes/{lesson.Item.Id}", student, new SaveStudentNoteRequest($"edit {index}", 1))));

        Assert.Equal(1, responses.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal(3, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal("2", Api.Db.Single($"SELECT version FROM student_tools.notes WHERE content_item_id = '{lesson.Item.Id}'"));
        foreach (var response in responses)
        {
            response.Dispose();
        }

        // Concurrent creates of the same note: one note.
        var fresh = await PublishedLessonAsync(setup, "Concurrent create lesson");
        var creates = await Task.WhenAll(Enumerable.Range(0, 4).Select(index =>
            Api.SendAsync(HttpMethod.Put, $"{Mine}/notes/{fresh.Item.Id}", student, new SaveStudentNoteRequest($"create {index}", null))));
        Assert.Equal(1, creates.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal("1", Api.Db.Single($"SELECT count(*) FROM student_tools.notes WHERE content_item_id = '{fresh.Item.Id}'"));
        foreach (var response in creates)
        {
            response.Dispose();
        }
    }

    // ---------------------------------------------------------------- limits

    [Fact]
    public async Task Limits_AThousandBookmarksAndNotes_HoldUnderConcurrency_AndInTheDatabase()
    {
        var setup = await SetupAsync(Class11);
        var student = await _kit.StudentAsync(Class11);
        SeedLessons(student.UserId, setup.Author.UserId, Class11, 999, bookmarks: true, notes: true);
        var lessons = new List<ContentItemDetailResponse>();
        for (var index = 0; index < 4; index++)
        {
            lessons.Add(await PublishedLessonAsync(setup, $"Limit lesson {index}"));
        }

        // 999 held: of four concurrent adds exactly one fits; the rest are 422, in bn and en.
        var adds = await Task.WhenAll(lessons.Select(lesson => Api.SendAsync(HttpMethod.Put, $"{Mine}/bookmarks/lessons/{lesson.Item.Id}", student)));
        Assert.Equal(1, adds.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal(3, adds.Count(response => response.StatusCode == HttpStatusCode.UnprocessableEntity));
        foreach (var response in adds)
        {
            response.Dispose();
        }

        Assert.Equal("1000", Api.Db.Single($"SELECT count(*) FROM student_tools.bookmarks WHERE student_id = '{student.UserId}'"));
        var bookmarked = lessons.Single(lesson => Api.Db.Single($"SELECT count(*) FROM student_tools.bookmarks WHERE content_item_id = '{lesson.Item.Id}'") == "1");
        Assert.Equal(HttpStatusCode.OK, (await NoStoreAsync(HttpMethod.Put, $"{Mine}/bookmarks/lessons/{bookmarked.Item.Id}", student)).StatusCode); // idempotent at the limit
        var limit = await AssertProblemAsync(await NoStoreAsync(HttpMethod.Put, $"{Mine}/bookmarks/lessons/{lessons.First(lesson => lesson != bookmarked).Item.Id}", student, language: "bn"),
            HttpStatusCode.UnprocessableEntity, StudentToolErrorCodes.BookmarkLimitReached);
        Assert.Matches("[ঀ-৿]", limit);

        var notes = await Task.WhenAll(lessons.Select(lesson =>
            Api.SendAsync(HttpMethod.Put, $"{Mine}/notes/{lesson.Item.Id}", student, new SaveStudentNoteRequest("limit", null))));
        Assert.Equal(1, notes.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal(3, notes.Count(response => response.StatusCode == HttpStatusCode.UnprocessableEntity));
        foreach (var response in notes)
        {
            response.Dispose();
        }

        // The database refuses the 1,001st directly too.
        var extra = lessons.First(lesson => lesson != bookmarked).Item.Id;
        Assert.Contains("at most 1000 bookmarks", _kit.DbError(
            $"INSERT INTO student_tools.bookmarks (id, student_id, target_kind, content_item_id, class_id, created_at) VALUES ('{Guid.NewGuid()}', '{student.UserId}', 'Lesson', '{extra}', '{Class11}', now())"),
            StringComparison.Ordinal);
        Assert.Contains("at most 1000 notes", _kit.DbError(
            $"INSERT INTO student_tools.notes (id, student_id, content_item_id, class_id, body, version, created_at, updated_at) VALUES ('{Guid.NewGuid()}', '{student.UserId}', '{lessons.First(lesson => Api.Db.Single($"SELECT count(*) FROM student_tools.notes WHERE content_item_id = '{lesson.Item.Id}'") == "0" && lesson.Item.Id != extra).Item.Id}', '{Class11}', 'x', 1, now(), now())"),
            StringComparison.Ordinal);
    }

    [Fact]
    public async Task Limits_BookmarksAndNotesOfARevokedClass_StillCount_AndClearingTheirPlaceholdersFreesSlots()
    {
        var revoked = await SetupAsync(Class7);
        var kept = await SetupAsync(Class10);
        var lesson = await PublishedLessonAsync(kept, "Slot lesson");
        var student = await _kit.StudentAsync(Class7, Class10);
        SeedLessons(student.UserId, revoked.Author.UserId, Class7, 1000, bookmarks: true, notes: true);
        TestClassAccess.Revoke(Api.Db, student.UserId, revoked.Author.UserId, Class7);

        // Every stored bookmark counts (owner decision, 2026-12-22): an add in the approved class is refused.
        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Put, $"{Mine}/bookmarks/lessons/{lesson.Item.Id}", student),
            HttpStatusCode.UnprocessableEntity, StudentToolErrorCodes.BookmarkLimitReached);

        // They are all listed, as bare placeholders, so the Student can see what to remove.
        var page = await ListBookmarksAsync(student, "?pageSize=100&kind=Lesson");
        Assert.Equal((1000, 100), (page.TotalCount, page.Items.Count));
        Assert.All(page.Items, item => Assert.Equal(
            ((Guid?)null, (Guid?)null, (short?)null, "Unavailable", (string?)null), (item.TargetId, item.ClassId, item.Grade, item.State, item.Title)));
        Assert.Equal(0, (await ListBookmarksAsync(student, "?kind=Quiz")).TotalCount);

        // Clearing one placeholder frees exactly one slot.
        Assert.Equal(HttpStatusCode.NoContent, (await NoStoreAsync(HttpMethod.Delete, $"{Mine}/bookmarks/{page.Items[0].Id}", student)).StatusCode);
        Assert.Equal(lesson.Item.Id, (await AddAsync(student, "lessons", lesson.Item.Id)).TargetId);
        Assert.Equal("1000", Api.Db.Single($"SELECT count(*) FROM student_tools.bookmarks WHERE student_id = '{student.UserId}'"));

        // Notes alike (owner decision, 2026-12-23): every stored note counts, a new one is refused ...
        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Put, $"{Mine}/notes/{lesson.Item.Id}", student, new SaveStudentNoteRequest("new", null)),
            HttpStatusCode.UnprocessableEntity, StudentToolErrorCodes.NoteLimitReached);

        // ... all are listed as bare placeholders, without their text, lesson or class ...
        string notesBody;
        using (var listed = await NoStoreAsync(HttpMethod.Get, $"{Mine}/notes?pageSize=100", student))
        {
            notesBody = await listed.Content.ReadAsStringAsync();
        }

        Assert.DoesNotContain("seeded", notesBody, StringComparison.Ordinal);
        Assert.DoesNotContain(Class7.ToString(), notesBody, StringComparison.OrdinalIgnoreCase);
        var notes = JsonSerializer.Deserialize<PagedResponse<StudentNoteResponse>>(notesBody, Json)!;
        Assert.Equal((1000, 100), (notes.TotalCount, notes.Items.Count));
        Assert.All(notes.Items, item => Assert.Equal(
            ((Guid?)null, (Guid?)null, (short?)null, (string?)null, (int?)null, "Unavailable", (string?)null),
            (item.ItemId, item.ClassId, item.Grade, item.Body, item.Version, item.LessonState, item.LessonTitle)));

        // ... and deleting one by its id frees exactly one slot.
        using (var deleted = await NoStoreAsync(HttpMethod.Delete, $"{Mine}/notes/by-id/{notes.Items[0].Id}", student))
        {
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
            Assert.Empty(await deleted.Content.ReadAsByteArrayAsync());
        }

        Assert.Equal("0", Api.Db.Single($"SELECT count(*) FROM student_tools.notes WHERE id = '{notes.Items[0].Id}'"));
        Assert.Equal("new", (await SaveNoteAsync(student, lesson.Item.Id, "new", null)).Body);
        Assert.Equal("1000", Api.Db.Single($"SELECT count(*) FROM student_tools.notes WHERE student_id = '{student.UserId}'"));
    }

    [Fact]
    public async Task NoteList_ReadsTheTextOnlyOfReadableClasses_ThePlaceholdersTextIsNeverLoaded()
    {
        var readable = await SetupAsync(Class5);
        var revoked = await SetupAsync(Class6);
        var readableLesson = await PublishedLessonAsync(readable, "Readable note lesson");
        var revokedLesson = await PublishedLessonAsync(revoked, "Revoked note lesson");
        var student = await _kit.StudentAsync(Class5, Class6);
        await SaveNoteAsync(student, readableLesson.Item.Id, "READABLE-TEXT", null);
        await SaveNoteAsync(student, revokedLesson.Item.Id, "UNREADABLE-TEXT", null);

        // The query itself, against the real database: the text of a note outside the readable classes is not selected.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var reads = scope.ServiceProvider.GetRequiredService<INoteReadQueries>();
            var (rows, total) = await reads.ListAsync(student.UserId, null, [Class5], 1, 20);
            Assert.Equal(2, total);
            Assert.Equal("READABLE-TEXT", rows.Single(row => row.ClassId == Class5).Body);
            Assert.Null(rows.Single(row => row.ClassId == Class6).Body);
            var (none, _) = await reads.ListAsync(student.UserId, null, [], 1, 20);
            Assert.All(none, row => Assert.Null(row.Body));
            var (filtered, filteredTotal) = await reads.ListAsync(student.UserId, [Class5], [Class5, Class6], 1, 20);
            Assert.Equal((1, "READABLE-TEXT"), (filteredTotal, Assert.Single(filtered).Body));

            // And the SQL itself selects the text only inside a CASE on the readable classes (never evaluated in memory).
            var capture = new SqlCapture();
            var options = new DbContextOptionsBuilder<AppDbContext>(scope.ServiceProvider.GetRequiredService<DbContextOptions<AppDbContext>>())
                .AddInterceptors(capture).Options;
            await using var db = new AppDbContext(options);
            await new NoteReadQueries(db).ListAsync(student.UserId, null, [Class5], 1, 20);
            var select = Assert.Single(capture.Commands, sql => sql.Contains("body", StringComparison.Ordinal));
            Assert.Matches(@"CASE\s+WHEN[^;]*THEN\s+\S*body\S*\s+END", select);
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(select, @"\bbody\b"));
        }

        // Through the API: the approved note keeps its text; after revocation the placeholder has none.
        TestClassAccess.Revoke(Api.Db, student.UserId, revoked.Author.UserId, Class6);
        var listed = await ListNotesAsync(student, string.Empty);
        Assert.Equal("READABLE-TEXT", Assert.Single(listed.Items, item => item.ItemId == readableLesson.Item.Id).Body);
        Assert.Null(Assert.Single(listed.Items, item => item.ItemId is null).Body);
    }

    [Fact]
    public async Task SingleNoteRead_SelectsTheTextOnlyForReadableClasses_ReadAndDeleteByLessonAnswerAsBefore()
    {
        var setup = await SetupAsync(Class7);
        var lesson = await PublishedLessonAsync(setup, "Single note lesson");
        var deletable = await PublishedLessonAsync(setup, "Deletable note lesson");
        var student = await _kit.StudentAsync(Class7);
        await SaveNoteAsync(student, lesson.Item.Id, "SINGLE-HIDDEN-TEXT", null);
        await SaveNoteAsync(student, deletable.Item.Id, "DELETE-ME", null);

        // The query itself, against the real database: the text is selected only for a readable class.
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var reads = scope.ServiceProvider.GetRequiredService<INoteReadQueries>();
            Assert.Equal("SINGLE-HIDDEN-TEXT", (await reads.GetAsync(student.UserId, lesson.Item.Id, [Class7]))!.Body);
            var hidden = (await reads.GetAsync(student.UserId, lesson.Item.Id, []))!;
            Assert.Equal((Class7, 1, (string?)null), (hidden.ClassId, hidden.Version, hidden.Body));
            Assert.Null(await reads.GetAsync(student.UserId, Guid.NewGuid(), [Class7]));

            var capture = new SqlCapture();
            var options = new DbContextOptionsBuilder<AppDbContext>(scope.ServiceProvider.GetRequiredService<DbContextOptions<AppDbContext>>())
                .AddInterceptors(capture).Options;
            await using var db = new AppDbContext(options);
            await new NoteReadQueries(db).GetAsync(student.UserId, lesson.Item.Id, []);
            var select = Assert.Single(capture.Commands, sql => sql.Contains("body", StringComparison.Ordinal));
            Assert.Matches(@"CASE\s+WHEN[^;]*THEN\s+\S*body\S*\s+END", select);
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(select, @"\bbody\b"));
        }

        // Through the API, an approved class answers exactly as before: the text is read, a delete by lesson works.
        Assert.Equal("SINGLE-HIDDEN-TEXT", (await ReadAsync<StudentNoteResponse>(await NoStoreAsync(HttpMethod.Get, $"{Mine}/notes/{lesson.Item.Id}", student))).Body);
        Assert.Equal(HttpStatusCode.NoContent, (await NoStoreAsync(HttpMethod.Delete, $"{Mine}/notes/{deletable.Item.Id}", student)).StatusCode);

        // A revoked class answers exactly as before too: reading is an empty 204, deleting by lesson 404, the note is kept.
        TestClassAccess.Revoke(Api.Db, student.UserId, setup.Author.UserId, Class7);
        using (var read = await NoStoreAsync(HttpMethod.Get, $"{Mine}/notes/{lesson.Item.Id}", student))
        {
            Assert.Equal(HttpStatusCode.NoContent, read.StatusCode);
            Assert.Empty(await read.Content.ReadAsByteArrayAsync());
        }

        var refused = await AssertProblemAsync(await NoStoreAsync(HttpMethod.Delete, $"{Mine}/notes/{lesson.Item.Id}", student), HttpStatusCode.NotFound, StudentToolErrorCodes.NoteNotFound);
        Assert.DoesNotContain("SINGLE-HIDDEN-TEXT", refused, StringComparison.Ordinal);
        Assert.Equal("SINGLE-HIDDEN-TEXT", Api.Db.Single($"SELECT body FROM student_tools.notes WHERE student_id = '{student.UserId}'"));
    }

    [Fact]
    public async Task Notes_OfALessonNoLongerAvailable_AreDeletedByTheirId_WhileChangingThemStaysRefused()
    {
        var setup = await SetupAsync(Class8);
        var lesson = await PublishedLessonAsync(setup, "Withdrawn note lesson");
        var student = await _kit.StudentAsync(Class8);
        var note = await SaveNoteAsync(student, lesson.Item.Id, "MY-WITHDRAWN-NOTE", null);
        await WithdrawAsync(setup, lesson);

        // The rules for reading and changing it are unchanged: listed in its approved class without the lesson's title,
        // and the lesson can no longer take a change.
        var listed = Assert.Single((await ListNotesAsync(student, string.Empty)).Items);
        Assert.Equal((note.Id, "Unavailable", (string?)null), (listed.Id, listed.LessonState, listed.LessonTitle));
        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Put, $"{Mine}/notes/{lesson.Item.Id}", student, new SaveStudentNoteRequest("changed", note.Version)),
            HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);

        using (var deleted = await NoStoreAsync(HttpMethod.Delete, $"{Mine}/notes/by-id/{note.Id}", student))
        {
            Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
            Assert.Empty(await deleted.Content.ReadAsByteArrayAsync());
        }

        Assert.Equal("0", Api.Db.Single($"SELECT count(*) FROM student_tools.notes WHERE student_id = '{student.UserId}'"));
        Assert.Equal(0, (await ListNotesAsync(student, string.Empty)).TotalCount);
    }

    // ---------------------------------------------------------------- isolation and roles

    [Fact]
    public async Task Isolation_OtherStudentsStaffAndAnonymousCallers_SeeNothing_AndARevokedClassHidesItsTools()
    {
        var setup = await SetupAsync(Class12);
        var lesson = await PublishedLessonAsync(setup, "Isolation lesson");
        var owner = await _kit.StudentAsync(Class12);
        var other = await _kit.StudentAsync(Class12);
        var ownerBookmark = await AddAsync(owner, "lessons", lesson.Item.Id);
        var ownerNote = await SaveNoteAsync(owner, lesson.Item.Id, "OWNER-NOTE", null);

        // Another Student: nothing of the owner's is listed, read, changed or deleted.
        Assert.Equal(0, (await ListBookmarksAsync(other, string.Empty)).TotalCount);
        Assert.False((await ReadAsync<StudentBookmarkStatusResponse>(await NoStoreAsync(HttpMethod.Get, $"{Mine}/bookmarks/lessons/{lesson.Item.Id}", other))).Bookmarked);
        Assert.Equal(0, (await ListNotesAsync(other, string.Empty)).TotalCount);
        Assert.Equal(HttpStatusCode.NoContent, (await NoStoreAsync(HttpMethod.Get, $"{Mine}/notes/{lesson.Item.Id}", other)).StatusCode);
        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Put, $"{Mine}/notes/{lesson.Item.Id}", other, new SaveStudentNoteRequest("overwrite", 1)), HttpStatusCode.NotFound, StudentToolErrorCodes.NoteNotFound);
        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Delete, $"{Mine}/notes/{lesson.Item.Id}", other), HttpStatusCode.NotFound, StudentToolErrorCodes.NoteNotFound);
        Assert.Equal(HttpStatusCode.NoContent, (await NoStoreAsync(HttpMethod.Delete, $"{Mine}/bookmarks/lessons/{lesson.Item.Id}", other)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await NoStoreAsync(HttpMethod.Delete, $"{Mine}/bookmarks/{ownerBookmark.Id}", other)).StatusCode); // 204, but nothing of the owner's is deleted
        // Deleting a note by id: another Student's id and an unknown id are the same empty 204, and nothing is deleted.
        foreach (var id in new[] { ownerNote.Id, Guid.NewGuid() })
        {
            using var same = await NoStoreAsync(HttpMethod.Delete, $"{Mine}/notes/by-id/{id}", other);
            Assert.Equal(HttpStatusCode.NoContent, same.StatusCode);
            Assert.Empty(await same.Content.ReadAsByteArrayAsync());
            Assert.Null(same.Content.Headers.ContentType);
        }

        Assert.Equal(("1", "OWNER-NOTE"), (
            Api.Db.Single($"SELECT count(*) FROM student_tools.bookmarks WHERE student_id = '{owner.UserId}'"),
            Api.Db.Single($"SELECT body FROM student_tools.notes WHERE student_id = '{owner.UserId}'")));

        // Staff are 403 and anonymous callers 401 on every route, with no-store.
        var admin = await _kit.AdminAsync(Class12);
        var superAdmin = await TestSessions.CreateAsync(factory);
        foreach (var (method, path) in Routes(lesson.Item.Id))
        {
            foreach (var staff in new[] { admin, superAdmin })
            {
                using var forbidden = await Api.SendAsync(method, path, staff, method == HttpMethod.Put && path.Contains("/notes/", StringComparison.Ordinal) ? new SaveStudentNoteRequest("x", null) : null);
                Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
            }

            using var anonymous = await Api.SendAsync(method, path, null);
            Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        }

        // A revoked class: its bookmark and its note are listed only as bare placeholders (no target, text, class, grade
        // or title); the bookmark is not found by its target, and the note can be neither read, changed nor deleted by its
        // lesson. Both are kept until the owner deletes them by id.
        TestClassAccess.Revoke(Api.Db, owner.UserId, setup.Author.UserId, Class12);
        using (var listed = await NoStoreAsync(HttpMethod.Get, $"{Mine}/bookmarks", owner))
        {
            var body = await listed.Content.ReadAsStringAsync();
            Assert.DoesNotContain(lesson.Item.Id.ToString(), body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Class12.ToString(), body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Isolation lesson", body, StringComparison.Ordinal);
            var placeholder = Assert.Single(JsonSerializer.Deserialize<PagedResponse<StudentBookmarkResponse>>(body, Json)!.Items);
            Assert.Equal(ownerBookmark with { TargetId = null, ClassId = null, Grade = null, State = "Unavailable", Title = null, Language = null, IsFallback = null, SubjectId = null, LessonKind = null }, placeholder);
        }

        using (var listed = await NoStoreAsync(HttpMethod.Get, $"{Mine}/notes", owner))
        {
            var body = await listed.Content.ReadAsStringAsync();
            Assert.DoesNotContain("OWNER-NOTE", body, StringComparison.Ordinal);
            Assert.DoesNotContain(lesson.Item.Id.ToString(), body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(Class12.ToString(), body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Isolation lesson", body, StringComparison.Ordinal);
            var placeholder = Assert.Single(JsonSerializer.Deserialize<PagedResponse<StudentNoteResponse>>(body, Json)!.Items);
            Assert.Equal(ownerNote with
            {
                ItemId = null, ClassId = null, Grade = null, Body = null, Version = null, LessonState = "Unavailable",
                LessonTitle = null, Language = null, IsFallback = null, SubjectId = null,
            }, placeholder);
        }

        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Get, $"{Mine}/notes?classId={Class12}", owner), HttpStatusCode.NotFound, AcademicErrorCodes.ClassNotFound);
        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Put, $"{Mine}/notes/{lesson.Item.Id}", owner, new SaveStudentNoteRequest("changed", ownerNote.Version)),
            HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        Assert.False((await ReadAsync<StudentBookmarkStatusResponse>(await NoStoreAsync(HttpMethod.Get, $"{Mine}/bookmarks/lessons/{lesson.Item.Id}", owner))).Bookmarked);
        Assert.Equal(HttpStatusCode.NoContent, (await NoStoreAsync(HttpMethod.Get, $"{Mine}/notes/{lesson.Item.Id}", owner)).StatusCode);
        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Delete, $"{Mine}/notes/{lesson.Item.Id}", owner), HttpStatusCode.NotFound, StudentToolErrorCodes.NoteNotFound);
        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Delete, $"{Mine}/bookmarks/lessons/{lesson.Item.Id}", owner), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Put, $"{Mine}/bookmarks/lessons/{lesson.Item.Id}", owner), HttpStatusCode.NotFound, ContentErrorCodes.ItemNotFound);
        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Get, $"{Mine}/bookmarks?classId={Class12}", owner), HttpStatusCode.NotFound, AcademicErrorCodes.ClassNotFound);
        Assert.Equal("1", Api.Db.Single($"SELECT count(*) FROM student_tools.notes WHERE student_id = '{owner.UserId}'"));

        // The database guards ownership and target integrity.
        Assert.Contains("belongs to a Student account", _kit.DbError(
            $"INSERT INTO student_tools.bookmarks (id, student_id, target_kind, content_item_id, class_id, created_at) VALUES ('{Guid.NewGuid()}', '{admin.UserId}', 'Lesson', '{lesson.Item.Id}', '{Class12}', now())"),
            StringComparison.Ordinal);
        Assert.Contains("the target's class", _kit.DbError(
            $"INSERT INTO student_tools.bookmarks (id, student_id, target_kind, content_item_id, class_id, created_at) VALUES ('{Guid.NewGuid()}', '{other.UserId}', 'Lesson', '{lesson.Item.Id}', '{Class5}', now())"),
            StringComparison.Ordinal);
        Assert.Contains("ck_bookmarks_target", _kit.DbError(
            $"INSERT INTO student_tools.bookmarks (id, student_id, target_kind, content_item_id, test_id, class_id, created_at) VALUES ('{Guid.NewGuid()}', '{other.UserId}', 'Lesson', '{lesson.Item.Id}', '{Guid.NewGuid()}', '{Class12}', now())"),
            StringComparison.Ordinal);
        Assert.Contains("not allowed", _kit.DbError($"UPDATE student_tools.bookmarks SET created_at = now() WHERE student_id = '{owner.UserId}'"), StringComparison.Ordinal);
        Assert.Contains("only a note's text changes", _kit.DbError($"UPDATE student_tools.notes SET student_id = '{other.UserId}' WHERE student_id = '{owner.UserId}'"), StringComparison.Ordinal);
        Assert.Contains("one version step", _kit.DbError($"UPDATE student_tools.notes SET body = 'x', version = version + 5 WHERE student_id = '{owner.UserId}'"), StringComparison.Ordinal);
        Assert.Contains("not allowed", _kit.DbError("TRUNCATE student_tools.notes"), StringComparison.Ordinal);

        // The owner clears the placeholder by its id: only their own row goes, and the lesson stays closed to them.
        Assert.Equal(HttpStatusCode.NoContent, (await NoStoreAsync(HttpMethod.Delete, $"{Mine}/bookmarks/{ownerBookmark.Id}", owner)).StatusCode);
        Assert.Equal(0, (await ListBookmarksAsync(owner, string.Empty)).TotalCount);
        Assert.Equal("0", Api.Db.Single($"SELECT count(*) FROM student_tools.bookmarks WHERE student_id = '{owner.UserId}'"));
        Assert.Equal(HttpStatusCode.NoContent, (await NoStoreAsync(HttpMethod.Delete, $"{Mine}/bookmarks/{ownerBookmark.Id}", owner)).StatusCode); // again: still 204

        // The owner deletes the note's placeholder by its id, for good: an empty 204, again 204 when it is gone.
        Assert.Equal("OWNER-NOTE", Api.Db.Single($"SELECT body FROM student_tools.notes WHERE id = '{ownerNote.Id}'"));
        for (var attempt = 0; attempt < 2; attempt++)
        {
            using var gone = await NoStoreAsync(HttpMethod.Delete, $"{Mine}/notes/by-id/{ownerNote.Id}", owner);
            Assert.Equal(HttpStatusCode.NoContent, gone.StatusCode);
            Assert.Empty(await gone.Content.ReadAsByteArrayAsync());
        }

        Assert.Equal("0", Api.Db.Single($"SELECT count(*) FROM student_tools.notes WHERE student_id = '{owner.UserId}'"));
        Assert.Equal(0, (await ListNotesAsync(owner, string.Empty)).TotalCount);
        using (var closed = await Api.SendAsync(HttpMethod.Get, $"/api/v1/me/content/items/{lesson.Item.Id}", owner))
        {
            Assert.Equal(HttpStatusCode.NotFound, closed.StatusCode);
        }
    }

    [Fact]
    public async Task DeletesById_NeedTheAntiforgeryToken_AndAnAllowedOrigin_AndDeleteNothingWithout()
    {
        var setup = await SetupAsync(Class9);
        var lesson = await PublishedLessonAsync(setup, "Csrf lesson");
        var student = await _kit.StudentAsync(Class9);
        var bookmark = await AddAsync(student, "lessons", lesson.Item.Id);
        var note = await SaveNoteAsync(student, lesson.Item.Id, "csrf", null);
        using var client = factory.CreateClient(new() { BaseAddress = TestFrontend.BaseAddress });
        var csrf = await TestFrontend.FetchCsrfAsync(client, student.Cookie);

        foreach (var path in new[] { $"{Mine}/bookmarks/{bookmark.Id}", $"{Mine}/notes/by-id/{note.Id}" })
        {
            using (var noCsrf = new HttpRequestMessage(HttpMethod.Delete, path))
            {
                noCsrf.Headers.Add("Origin", TestFrontend.Origin);
                noCsrf.Headers.Add("Cookie", student.Cookie);
                await AssertProblemAsync(await client.SendAsync(noCsrf), HttpStatusCode.Forbidden, "auth.csrf_invalid");
            }

            using var foreign = new HttpRequestMessage(HttpMethod.Delete, path);
            foreign.Headers.Add("Origin", "https://evil.example");
            foreign.Headers.Add("Cookie", $"{student.Cookie}; {csrf.Cookie}");
            foreign.Headers.Add("X-CSRF-TOKEN", csrf.RequestToken);
            await AssertProblemAsync(await client.SendAsync(foreign), HttpStatusCode.Forbidden, "auth.origin_invalid");
        }

        Assert.Equal(("1", "1"), (
            Api.Db.Single($"SELECT count(*) FROM student_tools.bookmarks WHERE id = '{bookmark.Id}'"),
            Api.Db.Single($"SELECT count(*) FROM student_tools.notes WHERE id = '{note.Id}'")));
    }

    // ---------------------------------------------------------------- upcoming tests

    [Fact]
    public async Task UpcomingTests_AcrossApprovedClasses_PublishedVisibleAndOpenWithinFourteenDays_ByOpeningTime_WithoutQuestionsOrResults()
    {
        var first = await SetupAsync(Class5);
        var second = await SetupAsync(Class8);
        var notApproved = await SetupAsync(Class9);
        factory.Clock.FreezeAt(TestTimeProvider.WholeSecondNow());
        var start = Now;
        var advance = TimeSpan.FromMinutes(20);
        var later = start + advance; // "now" when the list is read

        var openNow = await PublishedTestAsync(first, start.AddMinutes(-1), start.AddHours(2), "UPCOMING-OPEN");
        var inTwoDays = await PublishedTestAsync(second, start.AddDays(2), start.AddDays(3), "UPCOMING-TWO");
        var atTheBoundary = await PublishedTestAsync(first, later + StudentTestHandlers.UpcomingWindow, later + StudentTestHandlers.UpcomingWindow + TimeSpan.FromHours(1), "UPCOMING-EDGE");
        await PublishedTestAsync(first, later + StudentTestHandlers.UpcomingWindow + TimeSpan.FromSeconds(1), start.AddDays(20), "UPCOMING-BEYOND");
        await PublishedTestAsync(first, start.AddMinutes(-1), start.AddMinutes(10), "UPCOMING-CLOSED");
        await DraftTestAsync(first, start.AddDays(1), "UPCOMING-DRAFT");
        var hiddenChapter = _kit.PublishedChapter(second.Subject);
        await PublishedTestAsync(second, start.AddDays(1), start.AddDays(2), "UPCOMING-HIDDEN", "Chapter", hiddenChapter);
        Api.Db.Execute($"UPDATE academic.chapters SET status = 'Archived' WHERE id = '{hiddenChapter}'");
        await PublishedTestAsync(notApproved, start.AddDays(1), start.AddDays(2), "UPCOMING-OTHER-CLASS");
        factory.Clock.Advance(advance); // before signing in: the session's token is issued at the frozen "now"
        var student = await _kit.StudentAsync(Class5, Class8);
        factory.Entitlements.Grant(student.UserId, Class5); // Class 8 has none: its test is Locked

        using var response = await NoStoreAsync(HttpMethod.Get, $"{Mine}/tests/upcoming", student);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var upcoming = JsonSerializer.Deserialize<PagedResponse<StudentTestResponse>>(body, Json)!;
        Assert.Equal([openNow.Id, inTwoDays.Id, atTheBoundary.Id], upcoming.Items.Select(test => test.Id));
        Assert.Equal(3, upcoming.TotalCount);
        Assert.Equal(("Subscribed", "Open"), (upcoming.Items[0].Access, upcoming.Items[0].State));
        Assert.Equal(("Locked", Class8), (upcoming.Items[1].Access, upcoming.Items[1].ClassId));
        Assert.All(upcoming.Items, test => Assert.Null(test.LastResult));
        foreach (var secret in new[] { "Upcoming question", "\"questions\"", "isCorrect", "explanation", "BEYOND", "CLOSED", "DRAFT", "HIDDEN", "OTHER-CLASS" })
        {
            Assert.DoesNotContain(secret, body, StringComparison.OrdinalIgnoreCase);
        }

        // Paged (the dashboard reads five), validated, Students only.
        var page = await ReadAsync<PagedResponse<StudentTestResponse>>(await NoStoreAsync(HttpMethod.Get, $"{Mine}/tests/upcoming?page=2&pageSize=2", student));
        Assert.Equal([atTheBoundary.Id], page.Items.Select(test => test.Id));
        Assert.Equal(3, page.TotalCount);
        await AssertProblemAsync(await NoStoreAsync(HttpMethod.Get, $"{Mine}/tests/upcoming?pageSize=101", student), HttpStatusCode.BadRequest, "validation.failed");
        Assert.Equal(HttpStatusCode.Forbidden, (await Api.SendAsync(HttpMethod.Get, $"{Mine}/tests/upcoming", await _kit.AdminAsync(Class5))).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Api.SendAsync(HttpMethod.Get, $"{Mine}/tests/upcoming", null)).StatusCode);

        // A revoked class drops out at once.
        TestClassAccess.Revoke(Api.Db, student.UserId, first.Author.UserId, Class5);
        Assert.Equal([inTwoDays.Id], (await ReadAsync<PagedResponse<StudentTestResponse>>(await NoStoreAsync(HttpMethod.Get, $"{Mine}/tests/upcoming", student))).Items.Select(test => test.Id));
    }

    // ---------------------------------------------------------------- helpers

    private sealed record Setup(TestSessions.SignedIn Author, TestSessions.SignedIn Reviewer, Guid Subject);

    private async Task<Setup> SetupAsync(Guid classId)
    {
        var (author, reviewer) = await _kit.TwoAdminsAsync(classId);
        _kit.GrantAcademicAdmin(Permissions.ExamManage, Permissions.ExamGrade);
        return new Setup(author, reviewer, _kit.PublishedSubject(classId));
    }

    private async Task<ContentItemDetailResponse> PublishedLessonAsync(Setup setup, string title)
    {
        var created = await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Post, Items, setup.Author,
            new CreateTextNoteRequest("Subject", setup.Subject, [new(_kit.DefaultLanguage, title, "Body")])), HttpStatusCode.Created);
        return await _kit.ActAsync(setup.Reviewer, await _kit.ActAsync(setup.Author, created, null, "submit"), null, "approve-and-publish");
    }

    private async Task WithdrawAsync(Setup setup, ContentItemDetailResponse item)
    {
        var current = await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Get, $"{Items}/{item.Item.Id}", setup.Reviewer));
        var version = AssessmentTestKit.Version(current, 1);
        await ReadAsync<ContentItemDetailResponse>(await Api.SendAsync(HttpMethod.Post, $"{Items}/{item.Item.Id}/versions/{version.Id}/withdraw", setup.Reviewer,
            new WithdrawContentRequest(version.Version, "Other", "Outdated.")));
    }

    private async Task<ContentItemDetailResponse> PublishedQuestionAsync(Setup setup, bool reserve, string anchorKind = "Subject", Guid? anchor = null)
    {
        var question = await _kit.PublishAsync(setup.Author, setup.Reviewer,
            await _kit.CreateQuestionAsync(setup.Author, anchorKind, anchor ?? setup.Subject, $"Upcoming question {Guid.NewGuid()}", correct: [0], optionCount: 3));
        if (reserve)
        {
            await ReadAsync<QuestionReservationResponse>(await Api.SendAsync(HttpMethod.Put, $"{Tests}/question-reservations/{question.Item.Id}", setup.Author,
                new SetQuestionReservationRequest(true)));
        }

        return question;
    }

    private async Task<QuizResponse> PublishedQuizAsync(Setup setup)
    {
        var quiz = await ReadAsync<QuizResponse>(await Api.SendAsync(HttpMethod.Post, Quizzes, setup.Author,
            new CreateQuizRequest("Subject", setup.Subject, [new(_kit.DefaultLanguage, $"Bookmark quiz {Guid.NewGuid()}", null)], [new QuizRuleInput(null, 1)])),
            HttpStatusCode.Created);
        return await ReadAsync<QuizResponse>(await Api.SendAsync(HttpMethod.Post, $"{Quizzes}/{quiz.Id}/publish", setup.Reviewer, new QuizActionRequest(quiz.Version)));
    }

    private async Task<TestResponse> CreateTestAsync(Setup setup, DateTimeOffset opensAt, DateTimeOffset closesAt, string title, string anchorKind, Guid anchor)
    {
        var question = await PublishedQuestionAsync(setup, reserve: true, anchorKind, anchor);
        return await ReadAsync<TestResponse>(await Api.SendAsync(HttpMethod.Post, Tests, setup.Author, new CreateTestRequest(
            anchorKind, anchor, [new(_kit.DefaultLanguage, $"{title} {Guid.NewGuid()}", null)], 5, opensAt, closesAt, 1, [question.Item.Id])), HttpStatusCode.Created);
    }

    private async Task<TestResponse> PublishedTestAsync(
        Setup setup, DateTimeOffset opensAt, DateTimeOffset closesAt, string title = "Bookmark test", string anchorKind = "Subject", Guid? anchor = null)
    {
        var test = await CreateTestAsync(setup, opensAt, closesAt, title, anchorKind, anchor ?? setup.Subject);
        return await ReadAsync<TestResponse>(await Api.SendAsync(HttpMethod.Post, $"{Tests}/{test.Id}/publish", setup.Reviewer, new TestActionRequest(test.Version)));
    }

    private Task<TestResponse> DraftTestAsync(Setup setup, DateTimeOffset opensAt, string title) =>
        CreateTestAsync(setup, opensAt, opensAt.AddHours(1), title, "Subject", setup.Subject);

    /// <summary>Lessons (Draft TextNote items, as the database allows) with the Student's bookmarks and notes, by SQL.</summary>
    private void SeedLessons(Guid studentId, Guid authorId, Guid classId, int count, bool bookmarks, bool notes)
    {
        var bookmarkSql = bookmarks
            ? $"INSERT INTO student_tools.bookmarks (id, student_id, target_kind, content_item_id, class_id, created_at) SELECT gen_random_uuid(), '{studentId}', 'Lesson', id, '{classId}', now() FROM seeded;"
            : string.Empty;
        var noteSql = notes
            ? $"INSERT INTO student_tools.notes (id, student_id, content_item_id, class_id, body, version, created_at, updated_at) SELECT gen_random_uuid(), '{studentId}', id, '{classId}', 'seeded', 1, now(), now() FROM seeded;"
            : string.Empty;
        Api.Db.Execute($"""
            BEGIN;
            CREATE TEMP TABLE seeded ON COMMIT DROP AS SELECT gen_random_uuid() AS id FROM generate_series(1, {count});
            INSERT INTO content.items (id, class_id, anchor_kind, subject_id, chapter_id, topic_id, subtopic_id, content_type, status, created_by, created_at)
            SELECT id, '{classId}', 'Class', NULL, NULL, NULL, NULL, 'TextNote', 'Active', '{authorId}', now() FROM seeded;
            INSERT INTO content.versions (id, item_id, number, state, author_id, source_version_id, created_at)
            SELECT gen_random_uuid(), id, 1, 'Draft', '{authorId}', NULL, now() FROM seeded;
            {bookmarkSql}
            {noteSql}
            COMMIT;
            """, commandTimeoutSeconds: 120); // a thousand rows through the row triggers; slow on a loaded machine
    }

    private static IEnumerable<(HttpMethod Method, string Path)> Routes(Guid itemId) =>
    [
        (HttpMethod.Get, $"{Mine}/bookmarks"),
        (HttpMethod.Get, $"{Mine}/bookmarks/lessons/{itemId}"),
        (HttpMethod.Put, $"{Mine}/bookmarks/lessons/{itemId}"),
        (HttpMethod.Delete, $"{Mine}/bookmarks/lessons/{itemId}"),
        (HttpMethod.Delete, $"{Mine}/bookmarks/{itemId}"),
        (HttpMethod.Get, $"{Mine}/notes"),
        (HttpMethod.Get, $"{Mine}/notes/{itemId}"),
        (HttpMethod.Put, $"{Mine}/notes/{itemId}"),
        (HttpMethod.Delete, $"{Mine}/notes/{itemId}"),
        (HttpMethod.Delete, $"{Mine}/notes/by-id/{itemId}"),
        (HttpMethod.Get, $"{Mine}/tests/upcoming"),
    ];

    /// <summary>Sends as the caller and asserts the response, success or error, is never cached.</summary>
    private async Task<HttpResponseMessage> NoStoreAsync(HttpMethod method, string path, TestSessions.SignedIn caller, object? body = null, string language = "en")
    {
        var response = await Api.SendAsync(method, path, caller, body, language);
        Assert.True(response.Headers.CacheControl?.NoStore, $"{method} {path}: {response.StatusCode} without no-store");
        return response;
    }

    private async Task<StudentBookmarkResponse> AddAsync(TestSessions.SignedIn student, string kind, Guid targetId) =>
        await ReadAsync<StudentBookmarkResponse>(await NoStoreAsync(HttpMethod.Put, $"{Mine}/bookmarks/{kind}/{targetId}", student));

    private async Task<StudentNoteResponse> SaveNoteAsync(TestSessions.SignedIn student, Guid itemId, string text, int? version) =>
        await ReadAsync<StudentNoteResponse>(await NoStoreAsync(HttpMethod.Put, $"{Mine}/notes/{itemId}", student, new SaveStudentNoteRequest(text, version)));

    /// <summary>The single message of the <c>body</c> field in a <c>validation.failed</c> problem.</summary>
    private static string BodyMessage(string problem)
    {
        using var json = JsonDocument.Parse(problem);
        return json.RootElement.GetProperty("errors").GetProperty("body").EnumerateArray().Single().GetString()!;
    }

    private async Task<PagedResponse<StudentBookmarkResponse>> ListBookmarksAsync(TestSessions.SignedIn student, string query) =>
        await ReadAsync<PagedResponse<StudentBookmarkResponse>>(await NoStoreAsync(HttpMethod.Get, $"{Mine}/bookmarks{query}", student));

    private async Task<PagedResponse<StudentNoteResponse>> ListNotesAsync(TestSessions.SignedIn student, string query) =>
        await ReadAsync<PagedResponse<StudentNoteResponse>>(await NoStoreAsync(HttpMethod.Get, $"{Mine}/notes{query}", student));

    /// <summary>Records the SQL text of every reader command (test only).</summary>
    private sealed class SqlCapture : DbCommandInterceptor
    {
        public List<string> Commands { get; } = [];

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            Commands.Add(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
