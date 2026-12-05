using LearningPlatform.Application.Common.Storage;
using LearningPlatform.Application.Content.Assets;
using LearningPlatform.Domain.Content;
using LearningPlatform.Infrastructure.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace LearningPlatform.IntegrationTests.Storage;

/// <summary>
/// OB-61 private local storage (no database, a temporary directory per test): keys cannot leave the root, a write is
/// atomic and never overwrites, a refused or failed upload leaves no file, and the configuration fails closed.
/// </summary>
public sealed class LocalFileStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "lp-store-tests-" + Guid.NewGuid().ToString("N"));
    private readonly LocalFileStore _store;

    public LocalFileStoreTests() => _store = new LocalFileStore(_root, NullLogger<LocalFileStore>.Instance);

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task WriteThenRead_RoundTrips_InsideTheRoot_WithNoTemporaryFileLeft()
    {
        var key = StorageKeys.ContentAsset(Guid.NewGuid());
        var bytes = Enumerable.Range(0, 300_000).Select(i => (byte)i).ToArray();

        await _store.WriteAsync(key, new MemoryStream(bytes));

        Assert.True(File.Exists(Path.Combine(_root, "content-assets", key[(StorageKeys.ContentAssets.Length + 1)..])));
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, ".tmp")));
        await using var read = await _store.OpenReadAsync(key);
        using var copy = new MemoryStream();
        await read!.CopyToAsync(copy);
        Assert.Equal(bytes, copy.ToArray());
    }

    [Fact]
    public async Task Write_NeverOverwritesAnExistingObject()
    {
        var key = StorageKeys.ContentAsset(Guid.NewGuid());
        await _store.WriteAsync(key, new MemoryStream([1, 2, 3]));

        await Assert.ThrowsAsync<FileStoreUnavailableException>(() => _store.WriteAsync(key, new MemoryStream([9, 9, 9])));

        Assert.Equal([1, 2, 3], await File.ReadAllBytesAsync(ObjectPath(key)));
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, ".tmp")));
    }

    [Fact]
    public async Task Write_ARefusedUpload_LeavesNoFile_AndTheRejectionPropagates()
    {
        var key = StorageKeys.ContentAsset(Guid.NewGuid());
        var oversized = new byte[ContentAssetFiles.MaxSizeBytes + 10];
        "%PDF-"u8.CopyTo(oversized);

        var rejected = await Assert.ThrowsAsync<ContentUploadRejectedException>(() =>
            _store.WriteAsync(key, new ContentUploadStream(new MemoryStream(oversized), ContentAssetKind.Pdf)));

        Assert.Equal(ContentUploadRejection.TooLarge, rejected.Reason);
        Assert.False(File.Exists(ObjectPath(key)));
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, ".tmp")));
    }

    [Fact]
    public async Task Write_ACancelledUpload_LeavesNoFile()
    {
        var key = StorageKeys.ContentAsset(Guid.NewGuid());
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _store.WriteAsync(key, new MemoryStream(new byte[1000]), cancellation.Token));

        Assert.False(File.Exists(ObjectPath(key)));
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, ".tmp")));
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("content-assets/../../outside")]
    [InlineData("content-assets/..\\..\\outside")]
    [InlineData("/etc/passwd")]
    [InlineData("C:\\Windows\\win.ini")]
    [InlineData("content-assets/0123456789ABCDEF0123456789ABCDEF")]
    [InlineData(".tmp/0123456789abcdef0123456789abcdef")]
    [InlineData("")]
    public async Task EveryOperation_RefusesAKeyNotInTheGeneratedFormat(string key)
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _store.WriteAsync(key, new MemoryStream([1])));
        await Assert.ThrowsAsync<ArgumentException>(() => _store.OpenReadAsync(key));
        await Assert.ThrowsAsync<ArgumentException>(() => _store.DeleteAsync(key));
        Assert.False(Directory.Exists(_root) && Directory.EnumerateFileSystemEntries(_root, "*", SearchOption.AllDirectories).Any(File.Exists));
    }

    [Fact]
    public async Task OpenRead_AMissingObject_IsNull_AndDelete_IsIdempotent()
    {
        var key = StorageKeys.ContentAsset(Guid.NewGuid());
        Assert.Null(await _store.OpenReadAsync(key));
        await _store.WriteAsync(key, new MemoryStream([1]));
        await _store.DeleteAsync(key);
        await _store.DeleteAsync(key);
        Assert.Null(await _store.OpenReadAsync(key));
    }

    [Fact]
    public async Task UnavailableStore_FailsEveryOperationClosed()
    {
        var store = new UnavailableFileStore();
        var key = StorageKeys.ContentAsset(Guid.NewGuid());
        await Assert.ThrowsAsync<FileStoreUnavailableException>(() => store.WriteAsync(key, new MemoryStream([1])));
        await Assert.ThrowsAsync<FileStoreUnavailableException>(() => store.OpenReadAsync(key));
        await Assert.ThrowsAsync<FileStoreUnavailableException>(() => store.DeleteAsync(key));
    }

    // ---------------------------------------------------------------- configuration

    [Fact]
    public void IsSafeRoot_RefusesRelativePaths_AndTheApplicationOrContentDirectories()
    {
        Assert.True(FileStorageOptions.IsSafeRoot(_root));

        Assert.False(FileStorageOptions.IsSafeRoot(null));
        Assert.False(FileStorageOptions.IsSafeRoot(""));
        Assert.False(FileStorageOptions.IsSafeRoot("storage"));
        Assert.False(FileStorageOptions.IsSafeRoot("./storage"));
        Assert.False(FileStorageOptions.IsSafeRoot(AppContext.BaseDirectory));
        Assert.False(FileStorageOptions.IsSafeRoot(Path.Combine(AppContext.BaseDirectory, "wwwroot")));
        Assert.False(FileStorageOptions.IsSafeRoot(Path.Combine(Directory.GetCurrentDirectory(), "uploads")));
        Assert.False(FileStorageOptions.IsSafeRoot(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))));
        Assert.False(FileStorageOptions.IsSafeRoot(Path.GetPathRoot(AppContext.BaseDirectory)));
    }

    [Theory]
    [InlineData(null, null, typeof(UnavailableFileStore))]
    [InlineData("", null, typeof(UnavailableFileStore))]
    [InlineData("Local", "ROOT", typeof(LocalFileStore))]
    public void Register_ChoosesTheStore(string? provider, string? root, Type expected)
    {
        using var services = Build(provider, root == "ROOT" ? _root : root);
        Assert.IsType(expected, services.GetRequiredService<IFileStore>());
    }

    [Theory]
    [InlineData("S3", "ROOT")]                 // not (yet) a provider
    [InlineData("local", "ROOT")]              // exact name only
    [InlineData("Local", null)]                // no root
    [InlineData("Local", "relative/storage")]  // not absolute
    [InlineData("Local", "APP")]               // inside the application directory
    public void Register_AnInvalidConfiguration_StopsTheHost(string provider, string? root)
    {
        var path = root switch
        {
            "ROOT" => _root,
            "APP" => Path.Combine(AppContext.BaseDirectory, "files"),
            _ => root,
        };
        using var services = Build(provider, path);
        Assert.Throws<OptionsValidationException>(() => services.GetRequiredService<IOptions<FileStorageOptions>>().Value);
    }

    [Fact]
    public void Register_AnUnknownKey_StopsTheHost()
    {
        using var services = Build("Local", _root, ("FileStorage:Local:PublicUrl", "https://cdn.example/"));
        Assert.Throws<InvalidOperationException>(() => services.GetRequiredService<IOptions<FileStorageOptions>>().Value);
    }

    private static ServiceProvider Build(string? provider, string? root, params (string Key, string Value)[] extra)
    {
        var values = new Dictionary<string, string?>();
        if (provider is not null)
        {
            values["FileStorage:Provider"] = provider;
        }

        if (root is not null)
        {
            values["FileStorage:Local:RootPath"] = root;
        }

        foreach (var (key, value) in extra)
        {
            values[key] = value;
        }

        var services = new ServiceCollection();
        services.AddLogging();
        FileStorageOptions.Register(services, new ConfigurationBuilder().AddInMemoryCollection(values).Build());
        return services.BuildServiceProvider();
    }

    private string ObjectPath(string key) => Path.Combine(_root, key.Replace('/', Path.DirectorySeparatorChar));
}
