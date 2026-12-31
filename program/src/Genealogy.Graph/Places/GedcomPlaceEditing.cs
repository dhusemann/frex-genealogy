// GEDCOM + FREX location editing (2026-12-31): edit a place ONCE
// in the FREX place manager (GUID record), write back to every
// GEDCOM occurrence: PLAC (standard chain), ADDR (structured
// address, sibling of PLAC under the event), MAP/LATI/LONG under
// PLAC. Preview diff first, loss report for everything GEDCOM
// cannot carry (container hierarchy, original wording, media,
// assertions, privacy), original backed up and never overwritten.
using System.Globalization;
using System.Text.RegularExpressions;

namespace Genealogy.Graph.Places;

public sealed record GedcomPlaceOccurrence(
    int LineNumber, int Level, string Plac, string? Addr, string? Lati, string? Long);

public sealed record GedcomPlaceEdit(
    string OldPlac, string NewPlac, Guid? PlaceGuid = null,
    PlaceAddress? Address = null, double? Latitude = null,
    double? Longitude = null, bool ReleasePrivateAddress = false);

public sealed record GedcomPlaceDiffItem(
    int LineNumber, string Before, string After, IReadOnlyList<string> Loss);

public sealed record GedcomPlaceEditPreview(
    IReadOnlyList<GedcomPlaceDiffItem> Items,
    IReadOnlyList<string> LossReport, int Occurrences)
{
    public string DiffText() => string.Join('\n', Items.Select(i =>
        $"line {i.LineNumber}:\n- {i.Before}\n+ {i.After}"
        + (i.Loss.Count > 0 ? $"\n  loss: {string.Join("; ", i.Loss)}" : "")));
}

public sealed record GedcomPlaceEditReport(
    string OutputPath, string BackupPath, int OccurrencesChanged,
    IReadOnlyList<string> LossReport);

public static partial class GedcomPlaceEditor
{
    [GeneratedRegex(@"^(\d{1,2}) (?:@[^ ]+@ )?([A-Za-z0-9_]+)(?: (.*))?$")]
    private static partial Regex LineRegex();

    private sealed record Line(int Number, int Level, string Tag, string Value, string Raw);

    private static List<Line> Parse(IReadOnlyList<string> raw)
    {
        var lines = new List<Line>();
        for (var i = 0; i < raw.Count; i++)
        {
            var m = LineRegex().Match(raw[i].TrimEnd());
            lines.Add(m.Success
                ? new Line(i + 1, int.Parse(m.Groups[1].Value), m.Groups[2].Value,
                    m.Groups[3].Value, raw[i])
                : new Line(i + 1, -1, "", "", raw[i]));
        }
        return lines;
    }

    /// <summary>Distinct PLAC values with counts — edit once, apply everywhere.</summary>
    public static IReadOnlyList<(string Plac, int Count)> DistinctPlaces(
        IEnumerable<string> gedcomLines)
        => Parse(gedcomLines.ToList())
            .Where(l => l.Tag == "PLAC" && l.Value.Length > 0)
            .GroupBy(l => l.Value, StringComparer.OrdinalIgnoreCase)
            .Select(g => (g.First().Value, g.Count()))
            .OrderByDescending(x => x.Item2).ThenBy(x => x.Item1).ToList();

