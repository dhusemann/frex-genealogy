using Genealogy.Graph.Edges;
using Genealogy.Graph.Nodes;

namespace Genealogy.Graph.Genogram;

/// <summary>
/// Full professional genogram support (McGoldrick standard symbols/lines).
/// project author directed 2026-12-30: supported even though he will not use the
/// full professional aspects himself. Person cards stay the default tree
/// view; the genogram is an optional toggle view. Every record carries a
/// GUID and provenance (asserted by / at / confidence / note), mirroring
/// the assertion model of the FREX exchange draft: a genogram claim
/// (an emotional line, a condition) is an assertion, not a settled fact.
/// </summary>
public enum GenogramGender
{
    Unknown = 0,
    Male,
    Female,
    /// <summary>Square with inner circle (McGoldrick transgender symbol;
    /// inner shape = sex assigned at birth, outer = gender identity).</summary>
    TransgenderMan,
    /// <summary>Circle with inner square.</summary>
    TransgenderWoman,
    /// <summary>Diamond with inner shape / half-shaded diamond variants.</summary>
    Nonbinary,
    Intersex,
}

/// <summary>Life-status symbol modifiers drawn on/around the person shape.</summary>
public enum GenogramLifeStatus
{
    Alive = 0,
    Deceased,          // X through symbol + death year
    Stillbirth,        // small symbol with X
    Miscarriage,       // small filled triangle
    InducedAbortion,   // small triangle with X
    Pregnancy,         // triangle inside the person's symbol
}

/// <summary>How a child joined the family, drawn as brackets.</summary>
public enum GenogramPlacement
{
    None = 0,
    Adopted,   // solid brackets [ ]
    Foster,    // dashed brackets
}

/// <summary>Union (partner) line kinds.</summary>
public enum GenogramUnionKind
{
    Marriage = 0,      // solid line, dates on line
    Divorce,           // solid line with //
    Separation,        // solid line with /
    Cohabitation,      // dashed line
    Engaged,           // dashed line with E / ring marker
    Committed,         // double solid line (committed partnership)
    SeparatedDivorced, // // with separation date retained in note
    Affair,            // dotted line
    Unknown,
}

/// <summary>Emotional relationship line kinds (McGoldrick).</summary>
public enum GenogramEmotionalKind
{
    Close = 0,        // double line
    VeryCloseFused,   // triple line
    Conflictual,      // zigzag
    Distant,          // dotted
    CutOff,           // line with perpendicular bars at ends
    Hostile,          // zigzag with arrowheads / heavier zigzag
    CloseHostile,     // double line + zigzag
    FocusedOn,        // arrow toward the focused person
    Neglect,          // arrow with broken shaft toward neglected person
    Abuse,            // arrow with zigzag shaft toward abused person
    Harmonious,       // line with small circles
    Indifferent,      // dashed thin
}

/// <summary>Medical shading pattern slots. A condition claims a slot;
/// the legend maps slot -> condition so the same pattern means the same
/// condition across the whole genogram (medical genogram convention).</summary>
public enum GenogramPattern
{
    None = 0,
    SolidDark,
    HalfLeft,
    HalfRight,
    HalfTop,
    HalfBottom,
    DiagonalStripes,
    CrossHatch,
    Dots,
    QuarterTopLeft,
    QuarterBottomRight,
}

public enum GenogramAnnotationKind
{
    Cultural = 0,
    Spiritual,
    Occupation,
    Migration,
    Other,
}

/// <summary>Provenance shared by genogram records (assertion-style).</summary>
public sealed record GenogramProvenance(
    string? AssertedBy = null,
    DateTimeOffset? AssertedAt = null,
    string Confidence = "supported",
    string? Note = null,
    IReadOnlyList<Guid>? CitationIds = null);

public sealed record GenogramPerson(
    Guid Id,
    string Name,
    GenogramGender Gender = GenogramGender.Unknown,
    int? BirthYear = null,
    int? DeathYear = null,
    bool IsLiving = false,
    bool IsIndexPerson = false,
    GenogramLifeStatus LifeStatus = GenogramLifeStatus.Alive,
    GenogramPlacement Placement = GenogramPlacement.None,
    Guid? PersonRef = null,
    string? CauseOfDeath = null,
    GenogramProvenance? Provenance = null)
{
    public bool IsDeceased =>
        LifeStatus == GenogramLifeStatus.Deceased || DeathYear is not null;

    public GenogramShape Shape => Gender switch
    {
        GenogramGender.Male or GenogramGender.TransgenderMan => GenogramShape.Square,
        GenogramGender.Female or GenogramGender.TransgenderWoman => GenogramShape.Circle,
        _ => GenogramShape.Diamond,
    };

    public static GenogramGender FromSex(Sex sex) => sex switch
    {
        Sex.Male => GenogramGender.Male,
        Sex.Female => GenogramGender.Female,
        Sex.Other => GenogramGender.Nonbinary,
        _ => GenogramGender.Unknown,
    };
}

