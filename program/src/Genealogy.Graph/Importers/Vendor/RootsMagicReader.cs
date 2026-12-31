// RootsMagic direct reader: .rmtree/.rmgc SQLite, read-only.
// Maps PersonTable/NameTable/FamilyTable/ChildTable/EventTable/
// FactTypeTable/PlaceTable/SourceTable/CitationTable when present
// with recognisable columns; anything else is a loss entry with
// the actual schema named. RootsMagic dates are a proprietary
// string encoding — kept raw and flagged, never reinterpreted.
namespace Genealogy.Graph.Importers.Vendor;

public static class RootsMagicReader
{
    public static VendorImportResult ReadBytes(
        byte[] content, string sourceName)
    {
        var warnings = new List<string>();
        var loss = new List<VendorLossEntry>();
        using var db = SqliteVendorDb.Open(content, sourceName);

        var personTable = db.TableNamed("PersonTable", "Person");
        if (personTable is null)
            throw new InvalidDataException(
                "No PersonTable found; schema tables are: "
                + string.Join(", ", db.Schema.Keys)
                + ". Not imported as RootsMagic.");
        var nameTable = db.TableNamed("NameTable", "Name");
        var familyTable = db.TableNamed("FamilyTable", "Family");
        var childTable = db.TableNamed("ChildTable", "Child");
        var eventTable = db.TableNamed("EventTable", "Event");
        var factTypeTable = db.TableNamed("FactTypeTable", "FactType");
        var placeTable = db.TableNamed("PlaceTable", "Place");
        var sourceTable = db.TableNamed("SourceTable", "Source");
        var citationTable = db.TableNamed("CitationTable", "Citation");
        var witnessTable = db.TableNamed("WitnessTable", "Witness");
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            personTable, nameTable ?? "", familyTable ?? "",
            childTable ?? "", eventTable ?? "", factTypeTable ?? "",
            placeTable ?? "", sourceTable ?? "", citationTable ?? "",
            witnessTable ?? "",
        };
        foreach (var table in db.Schema.Keys.Where(t => !known.Contains(t)))
        {
            long count;
            try { count = db.Rows(table).Count; }
            catch (Microsoft.Data.Sqlite.SqliteException) { count = -1; }
            if (count != 0)
                loss.Add(new VendorLossEntry("rootsmagic-unmapped-table",
                    Math.Max(count, 0),
                    $"{table} ({string.Join(", ", db.Schema[table])}) "
                    + "not mapped by this reader."));
        }

        Guid PersonGuid(string id) =>
            VendorGuid.For(VendorKind.RootsMagic, "person", id);

