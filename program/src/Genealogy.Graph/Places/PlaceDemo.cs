// Demo seed: reference rows shaped like GeoNames/GNIS imports plus
// local overlay (historical name, jurisdiction change, cemetery).
// Synthetic ids labelled; real data comes from user-supplied files.
namespace Genealogy.Graph.Places;

public static class PlaceDemo
{
    public static PlaceDatabase Build()
    {
        var db = new PlaceDatabase();
        db.ImportReference("GeoNames demo", PlaceImporters.ParseGeoNames(new StringReader(
            "4887398\tQuincy\tQuincy\tQuincy,Keokuk Junction\t39.9356\t-91.4099\tP\tPPL\tUS\t\tIL\t001\t\t\t40633\t\t\tAmerica/Chicago\t2024-01-01\n" +
            "4388780\tCarthage\tCarthage\tCarthage\t37.1767\t-94.3105\tP\tPPL\tUS\t\tMO\t097\t\t\t14514\t\t\tAmerica/Chicago\t2024-01-01\n"),
            new Dictionary<string, string> { ["US.IL"] = "Illinois", ["US.MO"] = "Missouri" },
            new Dictionary<string, string> { ["US.IL.001"] = "Adams", ["US.MO.097"] = "Cedar" }));

        var quincy = db.ByExternalRef(ExternalPlaceSystem.GeoNames, "4887398")!;
        // Local overlay: historical jurisdiction + crossrefs survive re-import.
        db.AddLocalJurisdiction(quincy.Guid, new JurisdictionPeriod(
            "Adams", "Illinois", "USA", null, 1818, "demo: pre-statehood"));
        db.AddCrossRef(quincy.Guid, new ExternalPlaceRef(ExternalPlaceSystem.FamilySearch, "demo-quincy"));
        db.AddCrossRef(quincy.Guid, new ExternalPlaceRef(ExternalPlaceSystem.GettyTgn, "demo-tgn-quincy"));

        db.AddLocal("Keokuk Junction", PlaceKind.Town, "Adams", "Illinois", "USA",
            source: "demo local historical", names:
            [new PlaceName("Golden", 1881, null, Source: "renamed 1881")]);
        var cemetery = db.AddLocal("Demo Cemetery", PlaceKind.Cemetery, "Cedar", "Missouri", "USA",
            source: "demo local cemetery",
            address: new PlaceAddress("100 Demo Cemetery Road", PostalCode: "00000",
                Original: "100 Demo Cemetery Rd", Privacy: PlacePrivacy.Public),
            originalWording: "Demo Cemetery, Cedar Co., Mo.",
            media: [new PlaceMediaRef(PlaceMediaKind.Survey,
                "demo-cemetery-survey.pdf", "Cemetery survey (synthetic)")]);
        var section = db.AddLocal("Section B", PlaceKind.Section,
            parentPlaceGuid: cemetery.Guid, source: "demo container");
        var lot = db.AddLocal("Lot 12", PlaceKind.Lot,
            parentPlaceGuid: section.Guid, source: "demo container");
        db.AddLocal("Plot 1", PlaceKind.Plot,
            parentPlaceGuid: lot.Guid, source: "demo container");
        db.AddLocal("Plot 2", PlaceKind.Plot,
            parentPlaceGuid: lot.Guid, source: "demo container");
        return db;
    }
}
