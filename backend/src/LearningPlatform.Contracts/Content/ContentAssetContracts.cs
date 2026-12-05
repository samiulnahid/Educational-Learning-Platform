namespace LearningPlatform.Contracts.Content;

// OB-61: files attached to a content version (/api/v1/content/items/{itemId}/versions/{versionId}/assets). Upload is
// multipart/form-data with exactly one file part named "file"; kind is Pdf | Png | Jpeg | Webp, detected from the file's
// bytes. The storage location is never part of the API.

/// <summary>A file attached to a content version. <c>Sha256</c> is the lowercase hex digest of the stored bytes.</summary>
public sealed record ContentAssetResponse(
    Guid Id, Guid VersionId, string Kind, string FileName, long SizeBytes, string Sha256, Guid CreatedBy, DateTimeOffset CreatedAt);

/// <summary>The files of one version, oldest first.</summary>
public sealed record ContentAssetListRequest
{
    /// <summary>1-based page number.</summary>
    public int Page { get; set; } = 1;

    /// <summary>Items per page (1–100).</summary>
    public int PageSize { get; set; } = 20;
}
