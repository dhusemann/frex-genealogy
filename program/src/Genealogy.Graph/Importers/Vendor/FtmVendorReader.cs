// FTM .ftm extraction, extending the probe: when the SQLite
// schema has recognisable Person/Family/Event-shaped tables with
// recognisable columns, extract people/families/events into the
// vendor model. This is heuristic — the FTM schema is proprietary
// and versioned — so every unmapped table/column is a loss entry
// and the result says so. When the schema is opaque, this throws
// with the probe summary instead of inventing people. Read-only.
using Genealogy.Gedcom.Parsing;

namespace Genealogy.Graph.Importers.Vendor;

public static class FtmVendorReader
{
    /// <summary>Extract from .ftm bytes or an .ftmb backup
    /// (embedded .ftm, protected zip password supported).</summary>
    public static VendorImportResult ReadBytes(
        byte[] content, string sourceName, ZipPassword? password = null)
    {
        var probe = FtmProbe.ProbeBytes(content, sourceName, password);
        byte[] ftmBytes;
        if (probe.IsZipContainer)
        {
            if (probe.EmbeddedGedcomEntry is not null
                && probe.EmbeddedTreeEntry is null)
                throw new InvalidDataException(
                    "FTM backup embeds GEDCOM, not a tree file; "
                    + "import it through the GEDCOM route.");
            if (probe.EmbeddedTreeEntry is null)
                throw new InvalidDataException(
                    "FTM backup has no embedded .ftm tree entry; "
                    + "nothing to extract.");
            var info = ProtectedZip.InspectBytes(content)!;
            var entry = info.Entries.First(e =>
                e.Name == probe.EmbeddedTreeEntry);
            using var stream = new MemoryStream(content);
            ftmBytes = entry.IsEncrypted
                ? ProtectedZip.DecryptEntryToBytes(
                    stream, entry.Name, password)
                : ExtractPlain(content, entry.Name);
        }
        else
        {
            ftmBytes = content;
        }
        return Extract(ftmBytes, sourceName, probe);
    }

    private static byte[] ExtractPlain(byte[] content, string entryName)
    {
        using var stream = new MemoryStream(content);
        using var archive = new System.IO.Compression.ZipArchive(
            stream, System.IO.Compression.ZipArchiveMode.Read);
        var entry = archive.GetEntry(entryName)
            ?? throw new InvalidDataException(
                $"Entry '{entryName}' vanished from container.");
        using var input = entry.Open();
        using var output = new MemoryStream();
        input.CopyTo(output);
        return output.ToArray();
    }

