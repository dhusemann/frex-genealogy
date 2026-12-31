namespace Genealogy.Domain;

public sealed class Relationship
{
    public Guid Id { get; set; }

    public Guid PersonAId { get; set; }

    public Guid PersonBId { get; set; }

    public RelationshipType Type { get; set; }

    /// <summary>For Parent/Child relationships: biological vs adoptive/legal/etc.</summary>
    public PedigreeLinkKind Kind { get; set; } = PedigreeLinkKind.Unknown;
}
