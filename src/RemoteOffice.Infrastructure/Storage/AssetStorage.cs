using Microsoft.Extensions.Options;

namespace RemoteOffice.Infrastructure.Storage;

public class AssetStorageOptions
{
    public const string Section = "Assets";
    /// <summary>Folder where uploaded images are written.</summary>
    public string RootPath { get; set; } = "uploads";
    /// <summary>Public URL prefix the files are served from.</summary>
    public string PublicBaseUrl { get; set; } = "/uploads";
    public long MaxBytes { get; set; } = 5 * 1024 * 1024;
}

/// <summary>Where uploaded images live. Local disk for v1; an S3/MinIO implementation can replace it.</summary>
public interface IAssetStorage
{
    long MaxBytes { get; }
    Task<string> SaveAsync(Guid tenantId, Guid assetId, string extension, Stream content, CancellationToken ct = default);
    Task DeleteAsync(string url, CancellationToken ct = default);
}

public sealed class LocalDiskAssetStorage(IOptions<AssetStorageOptions> options) : IAssetStorage
{
    private readonly AssetStorageOptions _options = options.Value;

    public long MaxBytes => _options.MaxBytes;

    public async Task<string> SaveAsync(Guid tenantId, Guid assetId, string extension, Stream content, CancellationToken ct = default)
    {
        var folder = Path.Combine(Path.GetFullPath(_options.RootPath), tenantId.ToString("N"));
        Directory.CreateDirectory(folder);
        var fileName = $"{assetId:N}{extension}";
        await using (var file = File.Create(Path.Combine(folder, fileName)))
            await content.CopyToAsync(file, ct);
        return $"{_options.PublicBaseUrl.TrimEnd('/')}/{tenantId:N}/{fileName}";
    }

    public Task DeleteAsync(string url, CancellationToken ct = default)
    {
        var prefix = _options.PublicBaseUrl.TrimEnd('/') + "/";
        if (!url.StartsWith(prefix, StringComparison.Ordinal)) return Task.CompletedTask;

        var root = Path.GetFullPath(_options.RootPath);
        var path = Path.GetFullPath(Path.Combine(root, url[prefix.Length..]));
        // Never delete outside the uploads folder.
        if (path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal) && File.Exists(path))
            File.Delete(path);
        return Task.CompletedTask;
    }
}
