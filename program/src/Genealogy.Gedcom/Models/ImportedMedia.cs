namespace Genealogy.Gedcom.Models;

public sealed record ImportedMedia
{
    public string ArchivePath { get; init; } = "";

    public string ContentType { get; init; } = "";
}
