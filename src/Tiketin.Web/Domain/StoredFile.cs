namespace Tiketin.Web.Domain;

/// <summary>Attachment bytes, when Storage:Provider is Database.</summary>
public class StoredFile
{
    public Guid Id { get; set; }
    public byte[] Content { get; set; } = [];
    public long SizeBytes { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
