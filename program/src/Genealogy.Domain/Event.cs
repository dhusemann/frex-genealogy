namespace Genealogy.Domain;

public sealed class Event
{
    public Guid Id { get; set; }

    public string Type { get; set; } = "";

    public DateOnly? Date { get; set; }

    public string? Place { get; set; }
}
