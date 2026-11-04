using LearningPlatform.Application.Common.Localization;

namespace LearningPlatform.UnitTests.Application.Common;

public sealed class SupportedLanguagesTests
{
    [Theory]
    [InlineData("bn")]
    [InlineData("en")]
    public void IsSupported_SupportedCode_ReturnsTrue(string code)
    {
        Assert.True(SupportedLanguages.IsSupported(code));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("fr")]
    [InlineData("BN")]
    [InlineData("bn-BD")]
    public void IsSupported_OtherValue_ReturnsFalse(string? code)
    {
        Assert.False(SupportedLanguages.IsSupported(code));
    }

    [Fact]
    public void All_ContainsExactlyBanglaAndEnglish_WithNativeNames()
    {
        Assert.Equal(["bn", "en"], SupportedLanguages.All.Select(language => language.Code));
        Assert.Equal("বাংলা", SupportedLanguages.All.Single(language => language.Code == "bn").NativeName);
    }
}
