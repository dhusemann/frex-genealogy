using Genealogy.Graph.Edges;

namespace Genealogy.Graph.Genogram;

/// <summary>
/// Synthetic fictional genogram exercising symbols, union/emotional
/// lines, medical shading, households, annotations, multiple birth and
/// the DNA matching overlay. Invented people only — no real family.
/// Three generations around index person Maya (fictional).
/// </summary>
public static class SyntheticGenogram
{
    private static Guid G(int n) =>
        Guid.Parse($"00000000-0000-4000-8000-{n:D12}");

    public static readonly Guid Grandfather = G(1);
    public static readonly Guid Grandmother = G(2);
    public static readonly Guid Father = G(3);
    public static readonly Guid Mother = G(4);
    public static readonly Guid Aunt = G(5);
    public static readonly Guid UnclePartner = G(6);
    public static readonly Guid Index = G(7);        // Maya, fictional
    public static readonly Guid TwinSibling = G(8);
    public static readonly Guid AdoptedSibling = G(9);
    public static readonly Guid Partner = G(10);
    public static readonly Guid Child = G(11);
    public static readonly Guid Cousin = G(12);
    public static readonly Guid HalfSibling = G(13);

    public static GenogramDocument Build()
    {
        var prov = new GenogramProvenance("synthetic demo", null, "supported",
            "Fictional demo data.");
        var people = new List<GenogramPerson>
        {
            new(Grandfather, "Walter Fictional", GenogramGender.Male, 1938, 2011,
                CauseOfDeath: "heart disease (fictional)", Provenance: prov),
            new(Grandmother, "Edith Fictional", GenogramGender.Female, 1941, 2019,
                Provenance: prov),
            new(Father, "Elias Fictional", GenogramGender.Male, 1965, null,
                IsLiving: true, Provenance: prov),
            new(Mother, "Priya Fictional", GenogramGender.Female, 1967, null,
                IsLiving: true, Provenance: prov),
            new(Aunt, "Rosa Fictional", GenogramGender.Female, 1968, null,
                IsLiving: true, Provenance: prov),
            new(UnclePartner, "Sam Fictional", GenogramGender.TransgenderMan, 1966, null,
                IsLiving: true, Provenance: prov),
            new(Index, "Maya Fictional", GenogramGender.Female, 1994, null,
                IsLiving: true, IsIndexPerson: true, Provenance: prov),
            new(TwinSibling, "Leo Fictional", GenogramGender.Male, 1994, null,
                IsLiving: true, Provenance: prov),
            new(AdoptedSibling, "June Fictional", GenogramGender.Nonbinary, 1998, null,
                IsLiving: true, Placement: GenogramPlacement.Adopted, Provenance: prov),
            new(Partner, "Alex Fictional", GenogramGender.Male, 1993, null,
                IsLiving: true, Provenance: prov),
            new(Child, "Nina Fictional", GenogramGender.Female, 2020, null,
                IsLiving: true, Provenance: prov),
            new(Cousin, "Iris Fictional", GenogramGender.Female, 1996, null,
                IsLiving: true, Provenance: prov),
            new(HalfSibling, "Omar Fictional", GenogramGender.Male, 1990, null,
                IsLiving: true, Provenance: prov),
        };
        var unions = new List<GenogramUnion>
        {
            new(G(101), Grandfather, Grandmother, GenogramUnionKind.Marriage, 1963, 2011, prov),
            new(G(102), Father, Mother, GenogramUnionKind.Marriage, 1992, null, prov),
            new(G(103), Aunt, UnclePartner, GenogramUnionKind.Committed, 2001, null, prov),
            new(G(104), Index, Partner, GenogramUnionKind.Cohabitation, 2019, null, prov),
        };
        var links = new List<GenogramParentLink>();
        var n = 200;
        void Link(Guid parent, Guid child, RelationshipKind kind = RelationshipKind.Biological,
            Guid? birth = null) =>
            links.Add(new GenogramParentLink(G(n++), parent, child, kind, birth, prov));
        var twinBirth = G(301);
        Link(Grandfather, Father); Link(Grandmother, Father);
        Link(Grandfather, Aunt); Link(Grandmother, Aunt);
        Link(Father, Index, birth: twinBirth); Link(Mother, Index, birth: twinBirth);
        Link(Father, TwinSibling, birth: twinBirth); Link(Mother, TwinSibling, birth: twinBirth);
        Link(Father, AdoptedSibling, RelationshipKind.Adoptive);
        Link(Mother, AdoptedSibling, RelationshipKind.Adoptive);
        Link(Father, HalfSibling);
        Link(Aunt, Cousin); Link(UnclePartner, Cousin, RelationshipKind.LegalGuardian);
        Link(Index, Child); Link(Partner, Child);

        var emotional = new List<GenogramEmotionalLine>
        {
            new(G(401), Index, Mother, GenogramEmotionalKind.Close, prov),
            new(G(402), Father, Aunt, GenogramEmotionalKind.Conflictual, prov),
            new(G(403), Index, TwinSibling, GenogramEmotionalKind.VeryCloseFused, prov),
            new(G(404), Father, HalfSibling, GenogramEmotionalKind.Distant, prov),
            new(G(405), Grandmother, Aunt, GenogramEmotionalKind.FocusedOn, prov),
        };
        var conditions = new List<GenogramCondition>
        {
            new(G(501), Grandfather, "Heart disease (fictional)",
                GenogramPattern.SolidDark, 62, IsCauseOfDeath: true, prov),
            new(G(502), Father, "Heart disease (fictional)",
                GenogramPattern.SolidDark, 55, Provenance: prov),
            new(G(503), Grandmother, "Diabetes (fictional)",
                GenogramPattern.DiagonalStripes, 58, Provenance: prov),
            new(G(504), Mother, "Diabetes (fictional)",
                GenogramPattern.DiagonalStripes, 49, Provenance: prov),
        };
        var households = new List<GenogramHousehold>
        {
            new(G(601), "Maya household (fictional)", [Index, Partner, Child], prov),
        };
        var annotations = new List<GenogramAnnotation>
        {
            new(G(701), Mother, "Fictional faith tradition",
                GenogramAnnotationKind.Spiritual, "✦", prov),
            new(G(702), Grandfather, "Migrated 1960 (fictional)",
                GenogramAnnotationKind.Migration, "→", prov),
        };
        var births = new List<GenogramBirthEvent>
        {
            // Zygosity unknown on purpose: always called out, never guessed.
            new(twinBirth, [Index, TwinSibling], Zygosity.Unknown, 1994),
        };

        var dna = new GenogramDnaLayer(
            Kits:
            [
                new(Index, G(801), "Ancestry", IsPrimary: true),
                new(Index, G(802), "MyHeritage"),
                new(TwinSibling, G(803), "Ancestry"),
                new(Cousin, G(804), "FamilyTreeDNA"),
                new(HalfSibling, G(805), "GEDmatch"),
                new(Father, G(806), "Ancestry", IsReconstructed: true, CoveragePercent: 42),
                new(Grandfather, G(807), "Ancestry", IsReconstructed: true, CoveragePercent: 18),
            ],
            Matches:
            [
                // Full sibling (twin, zygosity unknown): solid/black, fits.
                new(G(901), Index, TwinSibling, G(801), G(803), 2610, 44,
                    GenogramDnaStatus.Solid, "full sibling (twin, zygosity unknown)",
                    2200, 3400, IsHalf: false,
                    MrcaPartnerA: Father, MrcaPartnerB: Mother,
                    PathPersonIds: [Index, Father, Mother, TwinSibling],
                    SharedMatchCount: 38, ClusterId: "cluster-a"),
                // First cousin via aunt: solid/black.
                new(G(902), Index, Cousin, G(801), G(804), 812, 27,
                    GenogramDnaStatus.Solid, "1st cousin",
                    396, 1397, IsHalf: false,
                    MrcaPartnerA: Grandfather, MrcaPartnerB: Grandmother,
                    PathPersonIds: [Index, Father, Grandfather, Grandmother, Aunt, Cousin],
                    SharedMatchCount: 21, ClusterId: "cluster-a"),
                // Half sibling: labelled half, fits half range.
                new(G(903), Index, HalfSibling, G(801), G(805), 1310, 31,
                    GenogramDnaStatus.Solid, "half sibling",
                    1160, 2436, IsHalf: true,
                    MrcaPartnerA: Father, MrcaPartnerB: null,
                    PathPersonIds: [Index, Father, HalfSibling],
                    SharedMatchCount: 12, ClusterId: "cluster-b"),
                // Adopted sibling: no DNA expected; shown unplaced/blue if
                // a small match were claimed — demo of blue status.
                new(G(904), Index, AdoptedSibling, G(801), G(808), 18, 2,
                    GenogramDnaStatus.Unplaced, "adoptive sibling — no blood path",
                    null, null, IsHalf: false,
                    SharedMatchCount: 0, ClusterId: null),
            ]);

        return new GenogramDocument(people, unions, links, emotional,
            conditions, households, annotations, births,
            "Genogram — Maya Fictional (synthetic demo)", dna);
    }
}
