namespace Tiketin.Web.Services.Interfaces;

/// <summary>Attachment storage: local disk, or the database (Storage:Provider).</summary>
public interface IFileStorage
{
    /// <summary>Persists a file and returns its storage path (opaque key).</summary>
    Task<string> SaveAsync(Stream content, string originalFileName, CancellationToken ct = default);

    /// <summary>Opens a stored file for reading; null when it no longer exists.</summary>
    Task<Stream?> OpenReadAsync(string storagePath, CancellationToken ct = default);

    Task DeleteAsync(string storagePath, CancellationToken ct = default);
}
