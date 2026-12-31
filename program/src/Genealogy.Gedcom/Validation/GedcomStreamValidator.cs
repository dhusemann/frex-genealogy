// Streaming GEDCOM validator (2026-12-29). One pass over lines;
// only per-person/family summaries, xref definitions and pointer
// references are kept, so the 249 MB real file validates without
// loading it as one string or a full node tree. Rule groups are
// toggleable via GedcomValidationOptions. Examples are capped per
// rule; counts are always complete. Living names are masked in
// examples (name -> "Living", xref shown) and raw line text is
// never embedded in a message.
using System.Globalization;
using Genealogy.Gedcom.Parsing;
using System.Text.RegularExpressions;

namespace Genealogy.Gedcom.Validation;

public sealed partial class GedcomStreamValidator
{
    [GeneratedRegex(@"^(\d{1,2}) (?:(@[^ ]+@) )?([A-Za-z0-9_]+)(?: (.*))?$")]
    private static partial Regex LineRegex();

    [GeneratedRegex(@"^@[A-Za-z0-9_][A-Za-z0-9_.\-]*@$")]
    private static partial Regex XrefRegex();

    [GeneratedRegex(
        @"[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}")]
    private static partial Regex GuidRegex();

    private sealed class PersonInfo
    {
        public required string Xref;
        public string? Name;
        public GedcomDateValue? Birth;
        public int BirthLine;
        public GedcomDateValue? Death;
        public int DeathLine;
        public List<string> Famc { get; } = [];
        public List<string> Fams { get; } = [];
        public List<string> MarkerGuids { get; } = [];
        public List<string> OwnGuids { get; } = [];
    }

    private sealed class FamilyInfo
    {
        public required string Xref;
        public string? Husband;
        public string? Wife;
        public List<string> Children { get; } = [];
        public GedcomDateValue? Marriage;
        public int MarriageLine;
    }

    public GedcomValidationReport ValidateFile(
        string path, GedcomValidationOptions? options = null,
        ZipPassword? password = null)
    {
        // Plain .ged, .gdz GEDZIP, zip wrapping a single .ged,
        // password-protected zip, or .ftmb embedding a .ged.
        using var stream = GedcomContainer.OpenGedcom(path, password);
        return Validate(stream, options);
    }