public sealed record GenogramUnion(
    Guid Id,
    Guid PartnerA,
    Guid PartnerB,
    GenogramUnionKind Kind = GenogramUnionKind.Marriage,
    int? StartYear = null,
    int? EndYear = null,
    GenogramProvenance? Provenance = null);

/// <summary>Parent -> child link. Kind carries biological/adoptive/foster/
/// step/legal; BirthEventId ties siblings to the birth-event node so
/// multiple birth + zygosity (unknown first-class, never guessed) draws
/// the identical bar / fraternal V / unknown connector.</summary>
public sealed record GenogramParentLink(
    Guid Id,
    Guid ParentId,
    Guid ChildId,
    RelationshipKind Kind = RelationshipKind.Biological,
    Guid? BirthEventId = null,
    GenogramProvenance? Provenance = null);

public sealed record GenogramEmotionalLine(
    Guid Id,
    Guid FromId,
    Guid ToId,
    GenogramEmotionalKind Kind,
    GenogramProvenance? Provenance = null)
{
    /// <summary>Directed kinds point From -> To.</summary>
    public bool IsDirected => Kind is GenogramEmotionalKind.FocusedOn
        or GenogramEmotionalKind.Neglect or GenogramEmotionalKind.Abuse;
}

public sealed record GenogramCondition(
    Guid Id,
    Guid PersonId,
    string Condition,
    GenogramPattern Pattern = GenogramPattern.SolidDark,
    int? AgeAtOnset = null,
    bool IsCauseOfDeath = false,
    GenogramProvenance? Provenance = null);

/// <summary>People living in one household: dotted outline around members.</summary>
public sealed record GenogramHousehold(
    Guid Id,
    string Label,
    IReadOnlyList<Guid> MemberIds,
    GenogramProvenance? Provenance = null);

/// <summary>Cultural / spiritual / occupation annotation beside a symbol.</summary>
public sealed record GenogramAnnotation(
    Guid Id,
    Guid? PersonId,
    string Text,
    GenogramAnnotationKind Kind = GenogramAnnotationKind.Cultural,
    string? Symbol = null,
    GenogramProvenance? Provenance = null);

/// <summary>Birth event as exchanged in the genogram: one delivery,
/// recorded once (FREX §8.4). The child has exactly one birth event,
/// carrying the workbench birth conclusion; the mother/parents have
/// one birth event per delivery, single or multiple children grouped
/// in it. Same record both sides — never duplicated per child.
/// ParentIds lists biological parents where known; an absent parent
/// is unknown, never a placeholder. Zygosity Unknown stays Unknown.</summary>
public sealed record GenogramBirthEvent(
    Guid Id,
    IReadOnlyList<Guid> ChildIds,
    Zygosity Zygosity = Zygosity.Unknown,
    int? Year = null,
    IReadOnlyList<Guid>? ParentIds = null)
{
    public IReadOnlyList<Guid> Parents => ParentIds ?? [];
    public bool IsMultiple => ChildIds.Count > 1;
    public string Label => ChildIds.Count <= 1
        ? "Single birth"
        : Zygosity switch
        {
            Zygosity.Monozygotic => "Identical (monozygotic)",
            Zygosity.Polyzygotic => "Fraternal (polyzygotic)",
            Zygosity.Mixed => "Mixed zygosity",
            _ => "Multiple birth — zygosity unknown",
        };
}

