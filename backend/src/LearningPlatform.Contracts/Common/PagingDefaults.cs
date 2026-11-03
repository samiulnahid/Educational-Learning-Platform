namespace LearningPlatform.Contracts.Common;

/// <summary>
/// Pagination limits shared by all list endpoints.
/// </summary>
public static class PagingDefaults
{
    public const int Page = 1;
    public const int PageSize = 20;
    public const int MaxPageSize = 100;
}