    public static IReadOnlyList<GedcomPlaceOccurrence> Occurrences(
        IEnumerable<string> gedcomLines)
    {
        var lines = Parse(gedcomLines.ToList());
        var result = new List<GedcomPlaceOccurrence>();
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].Tag != "PLAC") continue;
            string? addr = null, lati = null, lon = null;
            for (var j = i + 1; j < lines.Count && lines[j].Level > lines[i].Level; j++)
            {
                if (lines[j].Tag == "LATI") lati = lines[j].Value;
                if (lines[j].Tag == "LONG") lon = lines[j].Value;
            }
            // ADDR sibling under same event.
            for (var j = i + 1; j < lines.Count && lines[j].Level >= lines[i].Level; j++)
            {
                if (lines[j].Level == lines[i].Level && lines[j].Tag == "ADDR")
                { addr = lines[j].Value; break; }
                if (lines[j].Level == lines[i].Level && lines[j].Tag != "PLAC") break;
            }
            result.Add(new GedcomPlaceOccurrence(
                lines[i].Number, lines[i].Level, lines[i].Value, addr, lati, lon));
        }
        return result;
    }

    /// <summary>Build edits from the FREX database: each distinct GEDCOM
    /// PLAC standardized once to its place GUID; unresolved reported
    /// in loss, never guessed.</summary>
    public static (IReadOnlyList<GedcomPlaceEdit> Edits, IReadOnlyList<string> Unresolved)
        EditsFromDatabase(PlaceDatabase db, IEnumerable<string> gedcomLines,
            bool releasePrivateAddress = false)
    {
        var edits = new List<GedcomPlaceEdit>();
        var unresolved = new List<string>();
        foreach (var (plac, _) in DistinctPlaces(gedcomLines))
        {
            var hit = db.Standardize(plac);
            if (hit is null) { unresolved.Add(plac); continue; }
            var place = hit.Value.Place;
            var (lat, lon) = place.DisplayCoordinates(releasePrivateAddress);
            edits.Add(new GedcomPlaceEdit(plac, db.FormatFull(place.Guid),
                place.Guid, place.Address, lat, lon, releasePrivateAddress));
        }
        return (edits, unresolved);
    }

    private static List<string> LossFor(GedcomPlaceEdit edit, PlaceDatabase? db)
    {
        var loss = new List<string>();
        if (edit.NewPlac.Contains('>'))
            loss.Add("container hierarchy flattened into PLAC string (FREX GUID keeps tree)");
        if (edit.Address is { IsPrivate: true } && !edit.ReleasePrivateAddress)
            loss.Add("private address withheld from GEDCOM ADDR (privacy)");
        if (edit.PlaceGuid is { } guid && db?.ByGuid(guid) is { } place)
        {
            if (place.OriginalWording is not null)
                loss.Add("original wording not carried in GEDCOM PLAC");
            if (place.Media.Count > 0)
                loss.Add($"{place.Media.Count} media/survey ref(s) not carried");
            if (place.Coordinates.Count > 1)
                loss.Add($"{place.Coordinates.Count} coordinate assertions reduced to one MAP");
            if (place.Names.Count > 0)
                loss.Add("historical/alternate names not carried");
            if (place.Refs.Count > 0)
                loss.Add("upstream ids (GeoNames/GNIS/etc.) not carried");
        }
        return loss;
    }

    private static string AddrLines(GedcomPlaceEdit edit, int level, string plac)
    {
        var a = edit.Address;
        if (a is null || (a.IsPrivate && !edit.ReleasePrivateAddress)) return "";
        var parts = plac.Split(',', StringSplitOptions.TrimEntries);
        var lines = new List<string> { $"{level} ADDR" };
        if (a.Street is not null) lines.Add($"{level + 1} ADR1 {a.Street}");
        if (a.Unit is not null) lines.Add($"{level + 1} ADR2 {a.Unit}");
        if (parts.Length > 0) lines.Add($"{level + 1} CITY {parts[0]}");
        if (parts.Length >= 3) lines.Add($"{level + 1} STAE {parts[^2]}");
        if (a.PostalCode is not null) lines.Add($"{level + 1} POST {a.PostalCode}");
        if (parts.Length >= 2) lines.Add($"{level + 1} CTRY {parts[^1]}");
        return lines.Count > 1 ? string.Join('\n', lines) : "";
    }

    private static string MapLines(GedcomPlaceEdit edit, int level)
    {
        if (edit.Latitude is not { } lat || edit.Longitude is not { } lon) return "";
        var lati = (lat >= 0 ? "N" : "S")
            + Math.Abs(lat).ToString("F6", CultureInfo.InvariantCulture);
        var lonText = (lon >= 0 ? "E" : "W")
            + Math.Abs(lon).ToString("F6", CultureInfo.InvariantCulture);
        return $"{level + 1} MAP\n{level + 2} LATI {lati}\n{level + 2} LONG {lonText}";
    }

    /// <summary>Preview diff; writes nothing.</summary>
    public static GedcomPlaceEditPreview Preview(
        IReadOnlyList<string> gedcomLines,
        IReadOnlyList<GedcomPlaceEdit> edits, PlaceDatabase? db = null)
    {
        var byOld = edits.GroupBy(e => e.OldPlac, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var items = new List<GedcomPlaceDiffItem>();
        var lossAll = new SortedSet<string>();
        foreach (var occ in Occurrences(gedcomLines))
        {
            if (!byOld.TryGetValue(occ.Plac, out var edit)) continue;
            var after = new List<string> { $"{occ.Level} PLAC {edit.NewPlac}" };
            var map = MapLines(edit, occ.Level);
            if (map.Length > 0) after.Add(map);
            var addr = AddrLines(edit, occ.Level, edit.NewPlac);
            if (addr.Length > 0) after.Add(addr);
            var loss = LossFor(edit, db);
            foreach (var l in loss) lossAll.Add(l);
            items.Add(new GedcomPlaceDiffItem(occ.LineNumber,
                $"{occ.Level} PLAC {occ.Plac}"
                    + (occ.Lati is not null ? $" [MAP {occ.Lati} {occ.Long}]" : "")
                    + (occ.Addr is not null ? $" [ADDR {occ.Addr}]" : ""),
                string.Join('\n', after), loss));
        }
        return new GedcomPlaceEditPreview(items, lossAll.ToList(), items.Count);
    }

    /// <summary>Apply edits to a NEW output file; original backed up
    /// (timestamped copy) and never overwritten. Existing MAP subtree
    /// under PLAC and sibling ADDR subtree are replaced, not duplicated.</summary>
    public static GedcomPlaceEditReport ApplyFile(
        string inputPath, string outputPath,
        IReadOnlyList<GedcomPlaceEdit> edits, PlaceDatabase? db = null)
    {
        if (string.Equals(Path.GetFullPath(inputPath), Path.GetFullPath(outputPath),
                StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException(
                "Output must be a new file; the original GEDCOM is never overwritten.");
        var raw = File.ReadAllLines(inputPath).ToList();
        var preview = Preview(raw, edits, db);
        var byOld = edits.GroupBy(e => e.OldPlac, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var lines = Parse(raw);
        var output = new List<string>();
        var changed = 0;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (line.Tag != "PLAC" || !byOld.TryGetValue(line.Value, out var edit))
            { output.Add(line.Raw); continue; }
            changed++;
            output.Add($"{line.Level} PLAC {edit.NewPlac}");
            var map = MapLines(edit, line.Level);
            if (map.Length > 0) output.AddRange(map.Split('\n'));
            // Skip old PLAC subtree (MAP etc.), replaced above.
            var j = i + 1;
            while (j < lines.Count && lines[j].Level > line.Level) j++;
            // Replace sibling ADDR subtree if present next.
            var addr = AddrLines(edit, line.Level, edit.NewPlac);
            if (j < lines.Count && lines[j].Level == line.Level && lines[j].Tag == "ADDR")
            {
                j++;
                while (j < lines.Count && lines[j].Level > line.Level) j++;
            }
            if (addr.Length > 0) output.AddRange(addr.Split('\n'));
            i = j - 1;
        }
        var backup = Path.Combine(
            Path.GetDirectoryName(Path.GetFullPath(inputPath))!,
            Path.GetFileNameWithoutExtension(inputPath)
                + $".backup-{DateTime.UtcNow:yyyyMMdd-HHmmss}"
                + Path.GetExtension(inputPath));
        File.Copy(inputPath, backup, overwrite: false);
        Directory.CreateDirectory(
            Path.GetDirectoryName(Path.GetFullPath(outputPath))!);
        File.WriteAllLines(outputPath, output);
        return new GedcomPlaceEditReport(outputPath, backup, changed,
            preview.LossReport);
    }
}
