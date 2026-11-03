using LearningPlatform.Contracts.Common;

namespace LearningPlatform.UnitTests.Contracts;

public sealed class PagedResponseTests
{
    [Theory]
    [InlineData(0, 20, 0)]
    [InlineData(1, 20, 1)]
    [InlineData(20, 20, 1)]
    [InlineData(21, 20, 2)]
    [InlineData(143, 20, 8)]
    [InlineData(10, 0, 0)]
    public void TotalPages_IsCalculatedFromTotalCountAndPageSize(int totalCount, int pageSize, int expectedPages)
    {
        var response = new PagedResponse<string>([], 1, pageSize, totalCount);

        Assert.Equal(expectedPages, response.TotalPages);
    }
}
