using LearningPlatform.Application.Academic;
using LearningPlatform.Application.Academic.StudentBrowsing;
using LearningPlatform.Application.Assessment;
using LearningPlatform.Application.Assessment.Attempts;
using LearningPlatform.Application.Common.Abstractions;
using LearningPlatform.Application.Content;
using LearningPlatform.Application.Identity.Authorization;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Application.StudentTools;
using LearningPlatform.Application.Subscription;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Contracts.Common;
using LearningPlatform.Contracts.StudentTools;
using LearningPlatform.Domain.Academic;
using LearningPlatform.Domain.Content;
using LearningPlatform.Domain.Identity;
using LearningPlatform.Domain.StudentTools;
using LearningPlatform.UnitTests.TestSupport;

namespace LearningPlatform.UnitTests.Application.StudentTools;

/// <summary>
/// L9a: the note text rules (trim, NFC, length, NUL), the request validators, the target states (published, approved
/// class, visible anchor, entitlement or free preview; a video lesson never a preview), the response mapping (an Unavailable
/// target shows nothing of itself) and the handlers' limit, idempotency and version rules, with in-memory fakes.
/// </summary>
public sealed class StudentToolsTests
{
    private static readonly Guid Class6 = AcademicReferenceData.ClassId(6);
    private static readonly Guid Class7 = AcademicReferenceData.ClassId(7);
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);

    // ------------------------------------------------------------------ note text

    [Fact]
    public void NormalizeNote_TrimsAndComposesToNfc()
    {
        // "e" + combining acute accent becomes the single precomposed character.
        Assert.Equal("café notes", StudentToolRules.NormalizeNote("  café notes \n"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n\t ")]
    [InlineData("a\0b")]
    public void NormalizeNote_EmptyNulOrInvalidUnicode_IsRefused(string? text) =>
        Assert.Null(StudentToolRules.NormalizeNote(text));

    [Fact]
    public void NormalizeNote_PairedSurrogates_AreKept() =>
        Assert.Equal("note \U0001F4D8", StudentToolRules.NormalizeNote("note \U0001F4D8"));

    // Built in code: an attribute argument is stored as UTF-8, which turns a lone surrogate into U+FFFD.
    [Fact]
    public void NormalizeNote_AnyUnpairedSurrogate_IsRefused()
    {
        Assert.Null(StudentToolRules.NormalizeNote("bad " + (char)0xD800 + " surrogate"));
        Assert.Null(StudentToolRules.NormalizeNote((char)0xDC00 + " low first"));
        Assert.Null(StudentToolRules.NormalizeNote("ends high " + (char)0xD83D));
    }

    [Fact]
    public void NormalizeNote_LengthIsCountedAfterTrimming_UpToFiveThousand()
    {
        Assert.Equal(5000, StudentToolRules.NormalizeNote("  " + new string('x', 5000) + "  ")!.Length);
        Assert.Null(StudentToolRules.NormalizeNote(new string('x', 5001)));
    }

    [Fact]
    public void NormalizeNote_KeepsBanglaAndMarkupAsPlainText()
    {
        const string text = "অধ্যায় ১ <b>not markup</b> **not bold**";
        Assert.Equal(text.Normalize(System.Text.NormalizationForm.FormC), StudentToolRules.NormalizeNote(text));
    }

    // ------------------------------------------------------------------ validators

    [Theory]
    [InlineData(null, true)]
    [InlineData("Lesson", true)]
    [InlineData("Quiz", true)]
    [InlineData("Test", true)]
    [InlineData("lesson", false)]
    [InlineData("Video", false)]
    [InlineData("", false)]
    public void BookmarkListValidator_Kind_AcceptsOnlyExactNames(string? kind, bool valid) =>
        Assert.Equal(valid, new StudentBookmarkListRequestValidator().Validate(new StudentBookmarkListRequest { Kind = kind }).IsValid);

    [Theory]
    [InlineData(0, 20, false)]
    [InlineData(1, 0, false)]
    [InlineData(1, 101, false)]
    [InlineData(1, 100, true)]
    public void ListValidators_Paging_IsBounded(int page, int pageSize, bool valid)
    {
        Assert.Equal(valid, new StudentBookmarkListRequestValidator().Validate(new StudentBookmarkListRequest { Page = page, PageSize = pageSize }).IsValid);
        Assert.Equal(valid, new StudentNoteListRequestValidator().Validate(new StudentNoteListRequest { Page = page, PageSize = pageSize }).IsValid);
    }

    [Fact]
    public void ListValidators_EmptyClass_IsInvalid()
    {
        Assert.False(new StudentBookmarkListRequestValidator().Validate(new StudentBookmarkListRequest { ClassId = Guid.Empty }).IsValid);
        Assert.False(new StudentNoteListRequestValidator().Validate(new StudentNoteListRequest { ClassId = Guid.Empty }).IsValid);
    }

    [Theory]
    [InlineData("text", null, true)]
    [InlineData("text", 1, true)]
    [InlineData("text", 0, false)]
    [InlineData("  ", null, false)]
    public void NoteValidator_BodyAndVersion(string body, int? version, bool valid) =>
        Assert.Equal(valid, new SaveStudentNoteRequestValidator().Validate(new SaveStudentNoteRequest(body, version)).IsValid);

    [Fact]
    public void NoteValidator_Failure_NeverRepeatsTheText()
    {
        var secret = "private-note-" + new string('x', 5001);
        var result = new SaveStudentNoteRequestValidator().Validate(new SaveStudentNoteRequest(secret, null));

        var error = Assert.Single(result.Errors);
        Assert.DoesNotContain("private-note", error.ErrorMessage, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 20, false)]
    [InlineData(1, 101, false)]
    [InlineData(1, 5, true)]
    public void UpcomingValidator_Paging_IsBounded(int page, int pageSize, bool valid) =>
        Assert.Equal(valid, new StudentUpcomingTestListRequestValidator().Validate(new StudentUpcomingTestListRequest { Page = page, PageSize = pageSize }).IsValid);

    [Fact]
    public void UpcomingWindow_IsFourteenDays() => Assert.Equal(TimeSpan.FromDays(14), StudentTestHandlers.UpcomingWindow);

    // ------------------------------------------------------------------ target states

    [Fact]
    public async Task Resolve_MissingTarget_IsUnavailable()
    {
        var world = new World();

        var view = await world.ResolveAsync(BookmarkTargetKind.Lesson, Guid.NewGuid());

        Assert.Equal(ToolTargetState.Unavailable, view.State);
        Assert.Null(view.Row);
    }

    [Fact]
    public async Task Resolve_ClassNotApproved_IsUnavailable_WithoutCheckingTheAnchor()
    {
        var world = new World();
        var lesson = world.AddLesson(Class7);

        var view = await world.ResolveAsync(BookmarkTargetKind.Lesson, lesson.Id);

        Assert.Equal(ToolTargetState.Unavailable, view.State);
        Assert.Equal(0, world.Anchors.Checks);
    }

    [Theory]
    [InlineData(AnchorPublishability.NotFound)]
    [InlineData(AnchorPublishability.NotPublished)]
    [InlineData(AnchorPublishability.EditionNotActive)]
    public async Task Resolve_AnchorNotVisible_IsUnavailable(AnchorPublishability publishability)
    {
        var world = new World();
        var quiz = world.AddQuiz(Class6);
        world.Anchors.Hidden[quiz.AnchorId] = publishability;

        var view = await world.ResolveAsync(BookmarkTargetKind.Quiz, quiz.Id);

        Assert.Equal(ToolTargetState.Unavailable, view.State);
        Assert.Null(view.Row);
    }

    [Theory]
    [InlineData(BookmarkTargetKind.Lesson, false, false, ToolTargetState.Locked)]
    [InlineData(BookmarkTargetKind.Lesson, false, true, ToolTargetState.Available)]
    [InlineData(BookmarkTargetKind.Lesson, true, false, ToolTargetState.Available)]
    [InlineData(BookmarkTargetKind.Quiz, false, false, ToolTargetState.Locked)]
    [InlineData(BookmarkTargetKind.Quiz, false, true, ToolTargetState.Available)]
    [InlineData(BookmarkTargetKind.Test, false, false, ToolTargetState.Locked)]
    [InlineData(BookmarkTargetKind.Test, true, false, ToolTargetState.Available)]
    public async Task Resolve_Visible_IsAvailableWithEntitlementOrPreview_ElseLocked(
        BookmarkTargetKind kind, bool subscribed, bool preview, ToolTargetState expected)
    {
        var world = new World();
        if (subscribed)
        {
            world.Entitlements.Classes.Add(Class6);
        }

        var row = kind switch
        {
            BookmarkTargetKind.Lesson => world.AddLesson(Class6, preview: preview),
            BookmarkTargetKind.Quiz => world.AddQuiz(Class6, preview: preview),
            _ => world.AddTest(Class6, preview: preview),
        };

        var view = await world.ResolveAsync(kind, row.Id);

        Assert.Equal(expected, view.State);
        Assert.Same(row, view.Row);
    }

    [Fact]
    public async Task Resolve_VideoLessonMarkedPreview_IsStillLocked()
    {
        var world = new World();
        var video = world.AddLesson(Class6, preview: true, type: ContentType.Video);

        Assert.Equal(ToolTargetState.Locked, (await world.ResolveAsync(BookmarkTargetKind.Lesson, video.Id)).State);
    }

    [Fact]
    public async Task Resolve_ManyTargets_ChecksEachAnchorAndClassOnce()
    {
        var world = new World();
        var anchor = Guid.NewGuid();
        var lessons = Enumerable.Range(0, 5).Select(_ => world.AddLesson(Class6, anchor: anchor)).ToArray();

        var views = await world.Targets.ResolveAsync(
            lessons.Select(lesson => (BookmarkTargetKind.Lesson, lesson.Id)).ToArray(), world.Approved);

        Assert.Equal(5, views.Count);
        Assert.Equal(1, world.Anchors.Checks);
        Assert.Equal(1, world.Entitlements.Checks);
    }

    // ------------------------------------------------------------------ response mapping

    [Fact]
    public void BookmarkToResponse_Unavailable_ShowsNoTitleOrTargetFacts()
    {
        var row = new BookmarkRow(Guid.NewGuid(), BookmarkTargetKind.Lesson, Guid.NewGuid(), Class6, Now);

        var response = StudentBookmarkHandlers.ToResponse(row, new ToolTargetView(ToolTargetState.Unavailable, null), ("en", "bn"));

        Assert.Equal("Unavailable", response.State);
        Assert.Null(response.Title);
        Assert.Null(response.Language);
        Assert.Null(response.IsFallback);
        Assert.Null(response.SubjectId);
        Assert.Null(response.LessonKind);
        Assert.Equal((short?)6, response.Grade);
    }

    [Fact]
    public void BookmarkToResponse_Locked_ShowsTheTitleInTheInterfaceLanguage_ElseTheDefault()
    {
        var target = Lesson(Class6, titles: [("bn", "বাংলা শিরোনাম"), ("en", "English title")]);
        var row = new BookmarkRow(Guid.NewGuid(), BookmarkTargetKind.Lesson, target.Id, Class6, Now);

        var english = StudentBookmarkHandlers.ToResponse(row, new ToolTargetView(ToolTargetState.Locked, target), ("en", "bn"));
        var fallback = StudentBookmarkHandlers.ToResponse(row, new ToolTargetView(ToolTargetState.Locked, target with { Titles = [("bn", "বাংলা শিরোনাম")] }), ("en", "bn"));

        Assert.Equal(("Locked", "English title", false), (english.State, english.Title, english.IsFallback));
        Assert.Equal(("বাংলা শিরোনাম", "bn", true), (fallback.Title, fallback.Language, fallback.IsFallback));
    }

    [Fact]
    public void NoteToResponse_Unavailable_KeepsTheStudentsTextButNoLessonFacts()
    {
        var note = new NoteRow(Guid.NewGuid(), Guid.NewGuid(), Class6, "my text", 3, Now, Now);

        var response = StudentNoteHandlers.ToResponse(note, new ToolTargetView(ToolTargetState.Unavailable, null), ("en", "bn"));

        Assert.Equal(("my text", 3, "Unavailable"), (response.Body, response.Version, response.LessonState));
        Assert.Null(response.LessonTitle);
        Assert.Null(response.SubjectId);
    }

    [Fact]
    public void NotFound_IsTheTargetPagesOwnError()
    {
        Assert.Equal(ContentErrors.ItemNotFound.Code, StudentBookmarkHandlers.NotFound(BookmarkTargetKind.Lesson).Code);
        Assert.Equal(AssessmentErrors.QuizNotFound.Code, StudentBookmarkHandlers.NotFound(BookmarkTargetKind.Quiz).Code);
        Assert.Equal(AssessmentErrors.TestNotFound.Code, StudentBookmarkHandlers.NotFound(BookmarkTargetKind.Test).Code);
    }

    // ------------------------------------------------------------------ bookmark handlers

    [Fact]
    public async Task AddBookmark_Twice_IsIdempotent()
    {
        var world = new World();
        var quiz = world.AddQuiz(Class6);

        var first = await world.Bookmarks().AddAsync(BookmarkTargetKind.Quiz, quiz.Id);
        var second = await world.Bookmarks().AddAsync(BookmarkTargetKind.Quiz, quiz.Id);

        Assert.True(first.IsSuccess);
        Assert.Equal(first.Value!.Id, second.Value!.Id);
        Assert.Single(world.BookmarkStore.Rows);
    }

    [Fact]
    public async Task AddBookmark_LockedTarget_IsAllowed()
    {
        var world = new World();
        var test = world.AddTest(Class6);

        var added = await world.Bookmarks().AddAsync(BookmarkTargetKind.Test, test.Id);

        Assert.Equal("Locked", added.Value!.State);
    }

    [Fact]
    public async Task AddBookmark_UnavailableTarget_IsTheTargetsNotFound_AndStoresNothing()
    {
        var world = new World();
        var lesson = world.AddLesson(Class7);

        var added = await world.Bookmarks().AddAsync(BookmarkTargetKind.Lesson, lesson.Id);

        Assert.Equal(ContentErrors.ItemNotFound.Code, added.Error!.Code);
        Assert.Empty(world.BookmarkStore.Rows);
        Assert.Equal(0, world.Transactions.Runs);
    }

    [Fact]
    public async Task AddBookmark_AtTheLimit_IsRefused_UnderTheStudentLock()
    {
        var world = new World();
        world.BookmarkStore.ExtraCount = StudentToolRules.MaxBookmarksPerStudent;
        var lesson = world.AddLesson(Class6);

        var added = await world.Bookmarks().AddAsync(BookmarkTargetKind.Lesson, lesson.Id);

        Assert.Equal(StudentToolErrors.BookmarkLimitReached.Code, added.Error!.Code);
        Assert.Equal(1, world.BookmarkStore.LocksTakenInside);
        Assert.Empty(world.BookmarkStore.Rows);
    }

    [Fact]
    public async Task AddBookmark_AlreadyBookmarked_AtTheLimit_StillReturnsIt()
    {
        var world = new World();
        var lesson = world.AddLesson(Class6);
        Assert.True((await world.Bookmarks().AddAsync(BookmarkTargetKind.Lesson, lesson.Id)).IsSuccess);
        world.BookmarkStore.ExtraCount = StudentToolRules.MaxBookmarksPerStudent;

        Assert.True((await world.Bookmarks().AddAsync(BookmarkTargetKind.Lesson, lesson.Id)).IsSuccess);
    }

    [Fact]
    public async Task RemoveBookmark_NothingToRemove_Succeeds_RevokedClass_IsNotFound()
    {
        var world = new World();
        var lesson = world.AddLesson(Class6);
        Assert.True((await world.Bookmarks().AddAsync(BookmarkTargetKind.Lesson, lesson.Id)).IsSuccess);

        Assert.True((await world.Bookmarks().RemoveAsync(BookmarkTargetKind.Quiz, Guid.NewGuid())).IsSuccess);
        world.Approved.Remove(Class6);
        Assert.Equal(ContentErrors.ItemNotFound.Code, (await world.Bookmarks().RemoveAsync(BookmarkTargetKind.Lesson, lesson.Id)).Error!.Code);
        Assert.Single(world.BookmarkStore.Rows);
    }

    [Fact]
    public async Task ListBookmarks_RevokedClass_IsABarePlaceholderWithoutTargetOrClass_AndStillCounts()
    {
        var world = new World();
        world.Approved.Add(Class7);
        var kept = world.AddLesson(Class6);
        var revoked = world.AddQuiz(Class7);
        Assert.True((await world.Bookmarks().AddAsync(BookmarkTargetKind.Lesson, kept.Id)).IsSuccess);
        Assert.True((await world.Bookmarks().AddAsync(BookmarkTargetKind.Quiz, revoked.Id)).IsSuccess);
        world.Approved.Remove(Class7);

        var listed = (await world.Bookmarks().ListAsync(new StudentBookmarkListRequest())).Value!;

        Assert.Equal(2, listed.TotalCount);
        var placeholder = Assert.Single(listed.Items, item => item.Kind == "Quiz");
        Assert.Equal(new StudentBookmarkResponse(placeholder.Id, "Quiz", null, null, null, "Unavailable", null, null, null, null, null, placeholder.CreatedAt), placeholder);
        Assert.Equal(kept.Id, Assert.Single(listed.Items, item => item.Kind == "Lesson").TargetId);
        // The class filter still names approved classes only.
        Assert.Equal(AcademicErrors.ClassNotFound.Code, (await world.Bookmarks().ListAsync(new StudentBookmarkListRequest { ClassId = Class7 })).Error!.Code);
        Assert.Equal(2, await world.BookmarkStore.CountAsync(world.StudentId));
    }

    [Fact]
    public async Task RemoveBookmarkById_RemovesTheStudentsOwnRowWhateverItsClass_ScopedToTheSession()
    {
        var world = new World();
        var lesson = world.AddLesson(Class6);
        var added = (await world.Bookmarks().AddAsync(BookmarkTargetKind.Lesson, lesson.Id)).Value!;
        world.Approved.Remove(Class6);

        await world.Bookmarks().RemoveByIdAsync(Guid.NewGuid()); // nothing to remove: no error
        await world.Bookmarks().RemoveByIdAsync(added.Id);

        Assert.Empty(world.BookmarkStore.Rows);
        Assert.Equal([world.StudentId, world.StudentId], world.BookmarkStore.DeletesByIdFor);
        Assert.Equal(3, world.Transactions.Commits); // the add and both removals, each in a transaction
    }

    [Fact]
    public async Task ListBookmarks_ClassNotApproved_IsClassNotFound()
    {
        var world = new World();

        var listed = await world.Bookmarks().ListAsync(new StudentBookmarkListRequest { ClassId = Class7 });

        Assert.Equal(AcademicErrors.ClassNotFound.Code, listed.Error!.Code);
    }

    // ------------------------------------------------------------------ note handlers

    [Fact]
    public async Task SaveNote_CreateThenUpdateWithTheVersion_StepsTheVersion()
    {
        var world = new World();
        var lesson = world.AddLesson(Class6);

        var created = await world.Notes().SaveAsync(lesson.Id, new SaveStudentNoteRequest(" first ", null));
        var updated = await world.Notes().SaveAsync(lesson.Id, new SaveStudentNoteRequest("second", 1));

        Assert.Equal(("first", 1), (created.Value!.Body, created.Value.Version));
        Assert.Equal(("second", 2), (updated.Value!.Body, updated.Value.Version));
    }

    [Fact]
    public async Task SaveNote_StaleVersion_IsAConflict_AndKeepsTheText()
    {
        var world = new World();
        var lesson = world.AddLesson(Class6);
        await world.Notes().SaveAsync(lesson.Id, new SaveStudentNoteRequest("first", null));
        await world.Notes().SaveAsync(lesson.Id, new SaveStudentNoteRequest("second", 1));

        var stale = await world.Notes().SaveAsync(lesson.Id, new SaveStudentNoteRequest("lost update", 1));

        Assert.Equal(StudentToolErrors.NoteVersionConflict.Code, stale.Error!.Code);
        Assert.Equal("second", world.NoteStore.Rows.Single().Body);
    }

    [Fact]
    public async Task SaveNote_CreateWhenOneExists_IsAConflict()
    {
        var world = new World();
        var lesson = world.AddLesson(Class6);
        await world.Notes().SaveAsync(lesson.Id, new SaveStudentNoteRequest("first", null));

        var again = await world.Notes().SaveAsync(lesson.Id, new SaveStudentNoteRequest("other tab", null));

        Assert.Equal(StudentToolErrors.NoteVersionConflict.Code, again.Error!.Code);
    }

    [Fact]
    public async Task SaveNote_UpdateWithoutANote_IsNotFound()
    {
        var world = new World();
        var lesson = world.AddLesson(Class6);

        var updated = await world.Notes().SaveAsync(lesson.Id, new SaveStudentNoteRequest("text", 4));

        Assert.Equal(StudentToolErrors.NoteNotFound.Code, updated.Error!.Code);
    }

    [Fact]
    public async Task SaveNote_TextTheRulesRefuse_IsAValidationFailure_NeverNotFound()
    {
        var world = new World();
        var lesson = world.AddLesson(Class6);

        // The validator reports this first; the handler's own guard answers with the same validation code.
        var saved = await world.Notes().SaveAsync(lesson.Id, new SaveStudentNoteRequest("   ", null));

        Assert.Equal(ErrorCodes.ValidationFailed, saved.Error!.Code);
        Assert.Empty(world.NoteStore.Rows);
    }

    [Fact]
    public async Task SaveNote_AtTheLimit_IsRefused()
    {
        var world = new World();
        world.NoteStore.ExtraCount = StudentToolRules.MaxNotesPerStudent;
        var lesson = world.AddLesson(Class6);

        var created = await world.Notes().SaveAsync(lesson.Id, new SaveStudentNoteRequest("text", null));

        Assert.Equal(StudentToolErrors.NoteLimitReached.Code, created.Error!.Code);
        Assert.Empty(world.NoteStore.Rows);
    }

    [Fact]
    public async Task SaveNote_LockedLesson_IsAllowed_HiddenLesson_IsNotFound()
    {
        var world = new World();
        var locked = world.AddLesson(Class6);
        var hidden = world.AddLesson(Class6);
        world.Anchors.Hidden[hidden.AnchorId] = AnchorPublishability.NotPublished;

        Assert.Equal("Locked", (await world.Notes().SaveAsync(locked.Id, new SaveStudentNoteRequest("text", null))).Value!.LessonState);
        Assert.Equal(ContentErrors.ItemNotFound.Code, (await world.Notes().SaveAsync(hidden.Id, new SaveStudentNoteRequest("text", null))).Error!.Code);
    }

    [Fact]
    public async Task GetAndDeleteNote_RevokedClass_IsNotFound_AndKeepsTheNote()
    {
        var world = new World();
        var lesson = world.AddLesson(Class6);
        await world.Notes().SaveAsync(lesson.Id, new SaveStudentNoteRequest("text", null));
        world.Approved.Remove(Class6);

        Assert.Null(await world.Notes().GetAsync(lesson.Id));
        Assert.Equal(StudentToolErrors.NoteNotFound.Code, (await world.Notes().DeleteAsync(lesson.Id)).Error!.Code);
        Assert.Single(world.NoteStore.Rows);
    }

    [Fact]
    public async Task SingleNoteReads_SelectTheTextOnlyForAnApprovedClass_DeleteAndExistenceChecksNever()
    {
        var world = new World();
        var lesson = world.AddLesson(Class6);
        Assert.True((await world.Notes().SaveAsync(lesson.Id, new SaveStudentNoteRequest("mine", null))).IsSuccess);
        // Saving: the existence check reads no text; the answer reads the Student's own text in the lesson's class.
        Assert.Equal([[], [Class6]], world.NoteStore.SingleReadableAsked);

        world.NoteStore.SingleReadableAsked.Clear();
        Assert.Equal("mine", (await world.Notes().GetAsync(lesson.Id))!.Body); // approved: exactly as before
        world.Approved.Remove(Class6);
        Assert.Null(await world.Notes().GetAsync(lesson.Id)); // revoked: still 204, and the text was not loaded
        Assert.Equal(StudentToolErrors.NoteNotFound.Code, (await world.Notes().DeleteAsync(lesson.Id)).Error!.Code);
        Assert.Equal([[Class6], [], []], world.NoteStore.SingleReadableAsked);

        world.Approved.Add(Class6);
        Assert.True((await world.Notes().DeleteAsync(lesson.Id)).IsSuccess); // approved delete: exactly as before
        Assert.Empty(world.NoteStore.Rows);
        Assert.Empty(world.NoteStore.SingleReadableAsked[^1]);
    }

    [Fact]
    public async Task DeleteNote_RemovesItForGood()
    {
        var world = new World();
        var lesson = world.AddLesson(Class6);
        await world.Notes().SaveAsync(lesson.Id, new SaveStudentNoteRequest("text", null));

        Assert.True((await world.Notes().DeleteAsync(lesson.Id)).IsSuccess);
        Assert.Empty(world.NoteStore.Rows);
        Assert.Null(await world.Notes().GetAsync(lesson.Id));
    }

    [Fact]
    public async Task ListNotes_RevokedClass_IsABarePlaceholderWithoutTextLessonOrClass_AndStillCounts()
    {
        var world = new World();
        world.Approved.Add(Class7);
        var kept = world.AddLesson(Class6);
        var revoked = world.AddLesson(Class7);
        await world.Notes().SaveAsync(kept.Id, new SaveStudentNoteRequest("kept text", null));
        await world.Notes().SaveAsync(revoked.Id, new SaveStudentNoteRequest("secret text", null));
        world.Approved.Remove(Class7);

        var listed = (await world.Notes().ListAsync(new StudentNoteListRequest())).Value!;

        Assert.Equal(2, listed.TotalCount);
        var placeholder = Assert.Single(listed.Items, item => item.ItemId is null);
        Assert.Equal(
            new StudentNoteResponse(placeholder.Id, null, null, null, null, null, placeholder.CreatedAt, placeholder.UpdatedAt, "Unavailable", null, null, null, null),
            placeholder);
        Assert.Equal(world.NoteStore.Rows.Single(row => row.ItemId == revoked.Id).Id, placeholder.Id);
        Assert.Equal("kept text", Assert.Single(listed.Items, item => item.ItemId == kept.Id).Body);
        // The text is read only for the approved classes (here Class 6): the revoked note's text is never loaded.
        Assert.Equal([Class6], Assert.Single(world.NoteStore.ReadableAsked).Order().ToArray());
        // The class filter still names approved classes only.
        Assert.Equal(AcademicErrors.ClassNotFound.Code, (await world.Notes().ListAsync(new StudentNoteListRequest { ClassId = Class7 })).Error!.Code);
        Assert.Equal(2, await world.NoteStore.CountAsync(world.StudentId));
    }

    [Fact]
    public async Task RevokedClassNote_ReadUpdateAndDeleteByLesson_StayRefused()
    {
        var world = new World();
        var lesson = world.AddLesson(Class6);
        await world.Notes().SaveAsync(lesson.Id, new SaveStudentNoteRequest("text", null));
        world.Approved.Remove(Class6);

        Assert.Null(await world.Notes().GetAsync(lesson.Id));
        Assert.Equal(ContentErrors.ItemNotFound.Code, (await world.Notes().SaveAsync(lesson.Id, new SaveStudentNoteRequest("changed", 1))).Error!.Code);
        Assert.Equal(StudentToolErrors.NoteNotFound.Code, (await world.Notes().DeleteAsync(lesson.Id)).Error!.Code);
        Assert.Equal(("text", 1), (world.NoteStore.Rows.Single().Body, world.NoteStore.Rows.Single().Version));
    }

    [Fact]
    public async Task DeleteNoteById_RemovesTheStudentsOwnNoteWhateverItsClassOrLesson_ScopedToTheSession()
    {
        var world = new World();
        var revoked = world.AddLesson(Class6);
        var hidden = world.AddLesson(Class6);
        await world.Notes().SaveAsync(revoked.Id, new SaveStudentNoteRequest("one", null));
        await world.Notes().SaveAsync(hidden.Id, new SaveStudentNoteRequest("two", null));
        var ids = world.NoteStore.Rows.ToDictionary(row => row.ItemId, row => row.Id);
        world.Anchors.Hidden[hidden.AnchorId] = AnchorPublishability.NotPublished; // the lesson is Unavailable now
        var commits = world.Transactions.Commits;

        await world.Notes().DeleteByIdAsync(Guid.NewGuid()); // nothing to delete: no error
        await world.Notes().DeleteByIdAsync(ids[hidden.Id]);
        world.Approved.Remove(Class6);
        await world.Notes().DeleteByIdAsync(ids[revoked.Id]);

        Assert.Empty(world.NoteStore.Rows);
        Assert.Equal([world.StudentId, world.StudentId, world.StudentId], world.NoteStore.DeletesByIdFor);
        Assert.Equal(commits + 3, world.Transactions.Commits);
    }

    [Fact]
    public async Task SaveNote_NotesOfARevokedClass_StillCountTowardTheLimit()
    {
        var world = new World();
        world.Approved.Add(Class7);
        var revoked = world.AddLesson(Class7);
        await world.Notes().SaveAsync(revoked.Id, new SaveStudentNoteRequest("old", null));
        world.Approved.Remove(Class7);
        world.NoteStore.ExtraCount = StudentToolRules.MaxNotesPerStudent - 1;
        var lesson = world.AddLesson(Class6);

        var refused = await world.Notes().SaveAsync(lesson.Id, new SaveStudentNoteRequest("new", null));
        await world.Notes().DeleteByIdAsync(world.NoteStore.Rows.Single().Id);
        var created = await world.Notes().SaveAsync(lesson.Id, new SaveStudentNoteRequest("new", null));

        Assert.Equal(StudentToolErrors.NoteLimitReached.Code, refused.Error!.Code);
        Assert.True(created.IsSuccess);
    }

    // ------------------------------------------------------------------ fakes

    private static ToolTargetRow Lesson(
        Guid classId, bool preview = false, ContentType type = ContentType.TextNote, Guid? anchor = null,
        IReadOnlyList<(string, string)>? titles = null) =>
        new(Guid.NewGuid(), classId, ContentAnchorKind.Subject, anchor ?? Guid.NewGuid(), Guid.NewGuid(), preview, type,
            type == ContentType.TextNote ? TextNoteKind.Note : null, titles ?? [("en", "Lesson")]);

    private sealed class World
    {
        public World()
        {
            Targets = new StudentToolTargets(Reads, Anchors, Entitlements, User);
            Scope = new StudentClassScope(new FakeClassAccess(Approved), User);
        }

        public HashSet<Guid> Approved { get; } = [Class6];

        public FakeAnchors Anchors { get; } = new();

        public FakeEntitlements Entitlements { get; } = new();

        public FakeTransactionRunner Transactions { get; } = new();

        public FakeBookmarks BookmarkStore { get; } = new();

        public FakeNotes NoteStore { get; } = new();

        public StudentToolTargets Targets { get; }

        private FakeReads Reads { get; } = new();

        private FakeUser User { get; } = new();

        public Guid StudentId => User.UserId!.Value;

        private StudentClassScope Scope { get; }

        public ToolTargetRow AddLesson(Guid classId, bool preview = false, ContentType type = ContentType.TextNote, Guid? anchor = null) =>
            Store(Reads.Lessons, Lesson(classId, preview, type, anchor));

        public ToolTargetRow AddQuiz(Guid classId, bool preview = false) =>
            Store(Reads.Quizzes, Lesson(classId, preview) with { ContentType = null, LessonKind = null });

        public ToolTargetRow AddTest(Guid classId, bool preview = false) =>
            Store(Reads.Tests, Lesson(classId, preview) with { ContentType = null, LessonKind = null });

        public async Task<ToolTargetView> ResolveAsync(BookmarkTargetKind kind, Guid id) =>
            (await Targets.ResolveAsync([(kind, id)], Approved))[(kind, id)];

        public StudentBookmarkHandlers Bookmarks()
        {
            BookmarkStore.Runner = Transactions;
            return new StudentBookmarkHandlers(Scope, User, Targets, BookmarkStore, BookmarkStore, new FakeLocalization(), Transactions, new ManualTimeProvider(Now));
        }

        public StudentNoteHandlers Notes()
        {
            NoteStore.Runner = Transactions;
            return new StudentNoteHandlers(Scope, User, Targets, NoteStore, NoteStore, new FakeLocalization(), Transactions, new ManualTimeProvider(Now));
        }

        private static ToolTargetRow Store(Dictionary<Guid, ToolTargetRow> rows, ToolTargetRow row)
        {
            rows[row.Id] = row;
            return row;
        }
    }

    private sealed class FakeUser : ICurrentUser
    {
        public Guid? UserId { get; } = Guid.NewGuid();

        public Guid? SessionId { get; } = Guid.NewGuid();

        public string? Role => SystemRoles.Student;

        public bool IsAuthenticated => true;
    }

    private sealed class FakeClassAccess(HashSet<Guid> approved) : IClassAccessService
    {
        public Task<ClassScope> GetScopeAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new ClassScope(false, new HashSet<Guid>(approved)));

        public Task<bool> CanAccessClassAsync(Guid classId, CancellationToken cancellationToken = default) =>
            Task.FromResult(approved.Contains(classId));
    }

    private sealed class FakeLocalization : ILocalizationSettingsReader
    {
        public Task<LocalizationSettings> GetAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new LocalizationSettings("bn", []));
    }

    private sealed class FakeReads : IStudentToolTargetReads
    {
        public Dictionary<Guid, ToolTargetRow> Lessons { get; } = [];

        public Dictionary<Guid, ToolTargetRow> Quizzes { get; } = [];

        public Dictionary<Guid, ToolTargetRow> Tests { get; } = [];

        public Task<IReadOnlyDictionary<Guid, ToolTargetRow>> GetLessonsAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default) =>
            Task.FromResult(Pick(Lessons, itemIds));

        public Task<IReadOnlyDictionary<Guid, ToolTargetRow>> GetQuizzesAsync(IReadOnlyCollection<Guid> quizIds, CancellationToken cancellationToken = default) =>
            Task.FromResult(Pick(Quizzes, quizIds));

        public Task<IReadOnlyDictionary<Guid, ToolTargetRow>> GetTestsAsync(IReadOnlyCollection<Guid> testIds, CancellationToken cancellationToken = default) =>
            Task.FromResult(Pick(Tests, testIds));

        private static IReadOnlyDictionary<Guid, ToolTargetRow> Pick(Dictionary<Guid, ToolTargetRow> rows, IReadOnlyCollection<Guid> ids) =>
            ids.Where(rows.ContainsKey).ToDictionary(id => id, id => rows[id]);
    }

    private sealed class FakeAnchors : IAcademicAnchors
    {
        public Dictionary<Guid, AnchorPublishability> Hidden { get; } = [];

        public int Checks { get; private set; }

        public Task<AnchorPublishability> CheckPublishableAsync(AcademicNodeKind? kind, Guid id, CancellationToken cancellationToken = default)
        {
            Checks++;
            return Task.FromResult(Hidden.TryGetValue(id, out var state) ? state : AnchorPublishability.Publishable);
        }

        public Task<AcademicAnchorLocation?> LocateAsync(AcademicNodeKind? kind, Guid id, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> LockClassAsync(Guid classId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class FakeEntitlements : ISubscriptionEntitlements
    {
        public HashSet<Guid> Classes { get; } = [];

        public int Checks { get; private set; }

        public Task<bool> HasActiveEntitlementAsync(Guid studentId, Guid classId, CancellationToken cancellationToken = default)
        {
            Checks++;
            return Task.FromResult(Classes.Contains(classId));
        }
    }

    private sealed class FakeBookmarks : IBookmarkRepository, IBookmarkReadQueries
    {
        public List<BookmarkRow> Rows { get; } = [];

        public FakeTransactionRunner Runner { get; set; } = new();

        /// <summary>Bookmarks of the Student not in <see cref="Rows"/> (to reach the limit without a thousand rows).</summary>
        public int ExtraCount { get; set; }

        public int LocksTakenInside { get; private set; }

        public Task LockStudentAsync(Guid studentId, CancellationToken cancellationToken = default)
        {
            LocksTakenInside += Runner.Active ? 1 : 0;
            return Task.CompletedTask;
        }

        public Task<int> CountAsync(Guid studentId, CancellationToken cancellationToken = default) => Task.FromResult(Rows.Count + ExtraCount);

        public Task<bool> TryInsertAsync(NewBookmark bookmark, CancellationToken cancellationToken = default)
        {
            Rows.Add(new BookmarkRow(bookmark.Id, bookmark.Kind, bookmark.TargetId, bookmark.ClassId, bookmark.CreatedAt));
            return Task.FromResult(true);
        }

        public Task<bool> DeleteAsync(Guid studentId, BookmarkTargetKind kind, Guid targetId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Rows.RemoveAll(row => row.Kind == kind && row.TargetId == targetId) > 0);

        /// <summary>The Student id each delete by id was scoped to (the handler must pass the session's).</summary>
        public List<Guid> DeletesByIdFor { get; } = [];

        public Task<bool> DeleteByIdAsync(Guid studentId, Guid bookmarkId, CancellationToken cancellationToken = default)
        {
            DeletesByIdFor.Add(studentId);
            return Task.FromResult(Rows.RemoveAll(row => row.Id == bookmarkId) > 0);
        }

        public Task<BookmarkRow?> FindAsync(Guid studentId, BookmarkTargetKind kind, Guid targetId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Rows.SingleOrDefault(row => row.Kind == kind && row.TargetId == targetId));

        public Task<(IReadOnlyList<BookmarkRow> Items, int TotalCount)> ListAsync(
            Guid studentId, IReadOnlyCollection<Guid>? classIds, BookmarkTargetKind? kind, int page, int pageSize, CancellationToken cancellationToken = default)
        {
            var rows = Rows.Where(row => (classIds is null || classIds.Contains(row.ClassId)) && (kind is null || row.Kind == kind)).ToArray();
            return Task.FromResult<(IReadOnlyList<BookmarkRow>, int)>((rows.Skip((page - 1) * pageSize).Take(pageSize).ToArray(), rows.Length));
        }
    }

    private sealed class FakeNotes : INoteRepository, INoteReadQueries
    {
        public List<NoteRow> Rows { get; } = [];

        public FakeTransactionRunner Runner { get; set; } = new();

        public int ExtraCount { get; set; }

        public Task LockStudentAsync(Guid studentId, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<int> CountAsync(Guid studentId, CancellationToken cancellationToken = default) => Task.FromResult(Rows.Count + ExtraCount);

        public Task<bool> TryInsertAsync(NewStudentNote note, CancellationToken cancellationToken = default)
        {
            if (Rows.Any(row => row.ItemId == note.ItemId))
            {
                return Task.FromResult(false);
            }

            Rows.Add(new NoteRow(note.Id, note.ItemId, note.ClassId, note.Body, 1, note.At, note.At));
            return Task.FromResult(true);
        }

        public Task<bool> TryUpdateAsync(Guid studentId, Guid itemId, string body, int expectedVersion, DateTimeOffset updatedAt, CancellationToken cancellationToken = default)
        {
            var index = Rows.FindIndex(row => row.ItemId == itemId && row.Version == expectedVersion);
            if (index < 0)
            {
                return Task.FromResult(false);
            }

            Rows[index] = Rows[index] with { Body = body, Version = expectedVersion + 1, UpdatedAt = updatedAt };
            return Task.FromResult(true);
        }

        public Task<bool> DeleteAsync(Guid studentId, Guid itemId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Rows.RemoveAll(row => row.ItemId == itemId) > 0);

        /// <summary>The Student id each delete by id was scoped to (the handler must pass the session's).</summary>
        public List<Guid> DeletesByIdFor { get; } = [];

        public Task<bool> DeleteByIdAsync(Guid studentId, Guid noteId, CancellationToken cancellationToken = default)
        {
            DeletesByIdFor.Add(studentId);
            return Task.FromResult(Rows.RemoveAll(row => row.Id == noteId) > 0);
        }

        public Task<NoteRow?> GetAsync(Guid studentId, Guid itemId, IReadOnlyCollection<Guid> readableClassIds, CancellationToken cancellationToken = default)
        {
            SingleReadableAsked.Add([.. readableClassIds]);
            // Like the SQL: the text of a note outside the readable classes is never loaded.
            var row = Rows.SingleOrDefault(row => row.ItemId == itemId);
            return Task.FromResult(row is null || readableClassIds.Contains(row.ClassId) ? row : row with { Body = null });
        }

        /// <summary>The readable classes each single-note read asked for.</summary>
        public List<Guid[]> SingleReadableAsked { get; } = [];

        public Task<(IReadOnlyList<NoteRow> Items, int TotalCount)> ListAsync(
            Guid studentId, IReadOnlyCollection<Guid>? classIds, IReadOnlyCollection<Guid> readableClassIds, int page, int pageSize,
            CancellationToken cancellationToken = default)
        {
            ReadableAsked.Add([.. readableClassIds]);
            // Like the SQL: the text of a row outside the readable classes is never loaded.
            var rows = Rows.Where(row => classIds is null || classIds.Contains(row.ClassId))
                .Select(row => readableClassIds.Contains(row.ClassId) ? row : row with { Body = null }).ToArray();
            return Task.FromResult<(IReadOnlyList<NoteRow>, int)>((rows, rows.Length));
        }

        /// <summary>The readable classes each list asked for (the handler must pass the approved ones).</summary>
        public List<Guid[]> ReadableAsked { get; } = [];
    }
}