    public GedcomValidationReport Validate(
        Stream stream, GedcomValidationOptions? options = null,
        ZipPassword? password = null)
    {
        options ??= new GedcomValidationOptions();
        var report = new GedcomValidationReport(options.MaxExamplesPerRule);
        var people = new Dictionary<string, PersonInfo>(StringComparer.Ordinal);
        var families = new Dictionary<string, FamilyInfo>(StringComparer.Ordinal);
        var definitions = new Dictionary<string, (string Tag, int Line)>(
            StringComparer.Ordinal);
        var references = new List<(string Target, int Line, string? From, string Tag)>();
        var tagFirstLine = new Dictionary<string, int>(StringComparer.Ordinal);
        var tagExampleLines = new Dictionary<string, List<int>>(
            StringComparer.Ordinal);
        var tagCounts = new Dictionary<string, long>(StringComparer.Ordinal);
        var longLines = new List<(int Line, int Length, string? Xref)>();
        long longLineCount = 0;
        var concLines = new List<int>();
        long concCount = 0;

        long lines = 0, individuals = 0, familyCount = 0, sources = 0, records = 0;
        long markersEvents = 0, dnaTagGuids = 0;
        string? version = null, charset = null, source = null;
        var sawHead = false;
        var sawTrlr = false;
        var headHasGedc = false;
        var prevLevel = -1;
        string? recordTag = null;
        string? recordXref = null;
        PersonInfo? person = null;
        FamilyInfo? family = null;
        var stack = new List<(int Level, string Tag)>();
        // Current event context inside a record (BIRT/DEAT/MARR/EVEN).
        string? eventTag = null;
        var eventIsDnaMarkers = false;

        // Uploads may arrive as a seekable zip/GEDZIP stream saved
        // under a .ged temp name; sniff PK magic and unwrap.
        using var unwrapped = GedcomContainer.OpenGedcom(stream,
            leaveOpen: true, password);
        using var reader = new StreamReader(unwrapped,
            System.Text.Encoding.UTF8, detectEncodingFromByteOrderMarks: true,
            bufferSize: 1 << 16, leaveOpen: true);
        string? raw;
        while ((raw = reader.ReadLine()) is not null)
        {
            lines++;
            var lineNo = (int)Math.Min(lines, int.MaxValue);
            if (string.IsNullOrWhiteSpace(raw))
            {
                if (options.Structure)
                    report.Add("STR-BLANK-LINE", GedcomValidationSeverity.Warning,
                        lineNo, recordXref, "Blank line");
                continue;
            }
            if (options.Structure && raw.EndsWith(' '))
                report.Add("STR-TRAILING-SPACE", GedcomValidationSeverity.Info,
                    lineNo, recordXref, "Trailing space(s) at end of line");
            if (options.Structure && raw.Any(c =>
                    (c < ' ' && c != '\t') || c == '�'))
                report.Add("STR-INVALID-CHAR", GedcomValidationSeverity.Warning,
                    lineNo, recordXref,
                    "Control or replacement character in line");

            var match = LineRegex().Match(raw);
            if (!match.Success)
            {
                if (options.Structure)
                    report.Add("STR-MALFORMED", GedcomValidationSeverity.Error,
                        lineNo, recordXref,
                        "Line does not match 'level [xref] tag [value]'");
                continue;
            }

            var level = int.Parse(match.Groups[1].Value,
                CultureInfo.InvariantCulture);
            var xref = match.Groups[2].Success ? match.Groups[2].Value : null;
            var tag = match.Groups[3].Value.ToUpperInvariant();
            var value = match.Groups[4].Success ? match.Groups[4].Value : null;

            if (options.Structure)
            {
                if (prevLevel >= 0 && level > prevLevel + 1)
                    report.Add("STR-LEVEL-JUMP", GedcomValidationSeverity.Error,
                        lineNo, recordXref,
                        $"Level jumps from {prevLevel} to {level}");
                if (raw.Length > 255)
                {
                    longLineCount++;
                    if (longLines.Count < options.MaxExamplesPerRule)
                        longLines.Add((lineNo, raw.Length, recordXref));
                }
                if (tag is "CONT" or "CONC")
                {
                    if (level == 0 || prevLevel < 0)
                        report.Add("STR-CONT-CONC", GedcomValidationSeverity.Error,
                            lineNo, recordXref,
                            $"{tag} at level {level} has no parent line");
                    if (tag == "CONC")
                    {
                        concCount++;
                        if (concLines.Count < options.MaxExamplesPerRule)
                            concLines.Add(lineNo);
                    }
                }
                if (xref is not null && !XrefRegex().IsMatch(xref))
                    report.Add("STR-XREF-FORMAT", GedcomValidationSeverity.Error,
                        lineNo, xref, $"Invalid xref format {xref}");
                if (sawTrlr)
                    report.Add("STR-AFTER-TRLR", GedcomValidationSeverity.Warning,
                        lineNo, xref, "Record after TRLR");
            }

            while (stack.Count > 0 && stack[^1].Level >= level)
                stack.RemoveAt(stack.Count - 1);
            var parentTag = stack.Count > 0 ? stack[^1].Tag : null;

            tagCounts[tag] = tagCounts.GetValueOrDefault(tag) + 1;
            tagFirstLine.TryAdd(tag, lineNo);
            if (!tagExampleLines.TryGetValue(tag, out var exLines))
                tagExampleLines[tag] = exLines = [];
            if (exLines.Count < options.MaxExamplesPerRule)
                exLines.Add(lineNo);
            if (tag.StartsWith('_'))
                report.CustomTagCounts[tag] =
                    report.CustomTagCounts.GetValueOrDefault(tag) + 1;

            if (options.Tags && !tag.StartsWith('_'))
                CheckContext(report, tag, parentTag, recordTag, lineNo, recordXref);

            if (level == 0)
            {
                records++;
                recordTag = tag;
                recordXref = xref;
                person = null;
                family = null;
                eventTag = null;
                eventIsDnaMarkers = false;
                if (tag == "HEAD") sawHead = true;
                if (tag == "TRLR") sawTrlr = true;
                if (tag == "INDI") individuals++;
                if (tag == "FAM") familyCount++;
                if (tag == "SOUR") sources++;
                if (xref is not null)
                {
                    if (definitions.TryGetValue(xref, out var first))
                    {
                        if (options.Structure)
                            report.Add("STR-DUPLICATE-XREF",
                                GedcomValidationSeverity.Error, lineNo, xref,
                                $"Xref {xref} defined again (first at line {first.Line} as {first.Tag})");
                    }
                    else
                    {
                        definitions[xref] = (tag, lineNo);
                    }
                    if (tag == "INDI" && !people.ContainsKey(xref))
                    {
                        person = new PersonInfo { Xref = xref };
                        people[xref] = person;
                    }
                    else if (tag == "INDI")
                    {
                        person = people[xref];
                    }
                    if (tag == "FAM" && !families.ContainsKey(xref))
                    {
                        family = new FamilyInfo { Xref = xref };
                        families[xref] = family;
                    }
                    else if (tag == "FAM")
                    {
                        family = families[xref];
                    }
                }
            }
            else
            {
                if (recordTag == "HEAD")
                {
                    if (tag == "GEDC" && level == 1) headHasGedc = true;
                    if (tag == "VERS" && parentTag == "GEDC") version = value?.Trim();
                    if (tag == "CHAR" && level == 1) charset = value?.Trim();
                    if (tag == "SOUR" && level == 1) source = value?.Trim();
                }

                if (level == 1)
                {
                    eventTag = tag;
                    eventIsDnaMarkers = false;
                }

                // Pointer references.
                if (value is not null
                    && GedcomTagSets.PointerTags.Contains(tag)
                    && value.Trim().StartsWith('@')
                    && !value.Trim().Contains(' '))
                {
                    var target = value.Trim();
                    // GEDCOM 7 @VOID@ is a deliberately empty pointer
                    // (person/record with no record of their own);
                    // it is never an unresolved reference.
                    if (target.Equals("@VOID@",
                            StringComparison.OrdinalIgnoreCase))
                    {
                        // skip
                    }
                    else if (options.Structure && !XrefRegex().IsMatch(target))
                        report.Add("STR-XREF-FORMAT",
                            GedcomValidationSeverity.Error, lineNo, recordXref,
                            $"Invalid pointer format on {tag}");
                    else
                        references.Add((target, lineNo, recordXref, tag));
                }

                if (person is not null && level == 1)
                {
                    switch (tag)
                    {
                        case "NAME" when person.Name is null:
                            person.Name = value?.Trim();
                            break;
                        case "FAMC" when value is not null && !IsVoid(value):
                            person.Famc.Add(value.Trim());
                            break;
                        case "FAMS" when value is not null && !IsVoid(value):
                            person.Fams.Add(value.Trim());
                            break;
                        case "_DNA" when value is not null:
                            foreach (Match g in GuidRegex().Matches(value))
                            {
                                dnaTagGuids++;
                                person.MarkerGuids.Add(
                                    g.Value.ToUpperInvariant());
                                person.OwnGuids.Add(
                                    g.Value.ToUpperInvariant());
                            }
                            break;
                    }
                }
                if (family is not null && level == 1 && value is not null)
                {
                    if (!IsVoid(value))
                    switch (tag)
                    {
                        case "HUSB": family.Husband = value.Trim(); break;
                        case "WIFE": family.Wife = value.Trim(); break;
                        case "CHIL": family.Children.Add(value.Trim()); break;
                    }
                }

                if (tag == "TYPE" && eventTag == "EVEN" && level == 2
                    && value is not null
                    && value.Trim().StartsWith("DNA Markers",
                        StringComparison.OrdinalIgnoreCase))
                {
                    eventIsDnaMarkers = true;
                    markersEvents++;
                }
                if (eventIsDnaMarkers && person is not null
                    && tag is "NOTE" or "DESC" && value is not null)
                {
                    foreach (Match g in GuidRegex().Matches(value))
                    {
                        person.MarkerGuids.Add(g.Value.ToUpperInvariant());
                        person.OwnGuids.Add(g.Value.ToUpperInvariant());
                    }
                }

                if (tag == "DATE" && value is not null)
                {
                    var parsed = GedcomDateValueParser.TryParse(value, out var date)
                        ? date : null;
                    if (parsed is null && options.Dates
                        && value.Trim().Equals("PRIVATE",
                            StringComparison.OrdinalIgnoreCase))
                        report.Add("DATE-PRIVATE",
                            GedcomValidationSeverity.Info, lineNo, recordXref,
                            $"DATE is PRIVATE placeholder under {parentTag ?? "?"}");
                    else if (parsed is null && options.Dates
                        && GedcomDateValueParser.IsExtensionDate(value))
                        report.Add("DATE-EXTENSION",
                            GedcomValidationSeverity.Info, lineNo, recordXref,
                            $"DATE uses an extension calendar under {parentTag ?? "?"}; not converted");
                    else if (parsed is null && options.Dates)
                        report.Add("DATE-UNPARSEABLE",
                            GedcomValidationSeverity.Warning, lineNo, recordXref,
                            $"DATE value not parseable under {parentTag ?? "?"}");
                    if (parsed is not null)
                    {
                        if (person is not null && parentTag == "BIRT"
                            && person.Birth is null)
                        {
                            person.Birth = parsed;
                            person.BirthLine = lineNo;
                        }
                        else if (person is not null && parentTag == "DEAT"
                                 && person.Death is null)
                        {
                            person.Death = parsed;
                            person.DeathLine = lineNo;
                        }
                        else if (family is not null && parentTag == "MARR"
                                 && family.Marriage is null)
                        {
                            family.Marriage = parsed;
                            family.MarriageLine = lineNo;
                        }
                    }
                }
            }

            stack.Add((level, tag));
            prevLevel = level;
        }

        var is70 = version is not null
            && version.StartsWith("7", StringComparison.Ordinal);

        if (options.Structure)
        {
            if (!sawHead)
                report.Add("STR-MISSING-HEAD", GedcomValidationSeverity.Error,
                    1, null, "Missing HEAD record");
            if (!sawTrlr)
                report.Add("STR-MISSING-TRLR", GedcomValidationSeverity.Error,
                    (int)Math.Min(lines, int.MaxValue), null,
                    "Missing TRLR record");
            if (!is70 && longLineCount > 0)
                report.AddCount("STR-LINE-TOO-LONG",
                    GedcomValidationSeverity.Warning, longLineCount,
                    longLines.Select(l => new GedcomValidationIssue(
                        "STR-LINE-TOO-LONG", GedcomValidationSeverity.Warning,
                        l.Line, l.Xref,
                        $"Line is {l.Length} characters (5.5.1 limit 255)"))
                        .ToArray());
            if (is70 && concCount > 0)
                report.AddCount("STR-CONC-IN-70",
                    GedcomValidationSeverity.Warning, concCount,
                    concLines.Select(l => new GedcomValidationIssue(
                        "STR-CONC-IN-70", GedcomValidationSeverity.Warning,
                        l, null, "CONC is not valid in GEDCOM 7.0")).ToArray());
        }

        if (options.Header && sawHead)
        {
            if (!headHasGedc || version is null)
                report.Add("HDR-NO-GEDC-VERS", GedcomValidationSeverity.Warning,
                    1, null, "HEAD has no GEDC/VERS; assuming 5.5.1");
            if (charset is null && !is70)
                report.Add("HDR-NO-CHAR", GedcomValidationSeverity.Warning,
                    1, null, "HEAD has no CHAR encoding");
            // SOUR is optional in GEDCOM 7.0 (minimal70.ged, the
            // smallest legal 7.0 file, has none); warn only pre-7.
            if (source is null && !is70)
                report.Add("HDR-NO-SOUR", GedcomValidationSeverity.Warning,
                    1, null, "HEAD has no SOUR");
        }

        if (options.Tags)
        {
            var valid = GedcomTagSets.ForVersion(version);
            foreach (var (tag, count) in tagCounts.OrderBy(
                         t => t.Key, StringComparer.Ordinal))
            {
                if (tag.StartsWith('_'))
                {
                    report.AddCount("TAG-CUSTOM", GedcomValidationSeverity.Info,
                        count,
                        tagExampleLines[tag].Select(l =>
                            new GedcomValidationIssue("TAG-CUSTOM",
                                GedcomValidationSeverity.Info, l, null,
                                $"Custom tag {tag} x{count}")).ToArray());
                }
                else if (!valid.Contains(tag))
                {
                    report.UnknownTagCounts[tag] = count;
                    report.AddCount("TAG-UNKNOWN",
                        GedcomValidationSeverity.Warning, count,
                        tagExampleLines[tag].Select(l =>
                            new GedcomValidationIssue("TAG-UNKNOWN",
                                GedcomValidationSeverity.Warning, l, null,
                                $"Tag {tag} is not standard GEDCOM {version ?? "5.5.1"} (x{count})")).ToArray());
                }
            }
        }

        if (options.Pointers)
            CheckPointers(report, definitions, references, people, families,
                options);

        long duplicateGroups = 0, duplicateExcess = 0;
        if (options.Duplicates)
            (duplicateGroups, duplicateExcess) = CheckDuplicates(
                report, people, options);

        if (options.Dates)
            CheckDatePlausibility(report, people, families, options);

        var markerGuids = people.Values.SelectMany(p => p.MarkerGuids).ToArray();
        report.Stats = new GedcomValidationStats(
            lines, individuals, familyCount, sources, records,
            version, charset, source, markersEvents, markerGuids.Length,
            markerGuids.Distinct(StringComparer.Ordinal).Count(),
            dnaTagGuids, duplicateGroups, duplicateExcess);
        return report;
    }

