// Family Historian direct reader. FH projects (.fh_proj) point
// at a native GEDCOM file — FH exports/stores GEDCOM 7 — so the
// reader parses that GEDCOM (any version, protected zip too) and
// harvests FH extensions instead of dropping them:
//   _WITN witnesses under facts (with ROLE), fact-set/custom fact
//   tags (_FACT etc.), media regions (_AREA/_CROP under OBJE),
//   and any other underscore extension (counted in loss/notes).
// Standard facts, names, families, sources/citations map into
// the vendor model with GUIDs stable from xrefs.
using Genealogy.Gedcom.Models;
using Genealogy.Gedcom.Parsing;

namespace Genealogy.Graph.Importers.Vendor;

public static class FamilyHistorianReader
{
    private static readonly string[] FactTags =
    [
        "BIRT", "CHR", "DEAT", "BURI", "CREM", "ADOP", "BAPM", "BARM",
        "BASM", "BLES", "CHRA", "CONF", "FCOM", "ORDN", "NATU",
        "EMIG", "IMMI", "CENS", "PROB", "WILL", "GRAD", "RETI",
        "EVEN", "MARR", "DIV", "ENGA", "MARB", "MARC", "MARL",
        "MARS", "ANUL", "OCCU", "RESI", "EDUC", "RELI", "NATI",
        "CAST", "DSCR", "IDNO", "NCHI", "NMR", "PROP", "SSN", "TITL",
    ];

