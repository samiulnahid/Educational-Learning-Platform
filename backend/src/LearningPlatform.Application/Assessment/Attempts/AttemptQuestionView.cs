using LearningPlatform.Application.Content;
using LearningPlatform.Application.Content.Questions;
using LearningPlatform.Application.Content.Student;
using LearningPlatform.Contracts.Assessment;

namespace LearningPlatform.Application.Assessment.Attempts;

/// <summary>
/// The questions of a practice attempt as the Student sees them (L5; shared by L8a revision): the stem in the chosen
/// language and the options in the attempt's order. Before submission nothing about the answer key, the grade or the
/// explanation; after it the selected options, the grade, the correct options and the explanation.
/// </summary>
internal static class AttemptQuestionView
{
    public static async Task<IReadOnlyList<StudentQuizQuestionResponse>> BuildAsync(
        IReadOnlyList<AttemptQuestionRow> rows,
        bool submitted,
        IContentReadQueries content,
        IQuestionReadQueries questions,
        (string Interface, string Default) languages,
        CancellationToken cancellationToken)
    {
        var versionIds = rows.Select(question => question.VersionId).ToArray();
        var stems = (await content.GetTranslationsAsync(versionIds, cancellationToken)).ToLookup(text => text.VersionId, text => text.Text);
        var keyed = await questions.GetAsync(versionIds, cancellationToken);
        return rows.OrderBy(question => question.Position).Select(question =>
        {
            var data = keyed[question.VersionId];
            var stem = StudentContentHandlers.Choose(stems[question.VersionId].Select(text => (text.LanguageCode, text.Body)).ToArray(), languages);
            var options = data.Options.ToDictionary(option => option.Id);
            return new StudentQuizQuestionResponse(
                question.Position,
                stem.Text,
                stem.Language,
                stem.Language != languages.Interface,
                QuizSelection.SelectsMultiple(data),
                question.OptionOrder.Select(id => new StudentQuizOptionResponse(id, Text(options[id].Texts, stem.Language, languages) ?? string.Empty)).ToArray(),
                // Before submission: nothing about the answer key, the grade or the explanation.
                submitted ? question.SelectedOptionIds?.ToArray() ?? [] : null,
                submitted ? question.IsCorrect : null,
                submitted ? question.OptionOrder.Where(id => options[id].IsCorrect).ToArray() : null,
                submitted ? Text(data.Explanations, stem.Language, languages) : null);
        }).ToArray();
    }

    /// <summary>The text in the stem's language, else the interface language, else the platform default, else the first.</summary>
    public static string? Text(IReadOnlyList<QuestionText> texts, string preferred, (string Interface, string Default) languages) =>
        (texts.FirstOrDefault(text => text.LanguageCode == preferred)
            ?? texts.FirstOrDefault(text => text.LanguageCode == languages.Interface)
            ?? texts.FirstOrDefault(text => text.LanguageCode == languages.Default)
            ?? texts.OrderBy(text => text.LanguageCode, StringComparer.Ordinal).FirstOrDefault())?.Text;
}