    private static void CheckContext(
        GedcomValidationReport report, string tag, string? parentTag,
        string? recordTag, int lineNo, string? recordXref)
    {
        string? expected = tag switch
        {
            "HUSB" or "WIFE" or "CHIL" => "FAM",
            "FAMC" or "FAMS" or "SEX" => "INDI",
            _ => null,
        };
        // Inside a custom (_USER, _PARTY, ...) record the grammar is
        // the extension's own; standard context rules do not apply.
        if (recordTag is not null && recordTag.StartsWith('_'))
            return;
        if (expected is not null && recordTag != expected)
            report.Add("TAG-CONTEXT", GedcomValidationSeverity.Warning,
                lineNo, recordXref,
                $"{tag} belongs in a {expected} record, found in {recordTag ?? "?"}");
        if (tag == "NAME" && recordTag is not ("INDI" or "SUBM" or "HEAD" or "REPO"))
            report.Add("TAG-CONTEXT", GedcomValidationSeverity.Warning,
                lineNo, recordXref,
                $"NAME in unexpected record {recordTag ?? "?"}");
        if (tag is "DATE" or "PLAC" && parentTag is null)
            report.Add("TAG-CONTEXT", GedcomValidationSeverity.Warning,
                lineNo, recordXref, $"{tag} with no parent event");
    }

