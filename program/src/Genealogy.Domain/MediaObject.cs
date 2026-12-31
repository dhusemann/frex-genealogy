namespace Genealogy.Domain;

public sealed class MediaObject
{
    public Guid Id { get; set; }

    public string FileName { get; set; } = "";

    public string? ContentType { get; set; }
}
