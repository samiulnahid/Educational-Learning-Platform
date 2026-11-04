using LearningPlatform.Domain.Platform;

namespace LearningPlatform.UnitTests.Domain.Platform;

public sealed class PlatformEntityTests
{
    [Fact]
    public void Language_ValidValues_SetsProperties()
    {
        var language = new Language("bn", "Bangla", "বাংলা", sortOrder: 1, isEnabled: true);

        Assert.Equal(("bn", "Bangla", "বাংলা", 1, true), (language.Code, language.EnglishName, language.NativeName, language.SortOrder, language.IsEnabled));
    }

    [Theory]
    [InlineData("", "Bangla", "বাংলা")]
    [InlineData("bn", " ", "বাংলা")]
    [InlineData("bn", "Bangla", "")]
    public void Language_MissingValue_Throws(string code, string englishName, string nativeName)
    {
        Assert.ThrowsAny<ArgumentException>(() => new Language(code, englishName, nativeName, 1, true));
    }

    [Fact]
    public void PlatformSetting_ValidValues_SetsProperties()
    {
        var at = new DateTimeOffset(2026, 11, 4, 0, 0, 0, TimeSpan.Zero);

        var setting = new PlatformSetting(PlatformSettingKeys.DefaultLanguage, "\"bn\"", at, updatedBy: null);

        Assert.Equal((PlatformSettingKeys.DefaultLanguage, "\"bn\"", at, (Guid?)null), (setting.Key, setting.Value, setting.UpdatedAt, setting.UpdatedBy));
    }

    [Theory]
    [InlineData("", "\"bn\"")]
    [InlineData("localization.default_language", " ")]
    public void PlatformSetting_MissingValue_Throws(string key, string value)
    {
        Assert.ThrowsAny<ArgumentException>(() => new PlatformSetting(key, value, DateTimeOffset.UnixEpoch, null));
    }
}
