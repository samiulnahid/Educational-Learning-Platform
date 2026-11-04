using LearningPlatform.Application.Common.Localization;
using LearningPlatform.Application.Platform.Localization;
using LearningPlatform.Application.Platform.Localization.GetLocalizationSettings;

namespace LearningPlatform.UnitTests.Application.Platform;

public sealed class GetLocalizationSettingsHandlerTests
{
    [Fact]
    public async Task HandleAsync_MapsReaderSettingsToResponse()
    {
        var reader = new FakeReader(new LocalizationSettings(
            "en",
            [new LanguageInfo("bn", "Bangla", "বাংলা"), new LanguageInfo("en", "English", "English")]));
        var handler = new GetLocalizationSettingsHandler(reader);

        var response = await handler.HandleAsync(CancellationToken.None);

        Assert.Equal("en", response.DefaultLanguage);
        Assert.Equal(2, response.Languages.Count);
        Assert.Equal(("bn", "Bangla", "বাংলা"), (response.Languages[0].Code, response.Languages[0].EnglishName, response.Languages[0].NativeName));
    }

    private sealed class FakeReader(LocalizationSettings settings) : ILocalizationSettingsReader
    {
        public Task<LocalizationSettings> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(settings);
    }
}
