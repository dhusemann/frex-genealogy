// TMG (The Master Genealogist) direct reader: .pjc project +
// Visual FoxPro DBF tables. TMG table/column naming varies by
// version and dataset, so mapping is column-alias driven and
// every unmapped table/column lands in the loss report instead
// of being guessed. People, names, tags/events, witnesses/roles,
// flags, citations, sources and places map into the vendor model.
// Input is a filename->bytes set (project folder or zip upload);
// vendor files are never written.
using Genealogy.Gedcom.Parsing;

namespace Genealogy.Graph.Importers.Vendor;

public static class TmgReader
{
    private static readonly string[] PersonIdAliases =
        ["PER_NO", "PERNO", "PERSON", "PERSONID", "PER_ID", "ID"];
    private static readonly string[] EventIdAliases =
        ["E_NO", "ENO", "EVENT", "EVENTID", "EVENT_ID", "TAG_NO"];
    private static readonly string[] EventTypeAliases =
        ["ETYPENO", "ETYPE", "TYPE", "TAG", "TAGTYPE", "EVENTTYPE"];
    private static readonly string[] SourceIdAliases =
        ["SOURCENO", "SOURCE", "SOURCEID", "SOURCE_ID", "S_NO"];
    private static readonly string[] PlaceIdAliases =
        ["PLACENO", "PLACEID", "PLACE_ID", "L_NO"];

