// Real-tree loading path (project author, 2026-12-28: "eventually need a real
// tree"). GEDCOM file -> graph/UI persons, families, events/tags.
// the project author's real tree is NOT loaded until he supplies the file; the
// sample is synthetic. Living/private handling: living persons can be
// masked (name -> "Living", dates/notes withheld) for display/sharing.
// Large trees: counts + paged/searchable person list, graph projection
// capped by caller; see docs/real-tree-import.md performance notes.
using Genealogy.Gedcom.Models;
using Genealogy.Gedcom.Parsing;
using Genealogy.Graph.Cypher;

namespace Genealogy.Graph.Importers;

public sealed record RealTreePerson(
    string XrefId,
    string Name,
    string? Sex,
    string? BirthDate,
    string? BirthPlace,
    string? DeathDate,
    bool IsLiving,
    IReadOnlyList<RealTreeEvent> Events,
    IReadOnlyList<string> Notes,
    IReadOnlyList<Guid> DnaMarkerGuids,
    WorkedPersonStatus Status,
    IReadOnlyList<string> IdentityKeys);

public sealed record RealTreeEvent(
    string Tag, string? Date, string? Place, string? Value);

public sealed record RealTreeFamily(
    string XrefId,
    string? HusbandXref,
    string? WifeXref,
    IReadOnlyList<string> ChildXrefs,
    IReadOnlyList<RealTreeEvent> Events);

public sealed record RealTreeLoadResult(
    string SourceName,
    bool IsSample,
    IReadOnlyList<RealTreePerson> People,
    IReadOnlyList<RealTreeFamily> Families,
    IReadOnlyList<string> Warnings,
    ImportProvenance Provenance)
{
    public int LivingCount => People.Count(p => p.IsLiving);
    public int DnaMarkerCount => People.Sum(p => p.DnaMarkerGuids.Count);
}

public sealed record TreeLoadProgress(
    int RecordsRead, int PeopleLoaded, int FamiliesLoaded,
    long BytesRead, long TotalBytes)
{
    public double Fraction => TotalBytes == 0 ? 1 : (double)BytesRead / TotalBytes;
}

public sealed record RealTreeOptions(
    bool MaskLiving = false,
    int LivingBirthYearCutoff = 1925);

