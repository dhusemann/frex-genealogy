namespace Genealogy.Domain;

public sealed class SourceCitation
{
    public Guid Id { get; set; }

    public string Title { get; set; } = "";

    public string? Page { get; set; }

    public string? Repository { get; set; }
}