        var places = new List<VendorPlace>();
        var placeById = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase);
        if (placeTable is not null)
            foreach (var row in db.Rows(placeTable))
            {
                var id = VendorReaderCommon.Pick(row, "PlaceID", "ID");
                var name = VendorReaderCommon.Pick(row, "Name", "Place");
                if (id is null || name is null) continue;
                placeById[id] = name;
                places.Add(new VendorPlace(
                    VendorGuid.For(VendorKind.RootsMagic, "place", id),
                    id, name));
            }

        var factTypes = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase);
        if (factTypeTable is not null)
            foreach (var row in db.Rows(factTypeTable))
            {
                var id = VendorReaderCommon.Pick(row, "FactTypeID", "ID");
                var name = VendorReaderCommon.Pick(row, "Name", "Abbreviation");
                if (id is not null && name is not null)
                    factTypes[id] = name;
            }

        var sources = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase);
        if (sourceTable is not null)
            foreach (var row in db.Rows(sourceTable))
            {
                var id = VendorReaderCommon.Pick(row, "SourceID", "ID");
                var title = VendorReaderCommon.Pick(row, "Name", "Title");
                if (id is not null && title is not null)
                    sources[id] = title;
            }

        var namesByPerson = new Dictionary<string, List<VendorName>>(
            StringComparer.OrdinalIgnoreCase);
        if (nameTable is not null)
            foreach (var row in db.Rows(nameTable))
            {
                var owner = VendorReaderCommon.Pick(row,
                    "OwnerID", "PersonID", "Owner");
                if (owner is null) continue;
                var given = VendorReaderCommon.Pick(row, "Given", "GivenNames");
                var surname = VendorReaderCommon.Pick(row, "Surname", "LastName");
                var value = string.Join(" ",
                    new[] { given, surname }.Where(x => x is not null)).Trim();
                if (value.Length == 0)
                    value = VendorReaderCommon.Pick(row, "Name") ?? "";
                if (value.Length == 0) continue;
                var primary = VendorReaderCommon.Pick(row, "IsPrimary");
                if (!namesByPerson.TryGetValue(owner, out var list))
                    namesByPerson[owner] = list = [];
                list.Add(new VendorName(value,
                    VendorReaderCommon.Pick(row, "NameType"),
                    primary is "1" or "true" || list.Count == 0));
            }
        else
            loss.Add(new VendorLossEntry("rootsmagic-no-names", 1,
                "No NameTable; people carry vendor IDs only."));

        var citationsByEvent = new Dictionary<string,
            List<VendorCitation>>(StringComparer.OrdinalIgnoreCase);
        if (citationTable is not null)
            foreach (var row in db.Rows(citationTable))
            {
                var eventId = VendorReaderCommon.Pick(row, "EventID", "OwnerID");
                if (eventId is null) continue;
                var sourceId = VendorReaderCommon.Pick(row, "SourceID");
                var citationId = VendorReaderCommon.Pick(row,
                    "CitationID", "ID") ?? Guid.NewGuid().ToString("N");
                if (!citationsByEvent.TryGetValue(eventId, out var list))
                    citationsByEvent[eventId] = list = [];
                list.Add(new VendorCitation(
                    VendorGuid.For(VendorKind.RootsMagic, "citation",
                        citationId),
                    sourceId is null ? null
                        : sources.GetValueOrDefault(sourceId, sourceId),
                    VendorReaderCommon.Pick(row,
                        "CitationName", "Page", "Detail", "ActualText"),
                    citationId));
            }

        var witnessesByEvent = new Dictionary<string,
            List<VendorWitness>>(StringComparer.OrdinalIgnoreCase);
        if (witnessTable is not null)
            foreach (var row in db.Rows(witnessTable))
            {
                var eventId = VendorReaderCommon.Pick(row, "EventID");
                var personId = VendorReaderCommon.Pick(row, "PersonID");
                if (eventId is null) continue;
                if (!witnessesByEvent.TryGetValue(eventId, out var list))
                    witnessesByEvent[eventId] = list = [];
                list.Add(new VendorWitness(
                    personId is null ? null : PersonGuid(personId),
                    personId,
                    VendorReaderCommon.Pick(row, "Role") ?? "Witness"));
            }

        var events = new List<VendorEvent>();
        var birthByPerson = new Dictionary<string, string?>(
            StringComparer.OrdinalIgnoreCase);
        var deathByPerson = new Dictionary<string, string?>(
            StringComparer.OrdinalIgnoreCase);
        var rawDates = 0;
        if (eventTable is not null)
            foreach (var row in db.Rows(eventTable))
            {
                var eventId = VendorReaderCommon.Pick(row, "EventID", "ID")
                    ?? $"row{events.Count}";
                var ownerType = VendorReaderCommon.Pick(row, "OwnerType");
                var owner = VendorReaderCommon.Pick(row, "OwnerID", "PersonID");
                var typeId = VendorReaderCommon.Pick(row,
                    "EventType", "FactTypeID", "Type");
                var type = typeId is null ? "EVEN"
                    : factTypes.GetValueOrDefault(typeId, typeId);
                var date = VendorReaderCommon.Pick(row, "Date", "SortDate");
                if (date is not null
                    && VendorReaderCommon.ExtractYear(date) is null)
                    rawDates++;
                var placeId = VendorReaderCommon.Pick(row, "PlaceID");
                // OwnerType 0=person, 1=family in RootsMagic.
                var isFamily = ownerType is "1" or "Family";
                events.Add(new VendorEvent(
                    VendorGuid.For(VendorKind.RootsMagic, "event", eventId),
                    NormalizeTag(type), date,
                    placeId is null ? null
                        : placeById.GetValueOrDefault(placeId),
                    VendorReaderCommon.Pick(row, "Details", "Description"),
                    !isFamily && owner is not null
                        ? PersonGuid(owner) : null,
                    isFamily && owner is not null
                        ? VendorGuid.For(VendorKind.RootsMagic,
                            "family", owner)
                        : null,
                    witnessesByEvent.GetValueOrDefault(eventId, []),
                    citationsByEvent.GetValueOrDefault(eventId, []),
                    eventId));
                if (!isFamily && owner is not null)
                {
                    if (NormalizeTag(type) == "BIRT")
                        birthByPerson[owner] = date;
                    if (NormalizeTag(type) == "DEAT")
                        deathByPerson[owner] = date;
                }
            }
        if (rawDates > 0)
            loss.Add(new VendorLossEntry("rootsmagic-date-encoding",
                rawDates,
                "RootsMagic proprietary date strings kept raw; "
                + "year extraction failed for these events."));

        var people = new List<VendorPerson>();
        foreach (var row in db.Rows(personTable))
        {
            var id = VendorReaderCommon.Pick(row, "PersonID", "ID");
            if (id is null) continue;
            var sex = VendorReaderCommon.Pick(row, "Sex") switch
            {
                "0" or "M" or "Male" => "M",
                "1" or "F" or "Female" => "F",
                var other => other,
            };
            var livingFlag = VendorReaderCommon.Pick(row, "Living");
            var isLiving = livingFlag is "1" or "true"
                || (livingFlag is null && VendorReaderCommon.LooksLiving(
                    birthByPerson.GetValueOrDefault(id),
                    deathByPerson.GetValueOrDefault(id)));
            people.Add(new VendorPerson(
                PersonGuid(id), id,
                namesByPerson.GetValueOrDefault(id, []),
                sex, isLiving,
                new Dictionary<string, string>(),
                VendorReaderCommon.Pick(row, "Note") is { } note
                    ? [note] : []));
        }

        var childrenByFamily = new Dictionary<string, List<Guid>>(
            StringComparer.OrdinalIgnoreCase);
        if (childTable is not null)
            foreach (var row in db.Rows(childTable))
            {
                var family = VendorReaderCommon.Pick(row, "FamilyID");
                var child = VendorReaderCommon.Pick(row, "ChildID", "PersonID");
                if (family is null || child is null) continue;
                if (!childrenByFamily.TryGetValue(family, out var list))
                    childrenByFamily[family] = list = [];
                list.Add(PersonGuid(child));
            }
        var families = new List<VendorFamily>();
        if (familyTable is not null)
            foreach (var row in db.Rows(familyTable))
            {
                var id = VendorReaderCommon.Pick(row, "FamilyID", "ID");
                if (id is null) continue;
                var father = VendorReaderCommon.Pick(row, "FatherID");
                var mother = VendorReaderCommon.Pick(row, "MotherID");
                families.Add(new VendorFamily(
                    VendorGuid.For(VendorKind.RootsMagic, "family", id),
                    id,
                    father is null or "0" ? null : PersonGuid(father),
                    mother is null or "0" ? null : PersonGuid(mother),
                    childrenByFamily.GetValueOrDefault(id, [])));
            }
        else
            loss.Add(new VendorLossEntry("rootsmagic-no-families", 1,
                "No FamilyTable found; families not imported."));

        warnings.Add("RootsMagic file opened read-only/immutable "
            + "on a temp copy; original untouched.");
        return new VendorImportResult(
            VendorKind.RootsMagic, sourceName, people, families,
            events, places, loss, warnings);
    }

    private static string NormalizeTag(string type) =>
        type.Trim().ToUpperInvariant() switch
        {
            "BIRTH" => "BIRT",
            "DEATH" => "DEAT",
            "MARRIAGE" => "MARR",
            "BURIAL" => "BURI",
            "CHRISTENING" or "BAPTISM" => "CHR",
            var t => t,
        };
}