    private static void CheckPointers(
        GedcomValidationReport report,
        Dictionary<string, (string Tag, int Line)> definitions,
        List<(string Target, int Line, string? From, string Tag)> references,
        Dictionary<string, PersonInfo> people,
        Dictionary<string, FamilyInfo> families,
        GedcomValidationOptions options)
    {
        foreach (var (target, line, from, tag) in references)
        {
            if (!definitions.ContainsKey(target))
                report.Add("PTR-UNRESOLVED", GedcomValidationSeverity.Error,
                    line, from, $"{tag} points to undefined {target}");
        }

        foreach (var family in families.Values)
        {
            foreach (var child in family.Children)
            {
                if (people.TryGetValue(child, out var kid)
                    && !kid.Famc.Contains(family.Xref))
                    report.Add("PTR-RECIPROCITY", GedcomValidationSeverity.Warning,
                        0, family.Xref,
                        $"Family lists CHIL {Label(kid, options)} but the person has no FAMC back-link");
            }
            foreach (var spouse in new[] { family.Husband, family.Wife })
            {
                if (spouse is not null
                    && people.TryGetValue(spouse, out var person)
                    && !person.Fams.Contains(family.Xref))
                    report.Add("PTR-RECIPROCITY", GedcomValidationSeverity.Warning,
                        0, family.Xref,
                        $"Family lists spouse {Label(person, options)} but the person has no FAMS back-link");
            }
        }
        foreach (var person in people.Values)
        {
            foreach (var famc in person.Famc)
            {
                if (families.TryGetValue(famc, out var family)
                    && !family.Children.Contains(person.Xref))
                    report.Add("PTR-RECIPROCITY", GedcomValidationSeverity.Warning,
                        0, person.Xref,
                        $"{Label(person, options)} has FAMC {famc} but the family has no CHIL back-link");
            }
            foreach (var fams in person.Fams)
            {
                if (families.TryGetValue(fams, out var family)
                    && family.Husband != person.Xref
                    && family.Wife != person.Xref)
                    report.Add("PTR-RECIPROCITY", GedcomValidationSeverity.Warning,
                        0, person.Xref,
                        $"{Label(person, options)} has FAMS {fams} but is not HUSB/WIFE there");
            }
        }
    }