    /// <summary>Read a TMG project from a folder (read-only).</summary>
    public static VendorImportResult ReadFolder(string folder)
    {
        var files = new Dictionary<string, byte[]>(
            StringComparer.OrdinalIgnoreCase);
        foreach (var path in Directory.EnumerateFiles(folder))
        {
            var ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext is ".dbf" or ".fpt" or ".dbt" or ".pjc")
                files[Path.GetFileName(path)] = File.ReadAllBytes(path);
        }
        return ReadFiles(files, Path.GetFileName(
            folder.TrimEnd(Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar)));
    }

    /// <summary>Read a TMG project zipped for upload (protected
    /// zip password supported; decrypted in memory only).</summary>
    public static VendorImportResult ReadZip(
        byte[] content, string fileName, ZipPassword? password = null)
    {
        var info = ProtectedZip.InspectBytes(content)
            ?? throw new InvalidDataException(
                "TMG upload is not a zip containing project tables.");
        var files = new Dictionary<string, byte[]>(
            StringComparer.OrdinalIgnoreCase);
        using var stream = new MemoryStream(content);
        foreach (var entry in info.Entries.Where(e => !e.IsDirectory))
        {
            var ext = entry.Extension;
            if (ext is not (".dbf" or ".fpt" or ".dbt" or ".pjc"))
                continue;
            stream.Position = 0;
            files[Path.GetFileName(entry.Name)] = entry.IsEncrypted
                ? ProtectedZip.DecryptEntryToBytes(
                    stream, entry.Name, password)
                : ExtractPlain(content, entry.Name);
        }
        return ReadFiles(files, fileName);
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

    public static VendorImportResult ReadFiles(
        IReadOnlyDictionary<string, byte[]> files, string sourceName)
    {
        var warnings = new List<string>();
        var loss = new List<VendorLossEntry>();
        if (!files.Keys.Any(k => k.EndsWith(".pjc",
                StringComparison.OrdinalIgnoreCase)))
            warnings.Add("No .pjc project file in the set; reading "
                + "DBF tables found anyway (dataset may be partial).");

        var tables = new List<DbfTable>();
        foreach (var (name, bytes) in files.Where(f =>
                     f.Key.EndsWith(".dbf",
                         StringComparison.OrdinalIgnoreCase)))
        {
            var stem = Path.GetFileNameWithoutExtension(name);
            var memo = files.FirstOrDefault(f =>
                Path.GetFileNameWithoutExtension(f.Key).Equals(
                    stem, StringComparison.OrdinalIgnoreCase)
                && (f.Key.EndsWith(".fpt",
                        StringComparison.OrdinalIgnoreCase)
                    || f.Key.EndsWith(".dbt",
                        StringComparison.OrdinalIgnoreCase))).Value;
            try
            {
                var table = DbfReader.Parse(name, bytes, memo);
                tables.Add(table);
                warnings.AddRange(table.Warnings);
                if (table.DeletedRows > 0)
                    loss.Add(new VendorLossEntry("tmg-deleted-rows",
                        table.DeletedRows,
                        $"{name}: deleted DBF rows skipped."));
            }
            catch (InvalidDataException ex)
            {
                loss.Add(new VendorLossEntry("tmg-unreadable-table", 1,
                    ex.Message));
            }
        }
        if (tables.Count == 0)
            throw new InvalidDataException(
                "No readable TMG DBF tables found in the set.");

        // Tag-type lookup (ETYPENO -> label) when a table provides it.
        var tagTypes = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase);
        foreach (var table in tables)
        {
            var columns = table.Fields.Select(f => f.Name).ToArray();
            if (!VendorReaderCommon.HasAnyColumn(columns, EventTypeAliases)
                || !VendorReaderCommon.HasAnyColumn(columns,
                    "LABEL", "NAME", "TAGNAME", "ABBREV"))
                continue;
            if (VendorReaderCommon.HasAnyColumn(columns, PersonIdAliases))
                continue;
            foreach (var row in table.Rows)
            {
                var id = VendorReaderCommon.Pick(row, EventTypeAliases);
                var label = VendorReaderCommon.Pick(row,
                    "LABEL", "TAGNAME", "NAME", "ABBREV");
                if (id is not null && label is not null)
                    tagTypes[id] = label;
            }
        }

        var places = new List<VendorPlace>();
        var placeById = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase);
        var sources = new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase);
        var namesByPerson = new Dictionary<string, List<VendorName>>(
            StringComparer.OrdinalIgnoreCase);
        var flagsByPerson = new Dictionary<string,
            Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        var peopleRows = new List<IReadOnlyDictionary<string, string?>>();
        var eventRows = new List<IReadOnlyDictionary<string, string?>>();
        var witnessRows = new List<IReadOnlyDictionary<string, string?>>();
        var citationRows = new List<IReadOnlyDictionary<string, string?>>();
        var parentsByChild = new Dictionary<string,
            (string? Father, string? Mother)>(StringComparer.OrdinalIgnoreCase);

        foreach (var table in tables)
        {
            var columns = table.Fields.Select(f => f.Name).ToArray();
            bool Has(params string[] aliases) =>
                VendorReaderCommon.HasAnyColumn(columns, aliases);
            var role =
                Has("ROLE") && Has(EventIdAliases) && Has(PersonIdAliases)
                    ? "witnesses"
                : Has(SourceIdAliases) && (Has(EventIdAliases)
                        || Has(PersonIdAliases))
                    && Has("DETAIL", "CD", "CITATION", "PAGE", "MEMO")
                    ? "citations"
                : Has(EventTypeAliases) && Has(PersonIdAliases)
                    ? "events"
                : Has(PlaceIdAliases) && Has("PLACE", "NAME", "PLACENAME")
                    && !Has(PersonIdAliases)
                    ? "places"
                : Has(SourceIdAliases) && Has("TITLE", "SOURCETITLE")
                    && !Has(PersonIdAliases) && !Has(EventIdAliases)
                    ? "sources"
                : Has("FLAG", "FLAGNAME") && Has(PersonIdAliases)
                    ? "flags"
                : Has(PersonIdAliases)
                    && (Has("SEX", "GENDER") || Has("FATHER", "FATHERID")
                        || Has("MOTHER", "MOTHERID"))
                    ? "people"
                : Has(PersonIdAliases)
                    && Has("NAME", "GIVEN", "SURNAME", "SURN", "FULLNAME")
                    ? "names"
                : Has(PersonIdAliases)
                    && (Has("FATHER", "FATHERID") || Has("MOTHER", "MOTHERID"))
                    ? "people"
                : "unmapped";
            switch (role)
            {
                case "witnesses": witnessRows.AddRange(table.Rows); break;
                case "citations": citationRows.AddRange(table.Rows); break;
                case "events": eventRows.AddRange(table.Rows); break;
                case "people": peopleRows.AddRange(table.Rows); break;
                case "places":
                    foreach (var row in table.Rows)
                    {
                        var id = VendorReaderCommon.Pick(row, PlaceIdAliases);
                        var placeName = VendorReaderCommon.Pick(row,
                            "PLACE", "PLACENAME", "NAME");
                        if (id is null || placeName is null) continue;
                        placeById[id] = placeName;
                        places.Add(new VendorPlace(
                            VendorGuid.For(VendorKind.Tmg, "place", id),
                            id, placeName));
                    }
                    break;
                case "sources":
                    foreach (var row in table.Rows)
                    {
                        var id = VendorReaderCommon.Pick(row, SourceIdAliases);
                        var title = VendorReaderCommon.Pick(row,
                            "TITLE", "SOURCETITLE");
                        if (id is not null && title is not null)
                            sources[id] = title;
                    }
                    break;
                case "flags":
                    foreach (var row in table.Rows)
                    {
                        var person = VendorReaderCommon.Pick(
                            row, PersonIdAliases);
                        var flag = VendorReaderCommon.Pick(
                            row, "FLAG", "FLAGNAME");
                        var value = VendorReaderCommon.Pick(
                            row, "VALUE", "FLAGVALUE") ?? "true";
                        if (person is null || flag is null) continue;
                        if (!flagsByPerson.TryGetValue(person, out var map))
                            flagsByPerson[person] = map = new(
                                StringComparer.OrdinalIgnoreCase);
                        map[flag] = value;
                    }
                    break;
                case "names":
                    foreach (var row in table.Rows)
                    {
                        var person = VendorReaderCommon.Pick(
                            row, PersonIdAliases);
                        if (person is null) continue;
                        var value = VendorReaderCommon.Pick(row,
                                "NAME", "FULLNAME")
                            ?? string.Join(" ", new[]
                            {
                                VendorReaderCommon.Pick(row, "GIVEN"),
                                VendorReaderCommon.Pick(row,
                                    "SURNAME", "SURN"),
                            }.Where(x => x is not null));
                        if (string.IsNullOrWhiteSpace(value)) continue;
                        var primary = VendorReaderCommon.Pick(row,
                            "PRIMARY", "ISPRIMARY", "PREFERRED");
                        if (!namesByPerson.TryGetValue(person, out var list))
                            namesByPerson[person] = list = [];
                        list.Add(new VendorName(value.Trim(),
                            VendorReaderCommon.Pick(row, "NAMETYPE", "TYPE"),
                            primary is "true" or "1" or "Y" or "y"
                            || list.Count == 0));
                    }
                    break;
                default:
                    if (table.Rows.Count > 0)
                        loss.Add(new VendorLossEntry("tmg-unmapped-table",
                            table.Rows.Count,
                            $"{table.Name}: columns [{string.Join(", ", columns)}] "
                            + "did not match a known TMG role; rows not imported."));
                    break;
            }
        }

        // People: people table first, then anyone named/evented.
        var personIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sexByPerson = new Dictionary<string, string?>(
            StringComparer.OrdinalIgnoreCase);
        foreach (var row in peopleRows)
        {
            var id = VendorReaderCommon.Pick(row, PersonIdAliases);
            if (id is null) continue;
            personIds.Add(id);
            sexByPerson[id] = VendorReaderCommon.Pick(row, "SEX", "GENDER");
            var father = VendorReaderCommon.Pick(row, "FATHER", "FATHERID");
            var mother = VendorReaderCommon.Pick(row, "MOTHER", "MOTHERID");
            if (father is not null || mother is not null)
                parentsByChild[id] = (father, mother);
            // Extra single-char/flag-like columns ride as flags.
            foreach (var (column, value) in row)
            {
                if (value is null || PersonIdAliases.Contains(column,
                        StringComparer.OrdinalIgnoreCase)
                    || column is "SEX" or "GENDER" or "FATHER" or "MOTHER"
                        or "FATHERID" or "MOTHERID")
                    continue;
                if (!flagsByPerson.TryGetValue(id, out var map))
                    flagsByPerson[id] = map = new(
                        StringComparer.OrdinalIgnoreCase);
                map.TryAdd(column, value);
            }
        }
        foreach (var id in namesByPerson.Keys) personIds.Add(id);
        foreach (var row in eventRows)
        {
            var id = VendorReaderCommon.Pick(row, PersonIdAliases);
            if (id is not null) personIds.Add(id);
        }

        Guid PersonGuid(string vendorId) =>
            VendorGuid.For(VendorKind.Tmg, "person", vendorId);

        var witnessesByEvent = witnessRows
            .GroupBy(r => VendorReaderCommon.Pick(r, EventIdAliases) ?? "",
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(),
                StringComparer.OrdinalIgnoreCase);
        var citationsByEvent = citationRows
            .GroupBy(r => VendorReaderCommon.Pick(r, EventIdAliases) ?? "",
                StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(),
                StringComparer.OrdinalIgnoreCase);

        var events = new List<VendorEvent>();
        var birthByPerson = new Dictionary<string, string?>(
            StringComparer.OrdinalIgnoreCase);
        var deathByPerson = new Dictionary<string, string?>(
            StringComparer.OrdinalIgnoreCase);
        var unmappedEventTypes = 0;
        foreach (var row in eventRows)
        {
            var eventId = VendorReaderCommon.Pick(row, EventIdAliases)
                ?? $"row{events.Count}";
            var person = VendorReaderCommon.Pick(row, PersonIdAliases);
            var rawType = VendorReaderCommon.Pick(row, EventTypeAliases)
                ?? "EVEN";
            var type = tagTypes.GetValueOrDefault(rawType, rawType);
            if (int.TryParse(rawType, out _) && type == rawType)
                unmappedEventTypes++;
            var date = VendorReaderCommon.Pick(row,
                "DATE", "SDATE", "EVENTDATE");
            var placeId = VendorReaderCommon.Pick(row, PlaceIdAliases);
            var place = VendorReaderCommon.Pick(row, "PLACE", "PLACENAME")
                ?? (placeId is null ? null
                    : placeById.GetValueOrDefault(placeId));
            var witnesses = witnessesByEvent
                .GetValueOrDefault(eventId, [])
                .Select(w =>
                {
                    var wp = VendorReaderCommon.Pick(w, PersonIdAliases);
                    return new VendorWitness(
                        wp is null ? null : PersonGuid(wp), wp,
                        VendorReaderCommon.Pick(w, "ROLE") ?? "Witness");
                }).ToList();
            var citations = citationsByEvent
                .GetValueOrDefault(eventId, [])
                .Select((c, i) =>
                {
                    var sourceId = VendorReaderCommon.Pick(
                        c, SourceIdAliases);
                    return new VendorCitation(
                        VendorGuid.For(VendorKind.Tmg, "citation",
                            $"{eventId}:{i}"),
                        sourceId is null ? null
                            : sources.GetValueOrDefault(sourceId, sourceId),
                        VendorReaderCommon.Pick(c,
                            "DETAIL", "CD", "CITATION", "PAGE", "MEMO"),
                        sourceId);
                }).ToList();
            events.Add(new VendorEvent(
                VendorGuid.For(VendorKind.Tmg, "event", eventId),
                NormalizeTag(type), date, place,
                VendorReaderCommon.Pick(row, "MEMO", "VALUE", "NOTE"),
                person is null ? null : PersonGuid(person),
                FamilyId: null, witnesses, citations, eventId));
            if (person is not null)
            {
                if (NormalizeTag(type) == "BIRT")
                    birthByPerson[person] = date;
                if (NormalizeTag(type) == "DEAT")
                    deathByPerson[person] = date;
            }
        }
        if (unmappedEventTypes > 0)
            loss.Add(new VendorLossEntry("tmg-event-type-ids",
                unmappedEventTypes,
                "Numeric TMG tag-type IDs with no label table; kept "
                + "as raw type IDs on events."));
        var orphanWitnesses = witnessRows.Count(r =>
            !eventRows.Any(e =>
                VendorReaderCommon.Pick(e, EventIdAliases)
                == VendorReaderCommon.Pick(r, EventIdAliases)));
        if (orphanWitnesses > 0)
            loss.Add(new VendorLossEntry("tmg-orphan-witnesses",
                orphanWitnesses,
                "Witness rows whose event row was not found."));

        var people = personIds.OrderBy(id => id,
                StringComparer.OrdinalIgnoreCase)
            .Select(id => new VendorPerson(
                PersonGuid(id), id,
                namesByPerson.GetValueOrDefault(id, []),
                sexByPerson.GetValueOrDefault(id),
                VendorReaderCommon.LooksLiving(
                    birthByPerson.GetValueOrDefault(id),
                    deathByPerson.GetValueOrDefault(id)),
                flagsByPerson.GetValueOrDefault(id,
                    new Dictionary<string, string>()),
                [])).ToList();

        var families = parentsByChild
            .GroupBy(kv => $"{kv.Value.Father}|{kv.Value.Mother}",
                StringComparer.OrdinalIgnoreCase)
            .Select(g => new VendorFamily(
                VendorGuid.For(VendorKind.Tmg, "family", g.Key),
                g.Key,
                g.First().Value.Father is { } f ? PersonGuid(f) : null,
                g.First().Value.Mother is { } m ? PersonGuid(m) : null,
                g.Select(kv => PersonGuid(kv.Key)).ToList()))
            .ToList();
        if (families.Count == 0)
            warnings.Add("No father/mother links found; families "
                + "could not be synthesized from TMG tables supplied.");

        return new VendorImportResult(
            VendorKind.Tmg, sourceName, people, families, events,
            places, loss, warnings);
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
