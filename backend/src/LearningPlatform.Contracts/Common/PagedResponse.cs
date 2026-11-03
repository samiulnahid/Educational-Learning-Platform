namespace LearningPlatform.Contracts.Common;

/// <summary>
/// Standard envelope for paginated list responses.
/// </summary>
/// <typeparam name="T">Item type.</typeparam>
/// <param name="Items">Items on the current page.</param>
/// <param name="Page">1-based page number.</param>
/// <param name="PageSize">Requested page size.</param>
/// <param name="TotalCount">Total number of items across all pages.</param>
public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount)
{
    /// <summary>Total number of pages.</summary>
    public int TotalPages => PageSize <= 0 ? 0 : (int)Math.Ceiling(TotalCount / (double)PageSize);
}