    private static VendorImportResult Extract(
        byte[] ftmBytes, string sourceName, FtmProbeReport probe)
    {
        var warnings = new List<string>
        {
            "FTM extraction is heuristic (proprietary schema); "
            + "verify counts against FTM before trusting it. "
            + "GEDCOM export from FTM remains the fallback.",
        };
        var loss = new List<VendorLossEntry>();
        using var db = SqliteVendorDb.Open(ftmBytes, sourceName);
        var personTable = db.TableNamed("Person", "People", "Individual");
        if (personTable is null)
            throw new InvalidDataException(
                "FTM schema opaque: no Person-shaped table among ["
                + string.Join(", ", db.Schema.Keys)
                + "]. Probe only; export GEDCOM from FTM.");
        var familyTable = db.TableNamed("Family", "Families");
        var eventTable = db.TableNamed("Event", "Fact", "Events", "Facts");
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { personTable, familyTable ?? "", eventTable ?? "" };
        foreach (var table in db.Schema.Keys.Where(t => !known.Contains(t)))
        {
            long count;
            try { count = db.Rows(table).Count; }
            catch (Microsoft.Data.Sqlite.SqliteException) { count = -1; }
            if (count > 0)
                loss.Add(new VendorLossEntry("ftm-unmapped-table", count,
                    $"{table} ({string.Join(", ", db.Schema[table])}) "
                    + "not mapped by heuristic extraction."));
        }

        Guid PersonGuid(string id) =>
            VendorGuid.For(VendorKind.FamilyTreeMaker, "person", id);

        var events = new List<VendorEvent>();
        var birthByPerson = new Dictionary<string, string?>(
            StringComparer.OrdinalIgnoreCase);
        var deathByPerson = new Dictionary<string, string?>(
            StringComparer.OrdinalIgnoreCase);
        if (eventTable is not null)
            foreach (var row in db.Rows(eventTable))
            {
                var person = VendorReaderCommon.Pick(row,
                    "PersonID", "Person", "OwnerID");
                var type = VendorReaderCommon.Pick(row,
                    "Type", "EventType", "FactType", "Name") ?? "EVEN";
                var date = VendorReaderCommon.Pick(row,
                    "Date", "EventDate", "SortDate");
                events.Add(new VendorEvent(
                    VendorGuid.For(VendorKind.FamilyTreeMaker, "event",
                        VendorReaderCommon.Pick(row, "EventID", "ID")
                        ?? $"row{events.Count}"),
                    NormalizeTag(type), date,
                    VendorReaderCommon.Pick(row, "Place", "PlaceName"),
                    VendorReaderCommon.Pick(row, "Description", "Value"),
                    person is null ? null : PersonGuid(person),
                    FamilyId: null, [], []));
                if (person is not null)
                {
                    if (NormalizeTag(type) == "BIRT")
                        birthByPerson[person] = date;
                    if (NormalizeTag(type) == "DEAT")
                        deathByPerson[person] = date;
                }
            }
        else
            loss.Add(new VendorLossEntry("ftm-no-events", 1,
                "No Event/Fact-shaped table; people/families only."));

        var people = new List<VendorPerson>();
        foreach (var row in db.Rows(personTable))
        {
            var id = VendorReaderCommon.Pick(row,
                "PersonID", "ID", "Person");
            if (id is null) continue;
            var name = VendorReaderCommon.Pick(row,
                    "FullName", "Name", "DisplayName")
                ?? string.Join(" ", new[]
                {
                    VendorReaderCommon.Pick(row, "GivenName", "FirstName"),
                    VendorReaderCommon.Pick(row, "Surname", "LastName"),
                }.Where(x => x is not null)).Trim();
            var birth = VendorReaderCommon.Pick(row,
                    "BirthDate", "DateOfBirth")
                ?? birthByPerson.GetValueOrDefault(id);
            var death = VendorReaderCommon.Pick(row,
                    "DeathDate", "DateOfDeath")
                ?? deathByPerson.GetValueOrDefault(id);
            if (birth is not null && !birthByPerson.ContainsKey(id))
                events.Add(SyntheticEvent(id, "BIRT", birth));
            if (death is not null && !deathByPerson.ContainsKey(id))
                events.Add(SyntheticEvent(id, "DEAT", death));
            people.Add(new VendorPerson(
                PersonGuid(id), id,
                name.Length > 0
                    ? [new VendorName(name, IsPrimary: true)] : [],
                VendorReaderCommon.Pick(row, "Sex", "Gender"),
                VendorReaderCommon.LooksLiving(birth, death),
                new Dictionary<string, string>(), []));
        }

        var families = new List<VendorFamily>();
        if (familyTable is not null)
            foreach (var row in db.Rows(familyTable))
            {
                var id = VendorReaderCommon.Pick(row, "FamilyID", "ID")
                    ?? $"row{families.Count}";
                var partner1 = VendorReaderCommon.Pick(row,
                    "HusbandID", "FatherID", "Partner1ID", "Spouse1ID");
                var partner2 = VendorReaderCommon.Pick(row,
                    "WifeID", "MotherID", "Partner2ID", "Spouse2ID");
                families.Add(new VendorFamily(
                    VendorGuid.For(VendorKind.FamilyTreeMaker,
                        "family", id),
                    id,
                    partner1 is null ? null : PersonGuid(partner1),
                    partner2 is null ? null : PersonGuid(partner2),
                    []));
            }
        if (families.All(f => f.ChildIds.Count == 0) && families.Count > 0)
            loss.Add(new VendorLossEntry("ftm-family-children", families.Count,
                "Child links not found in a recognisable shape; "
                + "families carry partners only."));

        return new VendorImportResult(
            VendorKind.FamilyTreeMaker, sourceName, people, families,
            events, [], loss, warnings);

        VendorEvent SyntheticEvent(string personId, string type, string date) =>
            new(VendorGuid.For(VendorKind.FamilyTreeMaker, "event",
                    $"{personId}:{type}"),
                type, date, null, null, PersonGuid(personId),
                null, [], []);
    }

    private static string NormalizeTag(string type) =>
        type.Trim().ToUpperInvariant() switch
        {
            "BIRTH" => "BIRT",
            "DEATH" => "DEAT",
            "MARRIAGE" => "MARR",
            "BURIAL" => "BURI",
            var t => t,
        };
}