/// <summary>One genogram document: all records for a drawing/exchange.</summary>
public sealed record GenogramDocument(
    IReadOnlyList<GenogramPerson> People,
    IReadOnlyList<GenogramUnion> Unions,
    IReadOnlyList<GenogramParentLink> ParentLinks,
    IReadOnlyList<GenogramEmotionalLine>? EmotionalLines = null,
    IReadOnlyList<GenogramCondition>? Conditions = null,
    IReadOnlyList<GenogramHousehold>? Households = null,
    IReadOnlyList<GenogramAnnotation>? Annotations = null,
    IReadOnlyList<GenogramBirthEvent>? BirthEvents = null,
    string Title = "Genogram",
    GenogramDnaLayer? Dna = null)
{
    public IReadOnlyList<GenogramEmotionalLine> Emotional => EmotionalLines ?? [];
    public IReadOnlyList<GenogramCondition> Medical => Conditions ?? [];
    public IReadOnlyList<GenogramHousehold> HouseholdList => Households ?? [];
    public IReadOnlyList<GenogramAnnotation> AnnotationList => Annotations ?? [];
    public IReadOnlyList<GenogramBirthEvent> Births => BirthEvents ?? [];

    public GenogramPerson? Person(Guid id) => People.FirstOrDefault(p => p.Id == id);

    /// <summary>Structural validation: references resolve, no self-union,
    /// pattern slots map to one condition each (legend integrity).</summary>
    public IReadOnlyList<string> Validate()
    {
        var issues = new List<string>();
        var ids = People.Select(p => p.Id).ToHashSet();
        if (ids.Count != People.Count)
            issues.Add("Duplicate person GUID in genogram.");
        foreach (var u in Unions)
        {
            if (u.PartnerA == u.PartnerB) issues.Add($"Union {u.Id} joins a person to themselves.");
            if (!ids.Contains(u.PartnerA) || !ids.Contains(u.PartnerB))
                issues.Add($"Union {u.Id} references a missing person.");
        }
        foreach (var l in ParentLinks)
            if (!ids.Contains(l.ParentId) || !ids.Contains(l.ChildId))
                issues.Add($"Parent link {l.Id} references a missing person.");
        foreach (var e in Emotional)
            if (!ids.Contains(e.FromId) || !ids.Contains(e.ToId))
                issues.Add($"Emotional line {e.Id} references a missing person.");
        foreach (var c in Medical)
            if (!ids.Contains(c.PersonId))
                issues.Add($"Condition {c.Id} references a missing person.");
        foreach (var h in HouseholdList)
            if (h.MemberIds.Any(m => !ids.Contains(m)))
                issues.Add($"Household '{h.Label}' references a missing person.");
        // One pattern slot = one condition name, else the legend lies.
        foreach (var g in Medical.Where(c => c.Pattern != GenogramPattern.None)
                     .GroupBy(c => c.Pattern))
        {
            var names = g.Select(c => c.Condition).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (names.Count > 1)
                issues.Add($"Pattern {g.Key} is used for {names.Count} conditions ({string.Join(", ", names)}); one slot must mean one condition.");
        }
        foreach (var b in Births)
        {
            if (b.ChildIds.Count == 0)
                issues.Add($"Birth event {b.Id} has no children.");
            if (b.ChildIds.Distinct().Count() != b.ChildIds.Count)
                issues.Add($"Birth event {b.Id} lists a child more than once.");
            if (b.ChildIds.Any(c => !ids.Contains(c)))
                issues.Add($"Birth event {b.Id} references a missing child.");
            if (b.Parents.Any(p => !ids.Contains(p)))
                issues.Add($"Birth event {b.Id} references a missing parent.");
            if (b.Parents.Intersect(b.ChildIds).Any())
                issues.Add($"Birth event {b.Id} lists a parent as its own child.");
        }
        // FREX §8.4: a child has exactly one birth event. The same
        // child in two events is a conflict, never a second birth.
        foreach (var g in Births.SelectMany(b => b.ChildIds).GroupBy(c => c)
                     .Where(g => g.Count() > 1))
            issues.Add($"Child {g.Key} appears in {g.Count()} birth events; a child has exactly one.");
        return issues;
    }

    /// <summary>Legend: pattern slot -> condition, in slot order.</summary>
    public IReadOnlyList<(GenogramPattern Pattern, string Condition)> MedicalLegend() =>
        Medical.Where(c => c.Pattern != GenogramPattern.None)
            .GroupBy(c => c.Pattern)
            .OrderBy(g => (int)g.Key)
            .Select(g => (g.Key, g.First().Condition))
            .ToList();
}

/// <summary>Cards and genogram symbols are complementary (project author,
/// 2026-12-30), not either/or: Combined draws the symbol (shape/line
/// meaning) with a compact card attached (name, dates, kit badge,
/// status). Pure symbol and pure card modes remain available.</summary>
public enum GenogramDisplayMode
{
    Combined = 0,
    SymbolsOnly,
    CardsOnly,
}

public sealed record GenogramOptions(
    int GenerationsUp = 2,
    int GenerationsDown = 1,
    bool ShowEmotionalLines = true,
    bool ShowMedical = true,
    bool ShowHouseholds = true,
    bool MaskLiving = true,
    bool DarkTheme = true,
    bool ShowDna = true,
    bool ShowClusters = false,
    Guid? SelectedMatchId = null,
    Guid? SelectedPersonId = null,
    GenogramDisplayMode DisplayMode = GenogramDisplayMode.Combined)
{
    /// <summary>Three-generation ancestry default: grandparents /
    /// parents / focus, plus children below.</summary>
    public static GenogramOptions ThreeGeneration { get; } = new();
}