    private static (long Groups, long Excess) CheckDuplicates(
        GedcomValidationReport report,
        Dictionary<string, PersonInfo> people,
        GedcomValidationOptions options)
    {
        var byKey = new Dictionary<string, List<PersonInfo>>(
            StringComparer.OrdinalIgnoreCase);
        foreach (var person in people.Values)
        {
            if (person.Name is null || person.Birth is null
                || person.Death is null)
                continue;
            var key = string.Join('|',
                NormalizeName(person.Name),
                person.Birth.Normalized, person.Death.Normalized);
            if (!byKey.TryGetValue(key, out var list))
                byKey[key] = list = [];
            list.Add(person);
        }
        long groups = 0, excess = 0;
        foreach (var list in byKey.Values.Where(l => l.Count > 1))
        {
            groups++;
            excess += list.Count - 1;
            report.Add("DUP-PERSON", GedcomValidationSeverity.Warning,
                0, list[0].Xref,
                $"{list.Count} people share exact name+birth+death: "
                + string.Join(", ", list.Select(p => Label(p, options))));
        }

        var guidOwners = new Dictionary<string, List<string>>(
            StringComparer.Ordinal);
        foreach (var person in people.Values)
        {
            foreach (var guid in person.OwnGuids)
            {
                if (!guidOwners.TryGetValue(guid, out var owners))
                    guidOwners[guid] = owners = [];
                owners.Add(person.Xref);
            }
        }
        foreach (var (guid, owners) in guidOwners.Where(o => o.Value.Count > 1))
        {
            var distinct = owners.Distinct(StringComparer.Ordinal).ToArray();
            if (distinct.Length == 1)
                report.Add("DUP-MARKER-GUID-SAME-PERSON",
                    GedcomValidationSeverity.Warning, 0, distinct[0],
                    $"DNA Markers GUID {guid} repeated {owners.Count} times on the same person");
            else
                report.Add("DUP-MARKER-GUID-ACROSS-PEOPLE",
                    GedcomValidationSeverity.Error, 0, distinct[0],
                    $"DNA Markers GUID {guid} on {distinct.Length} different people: {string.Join(", ", distinct)}");
        }
        return (groups, excess);
    }