public static class RealTreeLoader
{
    /// <summary>Load a GEDCOM file supplied by project author (Ancestry/FTM export).
    /// Throws FileNotFoundException when the file is absent — callers must
    /// not claim a real tree is loaded without a supplied file.</summary>
    public static RealTreeLoadResult LoadFile(string path,
        RealTreeOptions? options = null, bool isSample = false,
        ZipPassword? password = null)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException(
                "GEDCOM file not supplied/found; no real tree loaded.", path);
        var parsed = new GedcomReader().Parse(path, password);
        var warnings = parsed.Issues
            .Select(i => $"Line {i.LineNumber}: {i.Message}").ToList();
        if (parsed.Document is null)
            throw new InvalidDataException(
                $"GEDCOM parse failed: {string.Join("; ", warnings)}");
        return Load(parsed.Document, Path.GetFileName(path), options, isSample, warnings);
    }

    public static RealTreeLoadResult Load(GedcomDocument document, string sourceName,
        RealTreeOptions? options = null, bool isSample = false,
        List<string>? warnings = null)
    {
        options ??= new RealTreeOptions();
        warnings ??= [];
        var worked = GedcomWorkedDataInterpreter.Interpret(document, sourceName)
            .Records.ToDictionary(r => r.Value.XrefId, r => r.Value);
        var people = new List<RealTreePerson>();
        foreach (var indi in document.Individuals)
        {
            var xref = indi.XrefId ?? "";
            var name = (GedcomWorkedDataInterpreter.ChildValue(indi, "NAME") ?? xref)
                .Replace("/", "").Trim();
            var events = indi.Children
                .Where(c => c.Tag is "BIRT" or "DEAT" or "MARR" or "BURI" or "CHR"
                    or "ADOP" or "EVEN" or "RESI" or "OCCU")
                .Select(c => new RealTreeEvent(
                    c.Tag == "EVEN"
                        ? GedcomWorkedDataInterpreter.ChildValue(c, "TYPE") ?? "EVEN"
                        : c.Tag,
                    GedcomWorkedDataInterpreter.ChildValue(c, "DATE"),
                    GedcomWorkedDataInterpreter.ChildValue(c, "PLAC"),
                    c.Value))
                .ToList();
            var birth = events.FirstOrDefault(e => e.Tag == "BIRT");
            var death = events.FirstOrDefault(e => e.Tag == "DEAT");
            var birthYear = ParseYear(birth?.Date);
            var isLiving = death is null
                && (birthYear is null || birthYear >= options.LivingBirthYearCutoff);
            var notes = GedcomWorkedDataInterpreter.Descendants(indi)
                .Where(n => n.Tag == "NOTE" && !string.IsNullOrWhiteSpace(n.Value))
                .Select(n => n.Value!).ToList();
            var w = worked.GetValueOrDefault(xref);
            var person = new RealTreePerson(xref, name,
                GedcomWorkedDataInterpreter.ChildValue(indi, "SEX"),
                birth?.Date, birth?.Place, death?.Date, isLiving, events, notes,
                w?.DnaMarkerGuids ?? [],
                w?.Status ?? TagsPictureInterpreter.Interpret(name, null, null),
                IdentityKeysOf(indi, w));
            people.Add(options.MaskLiving && isLiving ? Mask(person) : person);
        }

        var families = document.Families.Select(fam => new RealTreeFamily(
            fam.XrefId ?? "",
            GedcomWorkedDataInterpreter.ChildValue(fam, "HUSB"),
            GedcomWorkedDataInterpreter.ChildValue(fam, "WIFE"),
            fam.Children.Where(c => c.Tag == "CHIL")
                .Select(c => c.Value ?? "").Where(v => v.Length > 0).ToList(),
            fam.Children.Where(c => c.Tag is "MARR" or "DIV" or "EVEN")
                .Select(c => new RealTreeEvent(c.Tag,
                    GedcomWorkedDataInterpreter.ChildValue(c, "DATE"),
                    GedcomWorkedDataInterpreter.ChildValue(c, "PLAC"), c.Value))
                .ToList())).ToList();

        return new RealTreeLoadResult(sourceName, isSample, people, families,
            warnings, new ImportProvenance("gedcom-real-tree", sourceName));
    }

    private static RealTreePerson Mask(RealTreePerson person) => person with
    {
        Name = "Living",
        BirthDate = null, BirthPlace = null, DeathDate = null,
        Events = [], Notes = [],
        Status = person.Status with { PersonLabel = "Living" },
    };

    private static int? ParseYear(string? date)
    {
        if (date is null) return null;
        var match = System.Text.RegularExpressions.Regex.Match(date, @"\b(1[0-9]{3}|20[0-9]{2})\b");
        return match.Success ? int.Parse(match.Value) : null;
    }

    /// <summary>Paged, searchable person list for large trees — UI never
    /// needs the whole tree in one response.</summary>
    public static (IReadOnlyList<RealTreePerson> Page, int Total) SearchPeople(
        RealTreeLoadResult tree, string? query, int skip = 0, int take = 100)
    {
        take = Math.Clamp(take, 1, 500);
        skip = Math.Max(0, skip);
        var filtered = string.IsNullOrWhiteSpace(query)
            ? tree.People
            : tree.People.Where(p => p.Name.Contains(query,
                StringComparison.OrdinalIgnoreCase)).ToList();
        return (filtered.Skip(skip).Take(take).ToList(), filtered.Count);
    }

    /// <summary>Stable identity keys for merge/dedupe: _UID/UID/GUID tags,
    /// Ancestry _APID, DNA Markers GUIDs. Name is never an identity key.</summary>
    public static IReadOnlyList<string> IdentityKeysOf(GedcomNode indi,
        GedcomWorkedPerson? worked = null)
    {
        var keys = new List<string>();
        foreach (var node in GedcomWorkedDataInterpreter.Descendants(indi))
        {
            if (node.Tag is "_UID" or "UID" or "GUID" or "_APID"
                && !string.IsNullOrWhiteSpace(node.Value))
                keys.Add($"{node.Tag}:{node.Value.Trim()}");
        }
        foreach (var guid in worked?.DnaMarkerGuids ?? [])
            keys.Add($"DNA-MARKERS:{guid:D}");
        return keys.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Streaming load for a full Ancestry GEDCOM (only option there):
    /// records are parsed/converted one at a time, raw lines and
    /// non-person/family records are discarded, progress reported by
    /// records + bytes. People/families themselves are retained for
    /// search/graph; use SearchPeople paging in UI.
    /// </summary>
    public static RealTreeLoadResult LoadFileStreaming(string path,
        RealTreeOptions? options = null, bool isSample = false,
        Action<TreeLoadProgress>? progress = null, int progressEveryRecords = 1000,
        ZipPassword? password = null)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException(
                "GEDCOM file not supplied/found; no real tree loaded.", path);
        var totalBytes = new FileInfo(path).Length;
        var people = new List<RealTreePerson>();
        var families = new List<RealTreeFamily>();
        var warnings = new List<string>();
        var recordLines = new List<GedcomLine>();
        long bytesRead = 0;
        var lineNumber = 0;
        var records = 0;

        void FlushRecord()
        {
            if (recordLines.Count == 0) return;
            records++;
            try
            {
                var document = new GedcomTreeBuilder().Build(recordLines);
                GedcomTextProcessor.Process(document);
                var part = Load(document, Path.GetFileName(path), options, isSample);
                people.AddRange(part.People);
                families.AddRange(part.Families);
            }
            catch (Exception ex) when (ex is FormatException or InvalidOperationException)
            {
                warnings.Add($"Record {records}: {ex.Message}");
            }
            recordLines.Clear();
            if (progress is not null && records % Math.Max(1, progressEveryRecords) == 0)
                progress(new TreeLoadProgress(records, people.Count, families.Count,
                    bytesRead, totalBytes));
        }

        using var gedcomStream = GedcomContainer.OpenGedcom(path, password);
        using var reader = new StreamReader(gedcomStream,
            System.Text.Encoding.UTF8,
            detectEncodingFromByteOrderMarks: true);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            lineNumber++;
            bytesRead += line.Length + 1;
            if (string.IsNullOrWhiteSpace(line)) continue;
            GedcomLine parsed;
            try { parsed = GedcomLineParser.Parse(line, lineNumber); }
            catch (FormatException ex)
            {
                warnings.Add($"Line {lineNumber}: {ex.Message}");
                continue;
            }
            if (parsed.Level == 0) FlushRecord();
            recordLines.Add(parsed);
        }
        FlushRecord();
        progress?.Invoke(new TreeLoadProgress(records, people.Count,
            families.Count, totalBytes, totalBytes));
        return new RealTreeLoadResult(Path.GetFileName(path), isSample, people,
            families, warnings,
            new ImportProvenance("gedcom-real-tree-streaming", Path.GetFileName(path)));
    }

    /// <summary>Project into Cypher graph: Person nodes + PARENT_OF/SPOUSE.
    /// Relationship kind Unknown unless pedigree data says otherwise —
    /// GEDCOM alone does not prove biological vs legal.</summary>
    public static CypherGraph AddToGraph(this CypherGraph graph, RealTreeLoadResult tree,
        int maxPeople = 5000)
    {
        foreach (var person in tree.People.Take(maxPeople))
            graph.AddNode($"tree:{person.XrefId}", "Person",
                ("name", person.Name), ("sex", person.Sex),
                ("isLiving", person.IsLiving),
                ("birthDate", person.BirthDate), ("deathDate", person.DeathDate),
                ("pictureStatus", person.Status.Picture.ToString()),
                ("role", person.Status.Role.ToString()),
                ("dnaMarkerCount", (long)person.DnaMarkerGuids.Count));
        var included = tree.People.Take(maxPeople).Select(p => p.XrefId).ToHashSet();
        foreach (var family in tree.Families)
        {
            if (family.HusbandXref is { } husband && family.WifeXref is { } wife
                && included.Contains(husband) && included.Contains(wife))
                graph.AddEdge($"tree-spouse:{family.XrefId}",
                    $"tree:{husband}", $"tree:{wife}", "SPOUSE");
            foreach (var parent in new[] { family.HusbandXref, family.WifeXref })
            {
                if (parent is null || !included.Contains(parent)) continue;
                foreach (var child in family.ChildXrefs.Where(included.Contains))
                    graph.AddEdge($"tree-parent:{family.XrefId}:{parent}->{child}",
                        $"tree:{parent}", $"tree:{child}", "PARENT_OF",
                        ("kind", "Unknown"), ("isBiological", false), ("isLegal", false));
            }
        }
        return graph;
    }
}
