// frex-places: separate place-management program. Shares the same
// SQLite FREX store (GENEALOGY_DB or --db, default ./data/frex.db)
// and FREX places JSONL as the main program. One standard place
// record: jurisdiction chain + separate address (private for living
// people by default) + container parent (cemetery>section>lot>plot).
//
//   frex-places [--db path] list|search <q>|show <guid>|open <guid>
//   frex-places add <name> <kind> [--county --state --country
//       --parent guid --street --unit --postal --original --privacy
//       --media kind:uri --source]
//   frex-places standardize <typed> | validate
//   frex-places export [--local] [--private-addresses] [file]
//   frex-places import <file.jsonl> [--approve guid,...]  (preview first)
//   frex-places import-geonames <file.tsv> | import-gnis <file>
using System.Text.Json;
using Genealogy.Graph.Persistence;
using Genealogy.Graph.Places;

var argv = args.ToList();
string Opt(string name, string? fallback = null)
{
    var i = argv.IndexOf(name);
    if (i < 0 || i + 1 >= argv.Count) return fallback ?? "";
    var v = argv[i + 1]; argv.RemoveRange(i, 2); return v;
}
bool Flag(string name)
{
    var i = argv.IndexOf(name);
    if (i < 0) return false;
    argv.RemoveAt(i); return true;
}

var dbPath = Opt("--db",
    Environment.GetEnvironmentVariable("GENEALOGY_DB") ?? "./data/frex.db");
var json = Flag("--json");
var demoFlag = Flag("--demo");
if (argv.Count == 0) { Usage(); return 2; }
var command = argv[0]; argv.RemoveAt(0);

using var store = FrexStore.Open(dbPath);
var loadedRevision = store.PlacesRevision;
var db = store.LoadPlaces();
var demo = demoFlag;
if (demo) db = PlaceDemo.Build(); // synthetic, never saved

void Save()
{
    if (demo) return;
    try { store.SavePlaces(db, loadedRevision); loadedRevision = store.PlacesRevision; }
    catch (InvalidOperationException ex)
    { Console.Error.WriteLine(ex.Message); Environment.Exit(3); }
}
void PrintPlace(Place p)
{
    if (json)
    {
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            guid = p.Guid, name = p.Name, kind = p.Kind.ToString(),
            layer = p.Layer.ToString(), formatted = db.FormatFull(p.Guid),
            parentPlaceGuid = p.ParentPlaceGuid,
            address = p.Address?.Display(), // private masked
            originalWording = p.OriginalWording,
            privacy = p.Privacy.ToString(),
            children = db.Children(p.Guid).Select(c => c.Guid),
            media = p.Media.Select(m => $"{m.Kind}:{m.Uri}"),
        }));
        return;
    }
    Console.WriteLine($"{p.Guid}  {db.FormatFull(p.Guid)}  [{p.Kind}/{p.Layer}]");
    if (p.Address?.Display() is { } addr) Console.WriteLine($"    address: {addr}");
    else if (p.Address is not null) Console.WriteLine("    address: (private, masked)");
    if (p.OriginalWording is not null) Console.WriteLine($"    original: {p.OriginalWording}");
    foreach (var m in p.Media) Console.WriteLine($"    {m.Kind}: {m.Uri} {m.Title}");
}