    private static void CheckDatePlausibility(
        GedcomValidationReport report,
        Dictionary<string, PersonInfo> people,
        Dictionary<string, FamilyInfo> families,
        GedcomValidationOptions options)
    {
        foreach (var person in people.Values)
        {
            if (person.Birth is { IsApproximate: false } birth
                && person.Death is { IsApproximate: false } death
                && death.Latest < birth.Earliest)
                report.Add("DATE-DEATH-BEFORE-BIRTH",
                    GedcomValidationSeverity.Error, person.DeathLine,
                    person.Xref,
                    $"{Label(person, options)}: death {death.Normalized} before birth {birth.Normalized}");
        }

        foreach (var family in families.Values)
        {
            var father = Lookup(people, family.Husband);
            var mother = Lookup(people, family.Wife);

            if (family.Marriage is { IsApproximate: false } marriage)
            {
                foreach (var spouse in new[] { father, mother })
                {
                    if (spouse is null) continue;
                    if (spouse.Birth is { IsApproximate: false } sb
                        && Precise(sb) && Precise(marriage)
                        && AgeYears(sb.Earliest, marriage.Earliest) < 12)
                        report.Add("DATE-MARRIAGE-TOO-YOUNG",
                            GedcomValidationSeverity.Warning,
                            family.MarriageLine, family.Xref,
                            $"{Label(spouse, options)} married {marriage.Normalized} before age 12 (born {sb.Normalized})");
                    if (spouse.Death is { IsApproximate: false } sd
                        && marriage.Earliest > sd.Latest)
                        report.Add("DATE-MARRIAGE-AFTER-DEATH",
                            GedcomValidationSeverity.Error,
                            family.MarriageLine, family.Xref,
                            $"{Label(spouse, options)} married {marriage.Normalized} after death {sd.Normalized}");
                }
            }

            foreach (var childXref in family.Children)
            {
                if (!people.TryGetValue(childXref, out var child)
                    || child.Birth is not { IsApproximate: false } cb)
                    continue;
                if (mother?.Death is { IsApproximate: false } md
                    && cb.Earliest > md.Latest)
                    report.Add("DATE-BIRTH-AFTER-MOTHER-DEATH",
                        GedcomValidationSeverity.Error, child.BirthLine,
                        child.Xref,
                        $"{Label(child, options)} born {cb.Normalized} after mother {Label(mother, options)} died {md.Normalized}");
                if (father?.Death is { IsApproximate: false } fd
                    && Precise(cb) && Precise(fd)
                    && cb.Earliest > fd.Latest.AddMonths(9))
                    report.Add("DATE-BIRTH-AFTER-FATHER-DEATH",
                        GedcomValidationSeverity.Warning, child.BirthLine,
                        child.Xref,
                        $"{Label(child, options)} born {cb.Normalized}, more than 9 months after father {Label(father, options)} died {fd.Normalized}");
                CheckParentAge(report, father, child, cb, isMother: false, options);
                CheckParentAge(report, mother, child, cb, isMother: true, options);
            }
        }
    }