    /// <summary>Parse FH GEDCOM bytes (plain, .gdz/.zip, or
    /// protected zip with password).</summary>
    public static VendorImportResult ReadBytes(
        byte[] content, string sourceName, ZipPassword? password = null)
    {
        var gedcomBytes = GedcomContainer.ExtractGedcomBytes(
            content, password);
        var temp = Path.Combine(Path.GetTempPath(),
            $"genealogy-fh-{Guid.NewGuid():N}.ged");
        try
        {
            File.WriteAllBytes(temp, gedcomBytes);
            var parsed = new GedcomReader().Parse(temp);
            if (parsed.Document is null)
                throw new InvalidDataException(
                    "Family Historian GEDCOM parse failed: "
                    + string.Join("; ", parsed.Issues.Select(
                        i => $"line {i.LineNumber}: {i.Message}")));
            return FromDocument(parsed.Document, sourceName);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    /// <summary>Read an FH project folder: find the .ged inside
    /// (the .fh_proj itself is a pointer file, not data).</summary>
    public static VendorImportResult ReadProjectFolder(string folder)
    {
        var gedFiles = Directory.EnumerateFiles(
                folder, "*.ged", SearchOption.AllDirectories)
            .ToArray();
        if (gedFiles.Length == 0)
            throw new InvalidDataException(
                $"No .ged file found under '{folder}'; an FH project "
                + "folder should contain its GEDCOM data file.");
        var warnings = gedFiles.Length > 1
            ? new List<string>
            {
                $"{gedFiles.Length} .ged files in project folder; "
                + $"read '{Path.GetFileName(gedFiles[0])}' only.",
            }
            : [];
        var result = ReadBytes(
            File.ReadAllBytes(gedFiles[0]),
            Path.GetFileName(gedFiles[0]));
        return result with
        {
            Warnings = warnings.Concat(result.Warnings).ToList(),
        };
    }

    public static VendorImportResult FromDocument(
        GedcomDocument document, string sourceName)
    {
        var warnings = new List<string>();
        var loss = new List<VendorLossEntry>();
        var head = document.Header;
        var version = head is null ? null
            : Descendants(head).FirstOrDefault(n => n.Tag == "VERS")?.Value;
        var source = head is null ? null
            : ChildValue(head, "SOUR");
        warnings.Add(
            $"GEDCOM version {version ?? "unknown"}"
            + (source is null ? "" : $", source {source}")
            + "; Family Historian native GEDCOM 7 read directly.");

        Guid PersonGuid(string xref) => VendorGuid.For(
            VendorKind.FamilyHistorian, "person", xref);
        Guid FamilyGuid(string xref) => VendorGuid.For(
            VendorKind.FamilyHistorian, "family", xref);

        var sources = document.Roots
            .Where(r => r.Tag == "SOUR" && r.XrefId is not null)
            .ToDictionary(r => r.XrefId!,
                r => ChildValue(r, "TITL") ?? r.XrefId!,
                StringComparer.OrdinalIgnoreCase);

        var extensionCounts = new Dictionary<string, long>(
            StringComparer.OrdinalIgnoreCase);
        void CountExtension(string tag) =>
            extensionCounts[tag] = extensionCounts.GetValueOrDefault(tag) + 1;

        var events = new List<VendorEvent>();
        var people = new List<VendorPerson>();
        var mediaRegions = 0;

        VendorEvent BuildEvent(
            GedcomNode fact, Guid? personId, Guid? familyId,
            string ownerXref)
        {
            var type = fact.Tag == "EVEN"
                ? ChildValue(fact, "TYPE") ?? "EVEN"
                : fact.Tag;
            var witnesses = new List<VendorWitness>();
            var citations = new List<VendorCitation>();
            foreach (var child in fact.Children)
            {
                if (child.Tag == "_WITN")
                {
                    CountExtension("_WITN");
                    var witnessXref = child.Value?.Trim();
                    witnesses.Add(new VendorWitness(
                        witnessXref is null ? null
                            : PersonGuid(witnessXref),
                        witnessXref,
                        ChildValue(child, "ROLE")
                        ?? ChildValue(child, "_ROLE")
                        ?? "Witness"));
                }
                else if (child.Tag == "SOUR")
                {
                    var sourceXref = child.Value?.Trim();
                    citations.Add(new VendorCitation(
                        VendorGuid.For(VendorKind.FamilyHistorian,
                            "citation",
                            $"{ownerXref}:{type}:{citations.Count}"),
                        sourceXref is null ? null
                            : sources.GetValueOrDefault(
                                sourceXref, sourceXref),
                        ChildValue(child, "PAGE"),
                        sourceXref));
                }
                else if (child.Tag.StartsWith('_'))
                {
                    CountExtension(child.Tag);
                }
            }
            return new VendorEvent(
                VendorGuid.For(VendorKind.FamilyHistorian, "event",
                    $"{ownerXref}:{type}:{events.Count}"),
                type, ChildValue(fact, "DATE"),
                ChildValue(fact, "PLAC"), fact.Value,
                personId, familyId, witnesses, citations);
        }

        foreach (var indi in document.Individuals)
        {
            var xref = indi.XrefId ?? $"I{people.Count}";
            var names = indi.Children.Where(c => c.Tag == "NAME")
                .Select((n, i) => new VendorName(
                    (n.Value ?? "").Replace("/", "").Trim(),
                    ChildValue(n, "TYPE"), i == 0))
                .Where(n => n.Value.Length > 0).ToList();
            var notes = new List<string>();
            string? birth = null, death = null;
            foreach (var child in indi.Children)
            {
                if (FactTags.Contains(child.Tag)
                    || child.Tag.StartsWith('_'))
                {
                    if (child.Tag.StartsWith('_'))
                    {
                        // FH custom fact / fact-set tag: keep as event.
                        CountExtension(child.Tag);
                    }
                    var ev = BuildEvent(child, PersonGuid(xref), null, xref);
                    events.Add(ev);
                    if (child.Tag == "BIRT") birth = ev.Date;
                    if (child.Tag == "DEAT") death = ev.Date;
                }
                else if (child.Tag == "NOTE" && child.Value is not null)
                {
                    notes.Add(child.Value);
                }
                else if (child.Tag == "OBJE")
                {
                    foreach (var objeChild in Descendants(child))
                    {
                        if (objeChild.Tag is "_AREA" or "_CROP" or "CROP")
                        {
                            mediaRegions++;
                            CountExtension(objeChild.Tag);
                            notes.Add(
                                $"Media region {objeChild.Tag}: "
                                + $"{objeChild.Value} "
                                + string.Join(" ", objeChild.Children
                                    .Select(c => $"{c.Tag}={c.Value}")));
                        }
                    }
                }
            }
            people.Add(new VendorPerson(
                PersonGuid(xref), xref, names,
                ChildValue(indi, "SEX"),
                VendorReaderCommon.LooksLiving(birth, death),
                new Dictionary<string, string>(), notes));
        }

        var families = new List<VendorFamily>();
        foreach (var fam in document.Families)
        {
            var xref = fam.XrefId ?? $"F{families.Count}";
            foreach (var child in fam.Children.Where(c =>
                         FactTags.Contains(c.Tag)
                         || c.Tag.StartsWith('_')))
            {
                if (child.Tag.StartsWith('_'))
                    CountExtension(child.Tag);
                events.Add(BuildEvent(
                    child, null, FamilyGuid(xref), xref));
            }
            families.Add(new VendorFamily(
                FamilyGuid(xref), xref,
                ChildValue(fam, "HUSB") is { } h ? PersonGuid(h) : null,
                ChildValue(fam, "WIFE") is { } w ? PersonGuid(w) : null,
                fam.Children.Where(c => c.Tag == "CHIL")
                    .Select(c => c.Value)
                    .Where(v => v is not null)
                    .Select(v => PersonGuid(v!)).ToList()));
        }

        foreach (var (tag, count) in extensionCounts
                     .Where(kv => kv.Key is not ("_WITN" or "_AREA"
                         or "_CROP"))
                     .OrderByDescending(kv => kv.Value))
        {
            loss.Add(new VendorLossEntry("fh-extension-tag", count,
                $"{tag}: FH extension kept as event/note where "
                + "possible; exact FH semantics not interpreted."));
        }
        if (mediaRegions > 0)
            warnings.Add($"{mediaRegions} media region(s) "
                + "(_AREA/_CROP) preserved in person notes.");
        var witnessTotal = events.Sum(e => e.Witnesses.Count);
        if (witnessTotal > 0)
            warnings.Add($"{witnessTotal} FH _WITN witness(es) "
                + "mapped with roles.");

        return new VendorImportResult(
            VendorKind.FamilyHistorian, sourceName, people, families,
            events, [], loss, warnings);
    }

    private static string? ChildValue(GedcomNode node, string tag) =>
        node.Children.FirstOrDefault(c =>
            c.Tag.Equals(tag, StringComparison.OrdinalIgnoreCase))?.Value;

    private static IEnumerable<GedcomNode> Descendants(GedcomNode node)
    {
        foreach (var child in node.Children)
        {
            yield return child;
            foreach (var descendant in Descendants(child))
                yield return descendant;
        }
    }
}
