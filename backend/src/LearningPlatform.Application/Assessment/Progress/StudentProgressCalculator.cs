using LearningPlatform.Application.Academic;
using LearningPlatform.Contracts.Assessment;
using LearningPlatform.Domain.Content;

namespace LearningPlatform.Application.Assessment.Progress;

/// <summary>Practice-quiz progress being summed (see <see cref="StudentPracticeProgress"/>).</summary>
internal sealed class PracticeTally
{
    public int Available { get; private set; }

    public int Attempted { get; private set; }

    public int CorrectCount { get; private set; }

    public int QuestionCount { get; private set; }

    public void Add(StudentQuizState? state)
    {
        Available++;

        // D2: the latest submitted attempt only; an InProgress attempt is not a result.
        if (state is { LastAttemptId: not null, LastCorrectCount: { } correct, LastQuestionCount: { } count })
        {
            Attempted++;
            CorrectCount += correct;
            QuestionCount += count;
        }
    }

    public StudentPracticeProgress ToResponse() => new(Available, Attempted, CorrectCount, QuestionCount);
}

/// <summary>Test progress being summed (see <see cref="StudentTestProgress"/>).</summary>
internal sealed class TestTally
{
    public int Available { get; private set; }

    public int Attempted { get; private set; }

    public int AwaitingResults { get; private set; }

    public int McqCorrectCount { get; private set; }

    public int McqQuestionCount { get; private set; }

    public int CqMarks { get; private set; }

    public int CqMaxMarks { get; private set; }

    public void Add(TestRow test, StudentTestState? state, DateTimeOffset now)
    {
        Available++;
        if (state?.LastFinishedAttemptId is null)
        {
            return;
        }

        Attempted++;

        // Never a number before the release: an MCQ-only test at its window's close, a test with CQs by the explicit
        // release (which needs every CQ graded). D3: MCQ correct counts and CQ marks are summed apart.
        if (!TestSchedule.ResultsReleased(test, now))
        {
            AwaitingResults++;
            return;
        }

        McqCorrectCount += state.LastCorrectCount ?? 0;
        McqQuestionCount += state.LastMcqQuestionCount;
        if (test.HasCqQuestions)
        {
            CqMarks += state.LastCqMarks;
            CqMaxMarks += state.LastCqMaxMarks;
        }
    }

    public StudentTestProgress ToResponse() => new(Available, Attempted, AwaitingResults, McqCorrectCount, McqQuestionCount, CqMarks, CqMaxMarks);
}

/// <summary>The practice and test tallies of one scope (the class or one node of its tree).</summary>
internal sealed class ProgressTally
{
    public PracticeTally Practice { get; } = new();

    public TestTally Tests { get; } = new();

    public StudentProgressTotals ToResponse() => new(Practice.ToResponse(), Tests.ToResponse());
}

/// <summary>
/// L7a aggregation, pure (no I/O): each quiz and test counts for its anchor node and every ancestor up to the class, through
/// the visible tree's parent links (a subtopic's items count for its topic, chapter, subject and the class). Only items
/// whose anchor is visible count (an item below a hidden or unpublished node is outside coverage; its attempts stay in the
/// history); a test counts once its window has opened. Raw counts only: no percentage, label or threshold (D4).
/// </summary>
internal sealed class StudentProgressCalculator
{
    private readonly Dictionary<Guid, ProgressTally> _nodes = [];

    /// <summary>The node ids (itself first, then each ancestor) each visible anchor counts for.</summary>
    private readonly Dictionary<(ContentAnchorKind Kind, Guid Id), Guid[]> _paths = [];

    private StudentProgressCalculator(Guid classId, IReadOnlyList<VisibleTreeSubject> tree)
    {
        ClassId = classId;
        foreach (var subject in tree)
        {
            _paths[(ContentAnchorKind.Subject, subject.Id)] = [subject.Id];
            foreach (var chapter in subject.Chapters)
            {
                _paths[(ContentAnchorKind.Chapter, chapter.Id)] = [chapter.Id, subject.Id];
                foreach (var topic in chapter.Topics)
                {
                    _paths[(ContentAnchorKind.Topic, topic.Id)] = [topic.Id, chapter.Id, subject.Id];
                    foreach (var subtopic in topic.SubtopicIds)
                    {
                        // A subtopic is not shown as its own row: its items count for its topic and above.
                        _paths[(ContentAnchorKind.Subtopic, subtopic)] = [topic.Id, chapter.Id, subject.Id];
                    }
                }
            }
        }
    }

    public Guid ClassId { get; }

    public ProgressTally Class { get; } = new();

    /// <summary>The tally of a subject, chapter or topic of the tree (an empty one when nothing counted for it).</summary>
    public ProgressTally Node(Guid id) => _nodes.TryGetValue(id, out var tally) ? tally : new ProgressTally();

    public static StudentProgressCalculator Calculate(
        Guid classId,
        IReadOnlyList<VisibleTreeSubject> tree,
        IEnumerable<ProgressActivity> quizzes,
        IReadOnlyDictionary<Guid, StudentQuizState> quizStates,
        IEnumerable<TestRow> tests,
        IReadOnlyDictionary<Guid, StudentTestState> testStates,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(quizzes);
        ArgumentNullException.ThrowIfNull(quizStates);
        ArgumentNullException.ThrowIfNull(tests);
        ArgumentNullException.ThrowIfNull(testStates);
        var calculator = new StudentProgressCalculator(classId, tree);
        foreach (var quiz in quizzes.Where(quiz => quiz.ClassId == classId))
        {
            foreach (var tally in calculator.TalliesFor(quiz.AnchorKind, quiz.AnchorId))
            {
                tally.Practice.Add(quizStates.GetValueOrDefault(quiz.Id));
            }
        }

        foreach (var test in tests.Where(test => test.ClassId == classId && test.Settings.OpensAt <= now))
        {
            foreach (var tally in calculator.TalliesFor(test.AnchorKind, test.AnchorId))
            {
                tally.Tests.Add(test, testStates.GetValueOrDefault(test.Id), now);
            }
        }

        return calculator;
    }

    /// <summary>Whether an item on this anchor counts (its anchor is the class itself or a visible node of the tree).</summary>
    public bool IsVisible(ContentAnchorKind kind, Guid anchorId) =>
        kind == ContentAnchorKind.Class ? anchorId == ClassId : _paths.ContainsKey((kind, anchorId));

    private IEnumerable<ProgressTally> TalliesFor(ContentAnchorKind kind, Guid anchorId)
    {
        if (!IsVisible(kind, anchorId))
        {
            yield break;
        }

        yield return Class;
        if (kind == ContentAnchorKind.Class)
        {
            yield break;
        }

        foreach (var id in _paths[(kind, anchorId)])
        {
            if (!_nodes.TryGetValue(id, out var tally))
            {
                tally = new ProgressTally();
                _nodes[id] = tally;
            }

            yield return tally;
        }
    }
}