    private static void CheckParentAge(
        GedcomValidationReport report, PersonInfo? parent, PersonInfo child,
        GedcomDateValue childBirth, bool isMother,
        GedcomValidationOptions options)
    {
        if (parent?.Birth is not { IsApproximate: false } pb
            || !Precise(pb) || !Precise(childBirth))
            return;
        var age = AgeYears(pb.Earliest, childBirth.Earliest);
        if (age < 12)
            report.Add("DATE-PARENT-TOO-YOUNG",
                GedcomValidationSeverity.Warning, child.BirthLine, child.Xref,
                $"{(isMother ? "Mother" : "Father")} {Label(parent, options)} was {age} at birth of {Label(child, options)}");
        else if (isMother && age > 60)
            report.Add("DATE-MOTHER-TOO-OLD",
                GedcomValidationSeverity.Warning, child.BirthLine, child.Xref,
                $"Mother {Label(parent, options)} was {age} at birth of {Label(child, options)}");
    }

    private static PersonInfo? Lookup(
        Dictionary<string, PersonInfo> people, string? xref) =>
        xref is not null && people.TryGetValue(xref, out var person)
            ? person : null;

    private static bool Precise(GedcomDateValue date) =>
        date.Precision == GedcomDatePrecision.Day && !date.IsRange;

    private static int AgeYears(DateOnly from, DateOnly to)
    {
        var age = to.Year - from.Year;
        if (to < from.AddYears(age)) age--;
        return age;
    }

    private static bool IsVoid(string value) =>
        value.Trim().Equals("@VOID@", StringComparison.OrdinalIgnoreCase);

    private static string NormalizeName(string name) =>
        string.Join(' ', name.Replace("/", "", StringComparison.Ordinal)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private static string Label(PersonInfo person, GedcomValidationOptions options)
    {
        var living = person.Death is null
            && (person.Birth is null
                || person.Birth.Earliest.Year >= options.LivingBirthYearCutoff);
        if (options.MaskLivingNames && living)
            return $"Living ({person.Xref})";
        return person.Name is null
            ? person.Xref
            : $"{NormalizeName(person.Name)} ({person.Xref})";
    }
}
