using Microsoft.EntityFrameworkCore;
using Tiketin.Web.Data;
using Tiketin.Web.Domain;
using Tiketin.Web.Services.Interfaces;

namespace Tiketin.Web.Infrastructure;

/// <summary>
/// Stores attachments in Postgres, for hosts whose disk does not survive a restart
/// (Render's free tier). Files are at most 5 MB, and Storage:MaxTotalMegabytes caps the
/// total so uploads cannot fill a small database.
/// </summary>
public class DatabaseFileStorage(AppDbContext db, IConfiguration configuration, TimeProvider clock) : IFileStorage
{
    private const string Prefix = "db/";

    public async Task<string> SaveAsync(Stream content, string originalFileName, CancellationToken ct = default)
    {
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);

        var limitBytes = configuration.GetValue("Storage:MaxTotalMegabytes", 200L) * 1024 * 1024;
        var usedBytes = await db.StoredFiles.SumAsync(f => (long?)f.SizeBytes, ct) ?? 0;
        if (usedBytes + buffer.Length > limitBytes)
        {
            throw new DomainRuleException("Ruang penyimpanan lampiran sudah penuh. Hubungi admin.");
        }

        var file = new StoredFile
        {
            Id = Guid.NewGuid(),
            Content = buffer.ToArray(),
            SizeBytes = buffer.Length,
            CreatedAt = clock.GetUtcNow()
        };
        db.StoredFiles.Add(file);
        await db.SaveChangesAsync(ct);
        db.Entry(file).State = EntityState.Detached; // do not keep the bytes tracked

        return $"{Prefix}{file.Id:N}";
    }

    public async Task<Stream?> OpenReadAsync(string storagePath, CancellationToken ct = default)
    {
        if (!TryParse(storagePath, out var id))
        {
            return null; // written by another provider
        }

        var content = await db.StoredFiles.AsNoTracking()
            .Where(f => f.Id == id)
            .Select(f => f.Content)
            .SingleOrDefaultAsync(ct);
        return content is null ? null : new MemoryStream(content, writable: false);
    }

    public async Task DeleteAsync(string storagePath, CancellationToken ct = default)
    {
        if (TryParse(storagePath, out var id))
        {
            await db.StoredFiles.Where(f => f.Id == id).ExecuteDeleteAsync(ct);
        }
    }

    private static bool TryParse(string storagePath, out Guid id)
    {
        id = default;
        return storagePath.StartsWith(Prefix, StringComparison.Ordinal)
            && Guid.TryParse(storagePath.AsSpan(Prefix.Length), out id);
    }
}