switch (command)
{
    case "list":
        foreach (var p in db.All.OrderBy(p => db.FormatFull(p.Guid))) PrintPlace(p);
        Console.WriteLine($"{db.Count} places ({db.LocalCount} local), store {store.Path}");
        return 0;
    case "search":
        foreach (var p in db.Search(string.Join(' ', argv))) PrintPlace(p);
        return 0;
    case "show":
    case "open":
    {
        if (!Guid.TryParse(argv.FirstOrDefault(), out var guid)
            || db.Open(guid) is not { } view)
        { Console.Error.WriteLine("place GUID not found"); return 1; }
        PrintPlace(view.Place);
        if (view.Path.Count > 0)
            Console.WriteLine("  path: " + string.Join(" > ",
                view.Path.Select(p => p.Name).Append(view.Place.Name)));
        foreach (var child in view.Children)
        { Console.Write("  contains: "); PrintPlace(child); }
        Console.WriteLine($"  {view.Descendants.Count} descendant(s), {view.Media.Count} media");
        return 0;
    }
    case "add":
    {
        if (argv.Count < 2) { Usage(); return 2; }
        var name = argv[0];
        if (!Enum.TryParse<PlaceKind>(argv[1], true, out var kind))
        { Console.Error.WriteLine($"unknown kind; one of {string.Join(", ", Enum.GetNames<PlaceKind>())}"); return 2; }
        var street = Opt("--street"); var unit = Opt("--unit");
        var postal = Opt("--postal"); var original = Opt("--original");
        var privacy = Enum.TryParse<PlacePrivacy>(Opt("--privacy", "Public"), true, out var pv)
            ? pv : PlacePrivacy.Public;
        var addressPublic = Flag("--address-public");
        PlaceAddress? address = street.Length + unit.Length + postal.Length > 0
            ? new PlaceAddress(
                street.Length > 0 ? street : null, unit.Length > 0 ? unit : null,
                postal.Length > 0 ? postal : null,
                original.Length > 0 ? original : null,
                // Address private by default; --address-public releases.
                addressPublic ? PlacePrivacy.Public
                    : privacy == PlacePrivacy.Public
                        ? PlacePrivacy.LivingPrivate : privacy)
            : null;
        var media = new List<PlaceMediaRef>();
        var mediaArg = Opt("--media");
        if (mediaArg.Length > 0)
        {
            var split = mediaArg.Split(':', 2);
            media.Add(new PlaceMediaRef(
                split.Length == 2 && Enum.TryParse<PlaceMediaKind>(split[0], true, out var mk)
                    ? mk : PlaceMediaKind.Other,
                split.Length == 2 ? split[1] : mediaArg));
        }
        var place = db.AddLocal(name, kind,
            NullIfEmpty(Opt("--county")), NullIfEmpty(Opt("--state")),
            NullIfEmpty(Opt("--country")),
            source: NullIfEmpty(Opt("--source")),
            parentPlaceGuid: Guid.TryParse(Opt("--parent"), out var parent) ? parent : null,
            address: address,
            originalWording: original.Length > 0 ? original : null,
            privacy: privacy, media: media);
        Save(); PrintPlace(place);
        return 0;
    }
    case "standardize":
    {
        var hit = db.Standardize(string.Join(' ', argv));
        Console.WriteLine(hit is null ? "unresolved (kept as string, no GUID guessed)"
            : $"{hit.Value.Standardized}  [{hit.Value.Place.Guid}]");
        return hit is null ? 1 : 0;
    }
    case "validate":
    {
        var issues = db.ValidateContainers();
        foreach (var issue in issues) Console.WriteLine(issue);
        Console.WriteLine(issues.Count == 0
            ? "containers valid" : $"{issues.Count} container issue(s)");
        return issues.Count == 0 ? 0 : 1;
    }
    case "export":
    {
        var local = Flag("--local");
        var priv = Flag("--private-addresses");
        var text = FrexPlaces.ExportJsonl(db,
            local ? FrexPlaceScope.LocalOnly : FrexPlaceScope.Full,
            "frex-places", includePrivateAddresses: priv);
        if (argv.FirstOrDefault() is { } file) File.WriteAllText(file, text);
        else Console.Write(text);
        return 0;
    }
    case "import":
    {
        if (argv.FirstOrDefault() is not { } file) { Usage(); return 2; }
        var approve = Opt("--approve").Split(',',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(g => Guid.TryParse(g, out var parsed) ? parsed : Guid.Empty)
            .Where(g => g != Guid.Empty).ToHashSet();
        var preview = FrexPlaces.PreviewImport(db, File.ReadAllText(file));
        foreach (var item in preview.Items)
            Console.WriteLine($"{item.Action} {item.Guid} {item.Name} — {item.Detail}");
        var report = FrexPlaces.ApplyImport(db, preview, approve);
        Save();
        Console.WriteLine($"added {report.Added}, updated {report.Updated}, "
            + $"tombstoned {report.Tombstoned}, conflicts held {report.ConflictsHeld}, "
            + $"skipped {report.Skipped}");
        return 0;
    }
    case "import-geonames":
    case "import-gnis":
    {
        if (argv.FirstOrDefault() is not { } file) { Usage(); return 2; }
        using var reader = new StreamReader(file);
        var rows = command == "import-geonames"
            ? PlaceImporters.ParseGeoNames(reader) : PlaceImporters.ParseGnis(reader);
        var report = db.ImportReference(command, rows);
        Save();
        Console.WriteLine($"added {report.Added}, updated {report.Updated}, "
            + $"skipped {report.Skipped}, local preserved {report.LocalPreserved}");
        foreach (var w in report.Warnings) Console.WriteLine("  " + w);
        return 0;
    }
    case "dedupe":
    {
        foreach (var c in PlaceBulk.DedupeCandidates(db))
            Console.WriteLine($"{c.Score}  {c.A.Guid} {db.FormatFull(c.A.Guid)}"
                + $"  <->  {c.B.Guid} {db.FormatFull(c.B.Guid)}"
                + $"  [{string.Join("; ", c.Reasons)}]");
        Console.WriteLine("preview only — merge <survivor> <loser> to apply one");
        return 0;
    }
    case "merge":
    {
        if (argv.Count < 2 || !Guid.TryParse(argv[0], out var survivor)
            || !Guid.TryParse(argv[1], out var loser))
        { Usage(); return 2; }
        var preview = PlaceBulk.PreviewMerge(db, survivor, loser);
        if (preview is null) { Console.Error.WriteLine("merge preview failed"); return 1; }
        Console.WriteLine($"keep {preview.SurvivorName}, fold {preview.LoserName}: "
            + $"{preview.ChildrenReparented} children reparented, "
            + $"{preview.NamesKept} names, {preview.RefsKept} refs kept");
        foreach (var w in preview.Warnings) Console.WriteLine("  WARNING " + w);
        if (!Flag("--yes")) { Console.WriteLine("preview only; add --yes to apply"); return 0; }
        if (!PlaceBulk.ApplyMerge(db, survivor, loser))
        { Console.Error.WriteLine("merge refused"); return 1; }
        Save(); Console.WriteLine("merged; loser tombstoned as duplicate");
        return 0;
    }
    case "batch-standardize":
    {
        var lines = argv.FirstOrDefault() is { } file
            ? File.ReadAllLines(file) : ReadStdinLines();
        foreach (var item in PlaceBulk.BatchStandardize(db, lines.Where(l => l.Trim().Length > 0)))
            Console.WriteLine(item.Resolved
                ? $"{item.Typed}\t=>\t{item.Standardized}\t{item.Guid}"
                : $"{item.Typed}\t=>\tUNRESOLVED");
        return 0;
    }
    case "tree":
    {
        Guid? rootGuid = Guid.TryParse(argv.FirstOrDefault(), out var rg) ? rg : null;
        foreach (var row in PlaceBulk.ContainerTree(db, rootGuid))
            Console.WriteLine($"{new string(' ', row.Depth * 2)}"
                + $"{(row.ChildCount > 0 ? "▸" : "·")} {row.Place.Name} "
                + $"[{row.Place.Kind}] {row.Place.Guid}");
        return 0;
    }
    case "page":
    {
        var skip = int.TryParse(Opt("--skip", "0"), out var sk) ? sk : 0;
        var take = int.TryParse(Opt("--take", "100"), out var tk) ? tk : 100;
        var page = PlaceBulk.SearchPaged(db, string.Join(' ', argv), skip, take);
        foreach (var place in page.Items) PrintPlace(place);
        Console.WriteLine($"-- {page.Skip + page.Items.Count}/{page.Total}"
            + (page.HasMore ? $" next: --skip {page.Skip + page.Items.Count}" : ""));
        return 0;
    }
    case "geocode-preview":
    case "geocode-apply":
    {
        // Offline providers only: user-supplied GeoNames TSV / GNIS
        // file, or the local reference base. No network, no address
        // ever leaves the machine.
        var includeExisting = Flag("--include-existing");
        IGeocodeProvider provider;
        var file = argv.FirstOrDefault();
        if (file is null) provider = new ReferenceBaseGeocodeProvider(db);
        else if (file.EndsWith(".tsv", StringComparison.OrdinalIgnoreCase)
                 || Flag("--geonames"))
            provider = new GeoNamesGeocodeProvider(new StreamReader(file));
        else provider = new GnisGeocodeProvider(new StreamReader(file));
        var preview = Geocoding.Preview(db, provider, includeExisting);
        foreach (var c in preview.Candidates)
            Console.WriteLine($"{c.Score} {c.PlaceGuid} {c.PlaceName} -> "
                + $"{c.Latitude:F5},{c.Longitude:F5} [{c.Precision}] "
                + $"{string.Join("; ", c.Reasons)}"
                + (c.WouldOverwrite
                    ? $" OVERWRITE current {c.CurrentLatitude:F5},{c.CurrentLongitude:F5}" : "")
                + (c.PrivatePlace ? " PRIVATE (address not used/sent)" : ""));
        Console.WriteLine($"{preview.Candidates.Count} candidate(s), "
            + $"{preview.Overwrites} overwrite(s); provider {provider.Name}");
        if (command == "geocode-preview")
        { Console.WriteLine("preview only; geocode-apply --approve guid,... [--approve-overwrite guid,...]"); return 0; }
        static HashSet<Guid> GuidSet(string raw) => raw.Split(',',
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(g => Guid.TryParse(g, out var parsed) ? parsed : Guid.Empty)
            .Where(g => g != Guid.Empty).ToHashSet();
        var report = Geocoding.Apply(db, preview,
            GuidSet(Opt("--approve")), GuidSet(Opt("--approve-overwrite")),
            "frex-places");
        Save();
        Console.WriteLine($"applied {report.Applied}, held overwrite "
            + $"{report.HeldOverwrite}, held unapproved {report.HeldUnapproved}");
        return 0;
    }
    case "gedcom-places":
    {
        if (argv.FirstOrDefault() is not { } file) { Usage(); return 2; }
        foreach (var (plac, count) in GedcomPlaceEditor.DistinctPlaces(File.ReadLines(file)))
        {
            var hit = db.Standardize(plac);
            Console.WriteLine($"{count,5}  {plac}"
                + (hit is null ? "  [unresolved]"
                    : $"  =>  {db.FormatFull(hit.Value.Place.Guid)} [{hit.Value.Place.Guid}]"));
        }
        return 0;
    }
    case "gedcom-edit":
    {
        // Edit once in FREX, write back everywhere. Preview diff by
        // default; --yes applies to a NEW file, original backed up.
        if (argv.Count < 2) { Usage(); return 2; }
        var input = argv[0]; var output = argv[1];
        var release = Flag("--release-private-address");
        var (edits, unresolved) = GedcomPlaceEditor.EditsFromDatabase(
            db, File.ReadLines(input), release);
        // Manual overrides: --map "Old PLAC=New PLAC" (repeatable-ish, comma-free)
        var mapArg = Opt("--map");
        if (mapArg.Contains('='))
        {
            var split = mapArg.Split('=', 2);
            edits = edits.Where(e => !e.OldPlac.Equals(split[0],
                    StringComparison.OrdinalIgnoreCase))
                .Append(new GedcomPlaceEdit(split[0], split[1])).ToList();
            unresolved = unresolved.Where(u => !u.Equals(split[0],
                StringComparison.OrdinalIgnoreCase)).ToList();
        }
        var preview = GedcomPlaceEditor.Preview(
            File.ReadAllLines(input), edits, db);
        Console.WriteLine(preview.DiffText());
        Console.WriteLine($"-- {preview.Occurrences} occurrence(s), "
            + $"{edits.Count} place(s) edited once");
        foreach (var u in unresolved)
            Console.WriteLine($"UNRESOLVED (unchanged, no GUID guessed): {u}");
        foreach (var loss in preview.LossReport)
            Console.WriteLine($"LOSS: {loss}");
        if (!Flag("--yes"))
        { Console.WriteLine("preview only; add --yes to write new file + backup original"); return 0; }
        var report = GedcomPlaceEditor.ApplyFile(input, output, edits, db);
        Console.WriteLine($"wrote {report.OutputPath}, backup {report.BackupPath}, "
            + $"{report.OccurrencesChanged} occurrence(s) changed");
        return 0;
    }
    case "investigate":
    {
        // Guidance warnings for one place/event pairing.
        if (!Guid.TryParse(argv.FirstOrDefault(), out var guid)
            || db.ByGuid(guid) is not { } place)
        { Console.Error.WriteLine("place GUID not found"); return 1; }
        var use = new EventPlaceUse("investigate", "", "event",
            Year: int.TryParse(Opt("--year"), out var yr) ? yr : null,
            PlaceGuid: guid,
            TypedPlace: NullIfEmpty(Opt("--typed")),
            Latitude: double.TryParse(Opt("--lat"), out var la) ? la : null,
            Longitude: double.TryParse(Opt("--lon"), out var lo) ? lo : null);
        var warnings = PlacePropagation.Investigate(db, use, place);
        foreach (var w in warnings)
            Console.WriteLine($"[{w.Severity}] {w.Code}: {w.Message}\n    -> {w.Guidance}");
        Console.WriteLine(warnings.Count == 0
            ? "no investigation warnings" : $"{warnings.Count} warning(s)");
        return 0;
    }
    case "event-edit":
    {
        // frex-places event-edit <uses.json> <sourceUseId> <newPlaceGuid>
        //   [--apply all|none|id,id,...] [--out updated-uses.json]
        // Preview by default: every matching event + near variants,
        // warnings per item. Apply only with --apply.
        if (argv.Count < 3
            || !Guid.TryParse(argv[2], out var newGuid)
            || db.ByGuid(newGuid) is not { } corrected)
        { Usage(); return 2; }
        var uses = JsonSerializer.Deserialize<List<EventPlaceUse>>(
            File.ReadAllText(argv[0]),
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? [];
        PropagationPreview preview;
        try { preview = PlacePropagation.Preview(db, uses, argv[1], corrected); }
        catch (ArgumentException ex) { Console.Error.WriteLine(ex.Message); return 1; }
        foreach (var item in preview.Items)
        {
            Console.WriteLine($"{(item.DefaultSelected ? "[x]" : "[ ]")} "
                + $"{item.Use.Id} {item.Use.PersonName ?? item.Use.PersonId} "
                + $"{item.Use.Role} {item.Use.Year} [{item.Match}] {item.MatchReason}");
            Console.WriteLine($"    - {item.Before}\n    + {item.After}");
            foreach (var w in item.Warnings)
                Console.WriteLine($"    [{w.Severity}] {w.Code}: {w.Message}\n        -> {w.Guidance}");
        }
        Console.WriteLine($"-- {preview.ExactCount} exact match(es), "
            + $"{preview.VariantCount} near variant(s) to investigate, "
            + $"{preview.WarningCount} warning(s)");
        var applyArg = Opt("--apply");
        if (applyArg.Length == 0)
        {
            Console.WriteLine("preview only; --apply all (exact only) | none | id,id,...");
            return 0;
        }
        var selection = applyArg.Equals("all", StringComparison.OrdinalIgnoreCase)
            ? PropagationSelection.All
            : applyArg.Equals("none", StringComparison.OrdinalIgnoreCase)
                ? PropagationSelection.None : PropagationSelection.PerItem;
        var ids = selection == PropagationSelection.PerItem
            ? applyArg.Split(',', StringSplitOptions.TrimEntries
                | StringSplitOptions.RemoveEmptyEntries) : null;
        var report = PlacePropagation.Apply(db, uses, preview, selection, ids);
        Save();
        var outFile = Opt("--out", argv[0] + ".updated.json");
        File.WriteAllText(outFile, JsonSerializer.Serialize(
            report.UpdatedUses, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(report.Summary);
        Console.WriteLine($"updated uses -> {outFile}");
        return 0;
    }
    default:
        Usage(); return 2;
}

static string? NullIfEmpty(string s) => s.Length == 0 ? null : s;
static IEnumerable<string> ReadStdinLines()
{
    string? line;
    while ((line = Console.ReadLine()) is not null) yield return line;
}
static void Usage() => Console.Error.WriteLine(
    "frex-places [--db path] [--json] list|search|show|open|add|"
    + "standardize|validate|export|import|import-geonames|import-gnis|dedupe|merge|batch-standardize|tree|page|geocode-preview|geocode-apply|gedcom-places|gedcom-edit|investigate|event-edit");
