using Genealogy.Dna.Frex;
using Genealogy.Dna.Gedmatch;
using Genealogy.Dna.KitManagement;
using Genealogy.Dna.MultiKit;
using Genealogy.Dna.TreeBuilder;
using Genealogy.Gedcom.Parsing;
using Genealogy.Graph.Cypher;
using Genealogy.Graph.Importers;
using Genealogy.Graph.Importers.Vendor;
using Genealogy.Graph.Display;
using Genealogy.Graph.Edges;

namespace Genealogy.Api;

/// <summary>
/// Synthetic demo data ONLY — invented people/kits so the web UI shows
/// immediately. No real people. Tree shows biological vs adoptive/legal
/// links and a multiple birth with unknown zygosity (always called out).
/// Placements/clusters come from the real blind DNA-to-tree engine run on
/// SyntheticSample; approve/reject uses the real ProposalReview gate.
/// </summary>
public sealed class DemoStore
{
    // Extra synthetic kits: Home Person also on MyHeritage + GEDmatch,
    // Synthetic A1 also on MyHeritage. Explicitly confirmed links;
    // GUIDs retained, observations grouped by person in the build.
    public static readonly Guid HomeMyHeritage = Guid.Parse("00000000-0000-4000-8000-000000000101");
    public static readonly Guid HomeGedmatch = Guid.Parse("00000000-0000-4000-8000-000000000102");
    public static readonly Guid MatchA1MyHeritage = Guid.Parse("00000000-0000-4000-8000-0000000001a1");
    public static readonly Guid AdaAncestry = Guid.Parse("00000000-0000-4000-8000-0000000002a1");
    public static readonly Guid AdaFtdna = Guid.Parse("00000000-0000-4000-8000-0000000002a2");
    public static readonly Guid TwinOneAncestry = Guid.Parse("00000000-0000-4000-8000-0000000002b1");

    public DnaObservationSet Observations { get; }
    public KitManager KitManager { get; } = new();

    /// <summary>Kit-management import dialog staging (preview/confirm/cancel).</summary>
    public KitImportService KitImport { get; }

    /// <summary>Ancestry multi-kit batch import (per-kit CSV/TSV,
    /// preview/confirm/cancel, dedupe re-import, blind feed).</summary>
    public AncestryMultiKitImportService Ancestry { get; }

    /// <summary>Manual person entry + kit-access records.</summary>
    public ManualPersonEntryService ManualEntry { get; }
    public GedcomImportService GedcomImport { get; } = new();
    public VendorImportService VendorImport { get; } = new();

    /// <summary>GEDmatch segment observations (export files only).</summary>
    public GedmatchSegmentStore Gedmatch { get; } = SeedGedmatch();

    private static GedmatchSegmentStore SeedGedmatch()
    {
        // Synthetic fictional GEDmatch-format exports, parsed through the
        // real importer so the chromosome browser shows immediately.
        var store = new GedmatchSegmentStore();
        var consent = DnaConsentScope.PlacementWork
                      | DnaConsentScope.SegmentExchange;
        var oneToOne = "Chr,Start Location,End Location,Centimorgans (cM),SNPs\n"
            + "1,10000000,45000000,38.2,8200\n"
            + "3,5000000,28000000,24.6,5100\n"
            + "7,60000000,95000000,31.4,6900\n"
            + "12,20000000,41000000,19.8,4300\n";
        var p1 = GedmatchImporter.Preview(
            System.Text.Encoding.UTF8.GetBytes(oneToOne),
            "synthetic-one-to-one.csv", "AA0000001",
            consent: consent);
        // Row kit column absent in one-to-one: re-stage with pair via
        // segment-search shape instead for the demo pair.
        var search = "Kit1,Kit2,Chr,Start,End,cM,SNPs\n"
            + "AA0000001,BB0000002,1,10000000,45000000,38.2,8200\n"
            + "AA0000001,BB0000002,3,5000000,28000000,24.6,5100\n"
            + "AA0000001,BB0000002,7,60000000,95000000,31.4,6900\n"
            + "AA0000001,CC0000003,1,15000000,42000000,29.1,6100\n"
            + "BB0000002,CC0000003,1,18000000,40000000,22.7,4800\n"
            + "AA0000001,CC0000003,12,20000000,41000000,19.8,4300\n";
        var p2 = GedmatchImporter.Preview(
            System.Text.Encoding.UTF8.GetBytes(search),
            "synthetic-segment-search.csv", consent: consent);
        store.Stage(p2);
        store.Confirm(p2.PreviewId);
        _ = p1; // parsed for shape coverage; pair rows above are the demo
        return store;
    }

    public object GedmatchDto(string? kitA, string? kitB)
    {
        var segs = kitA is { Length: > 0 } && kitB is { Length: > 0 }
            ? Gedmatch.SegmentsForPair(kitA, kitB)
            : Gedmatch.Segments;
        return new
        {
            note = "GEDmatch export observations only — no scraping, no "
                   + "unofficial API, never raw genotype data. Synthetic "
                   + "demo segments until you import your own exports.",
            kits = Gedmatch.KitNumbers,
            segmentCount = Gedmatch.Segments.Count,
            matchCount = Gedmatch.Matches.Count,
            triangulationGroups = Gedmatch.Segments
                .Select(s => s.TriangulationGroupId)
                .Where(g => g is not null).Distinct().Count(),
            chromosomes = ChromosomeBrowser.Build(segs).Select(r => new
            {
                chromosome = r.Chromosome,
                length = r.Length,
                bars = r.Bars.Select(b => new
                {
                    startFraction = b.StartFraction,
                    endFraction = b.EndFraction,
                    centimorgans = b.Centimorgans,
                    snpCount = b.SnpCount,
                    kitA = b.KitA, kitB = b.KitB,
                    triangulationGroup = b.TriangulationGroupId,
                    color = b.Color, start = b.Start, end = b.End,
                }).ToArray(),
            }).ToArray(),
        };
    }

    public static object GedmatchPreviewDto(GedmatchImportPreview p) => new
    {
        previewId = p.PreviewId,
        fileName = p.FileName,
        fileSha256 = p.FileSha256,
        kind = p.Kind.ToString(),
        homeKit = p.HomeKitNumber,
        matches = p.Matches.Count,
        segments = p.Segments.Count,
        kits = p.KitCount,
        totalSegmentCm = Math.Round(p.TotalSegmentCm, 1),
        rowsRead = p.RowsRead,
        rowsSkipped = p.RowsSkipped,
        warnings = p.Warnings,
        canConfirm = p.Matches.Count + p.Segments.Count > 0,
        note = "Preview only; nothing imported until confirm. "
               + "Observations only, no raw data.",
    };
    public GedcomMarkerLinkReport? LastGedcomMarkerReport { get; private set; }

    /// <summary>Restore persisted Ancestry observations + kit registry
    /// (owner/manager/permission meta) after restart.</summary>
    public void RestoreAncestry(AncestryObservationSnapshot snapshot)
    {
        Ancestry.Store.Restore(snapshot);
        foreach (var kit in snapshot.Kits)
        {
            var control = Enum.TryParse<KitControl>(kit.Control, out var c)
                ? c : KitControl.MatchOnly;
            KitManager.RegisterKit(new KitObservation(
                kit.KitId, kit.KitName, DnaService.Ancestry, kit.IsHomeKit),
                control, "ancestry-restore");
            if (kit.IsHomeKit && kit.OwnerName is { Length: > 0 } owner
                && MultiKit.PersonOfKit(kit.KitId) is null)
            {
                var person = kit.OwnerPersonId is { } pid
                             && MultiKit.Person(pid) is null
                    ? MultiKit.CreatePerson(owner, kit.KitId,
                        "Restored Ancestry kit owner.", pid)
                    : KitManager.CreateOwner(owner, kit.KitId,
                        "Restored Ancestry kit owner.", "ancestry-restore");
                if (kit.ManagerName is { Length: > 0 } managerName)
                {
                    var manager = kit.ManagerId is { } mid
                                  && KitManager.Manager(mid) is { } existing
                        ? existing
                        : KitManager.RegisterManager(managerName,
                            managerId: kit.ManagerId, actor: "ancestry-restore");
                    var permission = Enum.TryParse<KitPermission>(
                        kit.Permission, out var perm) ? perm : KitPermission.ViewOnly;
                    KitManager.AssignSupport(manager.ManagerId, person.PersonId,
                        permission, "ancestry-restore",
                        "Restored support assignment; manager is not the owner.",
                        kit.KitId);
                }
            }
        }
        KitManager.SyncOwnersFromRegistry();
    }
    public MultiKitRegistry MultiKit => KitManager.MultiKit;
    public TreeBuildResult Build { get; }
    public ProposalReview Review { get; }
    public CypherGraph Graph { get; } = new();

    // Demo person id -> registry person id, for TESTED_BY projection.
    private readonly Dictionary<string, Guid> _registryPersonByDemoId = [];

    public DemoStore()
    {
        KitImport = new KitImportService(KitManager);
        Ancestry = new AncestryMultiKitImportService(KitManager);
        ManualEntry = new ManualPersonEntryService(KitManager);
        Ancestry.ManualEntry = ManualEntry;
        var sample = SyntheticSample.Build();
        Observations = sample with
        {
            Kits =
            [
                .. sample.Kits,
                new(HomeMyHeritage, "Home Kit MH (synthetic)", DnaService.MyHeritage),
                new(HomeGedmatch, "Home Kit GEDmatch (synthetic)", DnaService.Gedmatch),
                new(MatchA1MyHeritage, "Synthetic A1 MH", DnaService.MyHeritage),
                new(AdaAncestry, "Ada Demo (synthetic)", DnaService.Ancestry),
                new(AdaFtdna, "Ada Demo FTDNA (synthetic)", DnaService.FamilyTreeDna),
                new(TwinOneAncestry, "Twin One Demo (synthetic)", DnaService.Ancestry),
            ],
            Matches =
            [
                .. sample.Matches,
                // Cross-service duplicates of the same person-pair match.
                new(HomeMyHeritage, MatchA1MyHeritage, 224, 11, DnaService.MyHeritage, 39),
                new(HomeGedmatch, SyntheticSample.MatchA1, 231, 12, DnaService.Gedmatch, 41),
            ],
        };

        MultiKit.RegisterKits(Observations.Kits);
        var home = MultiKit.CreatePerson("Home Person (synthetic)", SyntheticSample.Home,
            "Synthetic demo: home kit owner confirmed.");
        MultiKit.LinkKitExplicit(home.PersonId, HomeMyHeritage,
            "Synthetic demo: same person confirmed by owner.");
        MultiKit.LinkKitExplicit(home.PersonId, HomeGedmatch,
            "Synthetic demo: GEDmatch upload confirmed by owner.");
        MultiKit.SetPrimaryKit(home.PersonId, SyntheticSample.Home);
        _registryPersonByDemoId["p-home"] = home.PersonId;

        var a1 = MultiKit.CreatePerson("Synthetic A1", SyntheticSample.MatchA1,
            "Synthetic demo: kit owner confirmed.");
        MultiKit.LinkKitExplicit(a1.PersonId, MatchA1MyHeritage,
            "Synthetic demo: MyHeritage kit confirmed same person.");

        var ada = MultiKit.CreatePerson("Ada Demo (synthetic)", AdaAncestry,
            "Synthetic demo: kit owner confirmed.");
        MultiKit.LinkKitExplicit(ada.PersonId, AdaFtdna,
            "Synthetic demo: FTDNA kit confirmed same person.");
        _registryPersonByDemoId["p-ada"] = ada.PersonId;

        var twin1 = MultiKit.CreatePerson("Twin One Demo (synthetic)", TwinOneAncestry,
            "Synthetic demo: kit owner confirmed.");
        _registryPersonByDemoId["p-twin1"] = twin1.PersonId;

        // Henry: no tested kit; reconstructed virtual kit only, separate.
        var henry = MultiKit.CreatePersonWithoutKit("Henry Demo (synthetic)");
        MultiKit.EnsureReconstructedKit(henry.PersonId);
        _registryPersonByDemoId["p-henry"] = henry.PersonId;

        // Person-level build: A1's two kits -> one placement; still
        // 3 clusters / 6 placements on the synthetic sample.
        Build = new DnaTreeBuilder().Build(SyntheticSample.Home, Observations, MultiKit);
        Review = new ProposalReview(Build);
        foreach (var p in People)
            Graph.AddNode(p.Id, "Person", ("name", p.Name), ("living", p.Living));
        foreach (var l in Links)
            Graph.AddEdge($"link:{l.ParentId}->{l.ChildId}:{l.Kind}", l.ParentId, l.ChildId,
                "PARENT_OF", ("kind", l.Kind.ToString()),
                ("isBiological", l.Kind == RelationshipKind.Biological),
                ("isLegal", l.Kind is RelationshipKind.Biological or RelationshipKind.Adoptive
                    or RelationshipKind.LegalGuardian));
        Graph.AddTreeBuild(Build, Observations);

        // Kit management demo: home/Ada/twin kits controlled, match kits
        // match-only. Auto-review queues proposals only.
        foreach (var kit in Observations.Kits)
        {
            var controlled = kit.KitId == SyntheticSample.Home
                || kit.KitId == HomeMyHeritage || kit.KitId == HomeGedmatch
                || kit.KitId == AdaAncestry || kit.KitId == AdaFtdna
                || kit.KitId == TwinOneAncestry;
            KitManager.RegisterKit(kit,
                controlled ? KitControl.Controlled : KitControl.MatchOnly, "demo-seed");
            KitManager.RecordImport(kit.KitId, "Synthetic demo import.", "demo-seed");
        }
        KitManager.SyncOwnersFromRegistry();

        var previous = Observations with
        {
            Matches = Observations.Matches
                .Where(m => !(m.Involves(SyntheticSample.Home)
                              && m.Involves(SyntheticSample.MatchB2)))
                .Select(m => m.Involves(SyntheticSample.Home)
                             && m.Involves(SyntheticSample.MatchA1)
                             && m.Service == DnaService.Ancestry
                    ? m with { SharedCentimorgans = 180 } : m)
                .ToList(),
        };
        var completeness = new Dictionary<Guid, KitProfileCompleteness>
        {
            [SyntheticSample.MatchA1] = new(HasDnaMarkers: false, HasCitation: false,
                Picture: PictureStatus.Black, PlacedRelationship: "2nd cousin"),
            [AdaAncestry] = new(HasDnaMarkers: true, HasCitation: false,
                Picture: PictureStatus.Black),
            [SyntheticSample.Distant] = new(Picture: PictureStatus.Blue),
            [SyntheticSample.MatchB1] = new(Picture: PictureStatus.Orange,
                PlacedRelationship: "1st cousin (synthetic orange demo)"),
        };
        KitManager.RunAutoReview(new AutoReviewInput(
            Observations, previous, Build.Placements, completeness));
        // One manager supports kits for multiple people; manager != owner.
        var manager = KitManager.RegisterManager("Demo Manager (synthetic)",
            managerPersonId: home.PersonId);
        KitManager.AssignSupport(manager.ManagerId, home.PersonId,
            KitPermission.Controlled, "demo-seed",
            "Own kits: manager and owner are separate roles, recorded separately.");
        KitManager.AssignSupport(manager.ManagerId, ada.PersonId,
            KitPermission.Controlled, "demo-seed", "Supports Ada's kits (not the owner).");
        KitManager.AssignSupport(manager.ManagerId, twin1.PersonId,
            KitPermission.NotesOnly, "demo-seed", "Notes only for Twin One's kit.");
        KitManager.AssignSupport(manager.ManagerId, a1.PersonId,
            KitPermission.ViewOnly, "demo-seed", "View-only support for Synthetic A1.");
        Graph.AddMultiKit(MultiKit, personId =>
            _registryPersonByDemoId.FirstOrDefault(kv => kv.Value == personId).Key
            ?? $"person:{personId:D}",
            kitId => KitManager.Kit(kitId) is { } m
                ? (m.Control.ToString(), m.Status.ToString()) : null);
        Graph.AddKitManagers(KitManager);
    }

    /// <summary>Real tree state: null until project author supplies a GEDCOM file.
    /// Sample loads are labelled synthetic; never claim his tree is loaded.</summary>
    public RealTreeLoadResult? RealTree { get; private set; }

    /// <summary>Persistence hook: fired whenever a tree is installed
    /// (import confirm / load / vendor confirm). Program.cs saves it to
    /// the FREX store so the import survives restart.</summary>
    public Action<RealTreeLoadResult>? OnTreeInstalled { get; set; }

    /// <summary>Restore a persisted tree on startup (no re-save).</summary>
    public void RestoreTree(RealTreeLoadResult tree)
    {
        RealTree = tree;
        Graph.AddToGraph(tree);
    }

    /// <summary>Blank-DNA-base-first project (DNA imported before GEDCOM;
    /// DNA Markers GUID is the linking key). Starts blank on purpose.</summary>
    public DnaBaseProject DnaBase { get; private set; } = new("DNA base (blank)");
    public DnaBaseReconcileReport? LastReconcile { get; private set; }

    public object DnaBaseDto() => new
    {
        name = DnaBase.Name, stage = DnaBase.Stage.ToString(),
        workflow = "1 blank DNA base → 2 import DNA kits/matches → 3 import GEDCOM → 4 reconcile by DNA Markers GUID (never name-only)",
        kitCount = DnaBase.Kits.Count, matchCount = DnaBase.Matches.Count,
        treeLoaded = DnaBase.Tree is not null,
        treePeople = DnaBase.Tree?.People.Count,
        history = DnaBase.History.ToArray(),
        links = DnaBase.Links.Select(l => new
        {
            kitId = l.KitId, kitName = l.KitName, treeXref = l.TreeXref,
            treePerson = l.TreePersonName, basis = l.Basis,
        }).ToArray(),
        reconcile = LastReconcile is null ? null : new
        {
            autoLinked = LastReconcile.AutoLinked.Count,
            confirmedLinked = LastReconcile.ConfirmedLinked.Count,
            unmatchedKitGuids = LastReconcile.UnmatchedKitGuids.ToArray(),
            unmatchedTreeMarkerGuids = LastReconcile.UnmatchedTreeMarkerGuids.ToArray(),
            duplicateTreeMarkerGuids = LastReconcile.DuplicateTreeMarkerGuids.ToArray(),
            placementReconciliations = LastReconcile.PlacementReconciliations.ToArray(),
            notes = LastReconcile.Notes.ToArray(),
        },
    };

    public void DnaBaseReset() { DnaBase = new("DNA base (blank)"); LastReconcile = null; }
    public void DnaBaseImportDemoDna() =>
        DnaBase.ImportDna(Observations, "synthetic demo observations");
    public void DnaBaseImportTree(string path, bool isSample) =>
        DnaBase.ImportTreeFile(path, new RealTreeOptions(MaskLiving: true), isSample);
    public DnaBaseReconcileReport DnaBaseReconcile() =>
        LastReconcile = DnaBase.Reconcile(Build.Placements);

    public List<string> TreeLoadProgressLog { get; } = [];
    public TreeMergeReport? LastMergeReport { get; private set; }

    public IReadOnlyList<KitObservation> KnownKitObservations() =>
        MultiKit.Kits.Concat(KitManager.Kits.Select(k =>
                new KitObservation(k.KitId, k.KitName, k.Service)))
            .GroupBy(k => k.KitId).Select(g => g.First()).ToList();

    /// <summary>GEDCOM import dialog confirm: install full/overlay tree;
    /// DNA Markers linking on also reconciles the DNA base by exact GUID.</summary>
    public GedcomImportResult ConfirmGedcomImport(string previewId)
    {
        var result = GedcomImport.Confirm(previewId, RealTree, KnownKitObservations());
        RealTree = result.InstalledTree;
        LastMergeReport = result.MergeReport;
        LastGedcomMarkerReport = result.MarkerReport;
        TreeLoadProgressLog.Clear();
        TreeLoadProgressLog.AddRange(result.Progress.Select(p =>
            $"{p.RecordsRead} records, {p.PeopleLoaded} people, {p.Fraction:P0}"));
        Graph.AddToGraph(RealTree);
        OnTreeInstalled?.Invoke(RealTree);
        if (result.MarkerReport.LinkingEnabled)
        {
            DnaBase.ImportDna(new DnaObservationSet(KnownKitObservations(), [], []),
                "kit registry (GEDCOM import dialog)");
            DnaBase.ImportTree(RealTree);
            LastReconcile = DnaBase.Reconcile(Build.Placements);
        }
        return result;
    }

    public object GedcomImportOptionsDto() => new
    {
        note = "GEDCOM import dialog: preview parses (streaming, progress) and reports persons/families/markers/duplicates/warnings without changing the current tree; confirm installs full or FTM subset-overlay; cancel discards.",
        modes = Enum.GetNames<GedcomImportMode>(),
        sources = Enum.GetNames<GedcomSource>(),
        maxFileBytes = GedcomImportService.MaxFileBytes,
        currentTreeLoaded = RealTree is not null,
        currentTreePeople = RealTree?.People.Count,
        currentTreeSource = RealTree?.SourceName,
        knownKits = KnownKitObservations().Count,
    };

    private static object MarkerReportDto(GedcomMarkerLinkReport r) => new
    {
        linkingEnabled = r.LinkingEnabled,
        autoLinked = r.AutoLinked.Select(l => new
        {
            kitId = l.KitId, kitName = l.KitName, treeXref = l.TreeXref,
            treePerson = l.TreePersonName, basis = l.Basis,
        }).ToArray(),
        duplicateMarkerGuids = r.DuplicateMarkerGuids.ToArray(),
        unmatchedMarkerGuids = r.UnmatchedMarkerGuids.ToArray(),
        notes = r.Notes.ToArray(),
    };

    private static object? MergeReportDto(TreeMergeReport? r) => r is null ? null : new
    {
        matchedPeople = r.MatchedPeople, addedPeople = r.AddedPeople,
        matchedFamilies = r.MatchedFamilies, addedFamilies = r.AddedFamilies,
        conflicts = r.Conflicts.ToArray(), notes = r.Notes.ToArray(),
    };

    public static object GedcomImportPreviewDto(GedcomImportPreview p) => new
    {
        previewId = p.PreviewId, mode = p.Mode.ToString(),
        source = p.Source.ToString(), fileName = p.FileName,
        fileSizeBytes = p.FileSizeBytes, maskLiving = p.MaskLiving,
        linkDnaMarkers = p.LinkDnaMarkers,
        provenance = new
        {
            sourceFormat = p.Provenance.SourceFormat,
            sourceName = p.Provenance.SourceName,
            importedUtc = p.Provenance.ImportedUtc,
        },
        counts = new
        {
            people = p.Counts.People, families = p.Counts.Families,
            living = p.Counts.Living, dnaMarkers = p.Counts.DnaMarkers,
            uniqueDnaMarkers = p.Counts.UniqueDnaMarkers,
            duplicateDnaMarkers = p.Counts.DuplicateDnaMarkers,
            markersMatchingKnownKits = p.Counts.MarkersMatchingKnownKits,
            markersUnmatchedToKits = p.Counts.MarkersUnmatchedToKits,
            duplicatePeople = p.Counts.DuplicatePeople,
            warnings = p.Counts.Warnings,
        },
        rows = p.Rows.Select(r => r.Fields).ToArray(),
        progress = p.Progress.Select(x => new
        {
            recordsRead = x.RecordsRead, peopleLoaded = x.PeopleLoaded,
            familiesLoaded = x.FamiliesLoaded, bytesRead = x.BytesRead,
            totalBytes = x.TotalBytes, fraction = Math.Round(x.Fraction, 4),
        }).ToArray(),
        overlayPreview = MergeReportDto(p.OverlayPreview),
        markerReport = MarkerReportDto(p.MarkerReport),
        warnings = p.Warnings.ToArray(), canConfirm = p.CanConfirm,
        errors = p.Errors.ToArray(),
        wasEncrypted = p.WasEncrypted,
        ftmProbe = p.FtmProbe is null ? null : FtmProbeDto(p.FtmProbe),
        note = "Preview only — current tree unchanged.",
    };

    public object GedcomImportResultDto(GedcomImportResult r) => new
    {
        previewId = r.PreviewId, mode = r.Mode.ToString(),
        source = r.Source.ToString(), fileName = r.FileName,
        provenance = new
        {
            sourceFormat = r.Provenance.SourceFormat,
            sourceName = r.Provenance.SourceName,
            importedUtc = r.Provenance.ImportedUtc,
        },
        people = r.InstalledTree.People.Count,
        families = r.InstalledTree.Families.Count,
        living = r.InstalledTree.LivingCount,
        dnaMarkers = r.InstalledTree.DnaMarkerCount,
        mergeReport = MergeReportDto(r.MergeReport),
        markerReport = MarkerReportDto(r.MarkerReport),
        progress = r.Progress.Select(x => new
        {
            recordsRead = x.RecordsRead, peopleLoaded = x.PeopleLoaded,
            fraction = Math.Round(x.Fraction, 4),
        }).ToArray(),
        notes = r.Notes.ToArray(),
        tree = RealTreeDto(),
    };

    /// <summary>mode=full: streaming load replaces tree (Ancestry full
    /// export). mode=subset-overlay: small FTM set overlays current tree,
    /// merge by IDs/GUIDs not name.</summary>
    public RealTreeLoadResult LoadTree(string path, bool isSample, bool maskLiving,
        string mode = "full", ZipPassword? password = null)
    {
        TreeLoadProgressLog.Clear();
        var loaded = RealTreeLoader.LoadFileStreaming(path,
            new RealTreeOptions(MaskLiving: maskLiving), isSample,
            progress: p => TreeLoadProgressLog.Add(
                $"{p.RecordsRead} records, {p.PeopleLoaded} people, {p.Fraction:P0}"),
            progressEveryRecords: 500, password);
        if (mode.Equals("subset-overlay", StringComparison.OrdinalIgnoreCase)
            && RealTree is not null)
        {
            var (merged, report) = TreeMerger.Overlay(RealTree, loaded);
            RealTree = merged;
            LastMergeReport = report;
        }
        else
        {
            RealTree = loaded;
            LastMergeReport = null;
        }
        Graph.AddToGraph(RealTree);
        OnTreeInstalled?.Invoke(RealTree);
        return RealTree;
    }

    public object RealTreeDto(string? query = null, int skip = 0, int take = 100)
    {
        if (RealTree is null)
            return new
            {
                loaded = false,
                note = "No real tree loaded. Supply a GEDCOM export from Ancestry/FTM, or load the synthetic sample.",
            };
        var (page, total) = RealTreeLoader.SearchPeople(RealTree, query, skip, take);
        return new
        {
            loaded = true, isSample = RealTree.IsSample,
            source = RealTree.SourceName,
            note = RealTree.IsSample
                ? "Synthetic sample tree — not the project author's real tree."
                : "Real tree loaded from supplied GEDCOM.",
            peopleCount = RealTree.People.Count,
            familiesCount = RealTree.Families.Count,
            livingCount = RealTree.LivingCount,
            dnaMarkerCount = RealTree.DnaMarkerCount,
            warnings = RealTree.Warnings.ToArray(),
            progress = TreeLoadProgressLog.ToArray(),
            merge = LastMergeReport is null ? null : new
            {
                matchedPeople = LastMergeReport.MatchedPeople,
                addedPeople = LastMergeReport.AddedPeople,
                matchedFamilies = LastMergeReport.MatchedFamilies,
                addedFamilies = LastMergeReport.AddedFamilies,
                conflicts = LastMergeReport.Conflicts.ToArray(),
                notes = LastMergeReport.Notes.ToArray(),
            },
            totalMatching = total,
            people = page.Select(p => new
            {
                xref = p.XrefId, name = p.Name, sex = p.Sex,
                birthDate = p.BirthDate, birthPlace = p.BirthPlace,
                deathDate = p.DeathDate, isLiving = p.IsLiving,
                events = p.Events.Select(e => new
                    { tag = e.Tag, date = e.Date, place = e.Place }).ToArray(),
                dnaMarkerGuids = p.DnaMarkerGuids.ToArray(),
                picture = p.Status.Picture.ToString(), role = p.Status.Role.ToString(),
                tags = p.Status.Tags.ToArray(),
            }).ToArray(),
        };
    }

    public object ManagedKitsDto() => new
    {
        note = "Kit management: proposals only — approval never edits an external site.",
        kits = KitManager.Kits
            .OrderBy(k => k.OwnerName).ThenBy(k => k.ServiceBadge)
            .Select(k => new
            {
                kitId = k.KitId, kitName = k.KitName, service = k.ServiceBadge,
                owner = k.OwnerName, control = k.Control.ToString(),
                status = k.Status.ToString(), isPrimary = KitManager.IsPrimary(k.KitId),
                lastImportUtc = k.LastImportUtc, lastReviewUtc = k.LastReviewUtc,
                managers = KitManager.ManagersOfKit(k.KitId).Select(m => new
                {
                    name = m.DisplayName,
                    permission = KitManager.EffectivePermission(m.ManagerId, k.KitId)?.ToString(),
                }).ToArray(),
                history = k.History.Select(h => new
                {
                    atUtc = h.AtUtc, actor = h.Actor, action = h.Action, detail = h.Detail,
                }).ToArray(),
            }).ToArray(),
        managers = KitManager.Managers.Select(m => new
        {
            managerId = m.ManagerId, name = m.DisplayName,
            note = "Manager supports kits for multiple people; manager != owner.",
            personsSupported = KitManager.PersonsSupportedBy(m.ManagerId).Count,
            kitsSupported = KitManager.KitsSupportedBy(m.ManagerId).Count,
            assignments = m.Assignments.Select(a => new
            {
                person = MultiKit.Person(a.PersonId)?.DisplayName,
                kitId = a.KitId, permission = a.Permission.ToString(),
                grantedBy = a.GrantedBy, note = a.Note,
            }).ToArray(),
        }).ToArray(),
        auditHistory = KitManager.AuditHistory.Select(h => new
        {
            atUtc = h.AtUtc, actor = h.Actor, action = h.Action, detail = h.Detail,
            kitId = h.KitId,
        }).ToArray(),
    };

    public object KitImportOptionsDto() => new
    {
        note = "Import dialog: preview parses and reports counts/warnings/duplicates without changing the registry; confirm applies that preview once; cancel discards it.",
        services = Enum.GetNames<DnaService>(),
        permissions = Enum.GetNames<KitPermission>(),
        formats = Enum.GetNames<KitImportFormat>(),
        duplicatePolicies = Enum.GetNames<DuplicateGuidPolicy>(),
        maxFileBytes = KitImportService.MaxFileBytes,
        people = MultiKit.People.OrderBy(p => p.DisplayName).Select(p => new
        {
            personId = p.PersonId, name = p.DisplayName,
            kits = p.Kits.Select(k => new { kitId = k.KitId, kitName = k.KitName, service = k.ServiceBadge, isPrimary = k.IsPrimary }).ToArray(),
        }).ToArray(),
        managers = KitManager.Managers.OrderBy(m => m.DisplayName).Select(m => new
        {
            managerId = m.ManagerId, name = m.DisplayName,
            personsSupported = KitManager.PersonsSupportedBy(m.ManagerId).Count,
        }).ToArray(),
    };

    public static object FtmProbeDto(FtmProbeReport p) => new
    {
        fileName = p.FileName, kind = p.Kind.ToString(),
        fileSizeBytes = p.FileSizeBytes,
        isZipContainer = p.IsZipContainer,
        isEncrypted = p.IsEncrypted,
        encryptionSummary = p.EncryptionSummary,
        entries = p.Entries.Select(e => new
        {
            name = e.Name, size = e.Size,
            compressedSize = e.CompressedSize,
            isDirectory = e.IsDirectory,
            encryption = e.Encryption.ToString(),
            aesKeySize = e.AesKeySize,
        }).ToArray(),
        embeddedTreeEntry = p.EmbeddedTreeEntry,
        embeddedGedcomEntry = p.EmbeddedGedcomEntry,
        mediaEntryCount = p.MediaEntryCount, mediaBytes = p.MediaBytes,
        isSqlite = p.IsSqlite, sqliteNote = p.SqliteNote,
        tables = p.Tables.Select(t => new
        {
            name = t.Name, kind = t.Kind,
            columns = t.Columns.ToArray(), rowCount = t.RowCount,
        }).ToArray(),
        heuristicPersonCount = p.HeuristicPersonCount,
        heuristicFamilyCount = p.HeuristicFamilyCount,
        fullImportSupported = p.FullImportSupported,
        notes = p.Notes.ToArray(),
    };

    public VendorImportConfirmResult ConfirmVendorImport(
        string previewId, bool maskLiving = true)
    {
        var result = VendorImport.Confirm(previewId, maskLiving);
        RealTree = result.InstalledTree;
        LastMergeReport = null;
        Graph.AddToGraph(RealTree);
        OnTreeInstalled?.Invoke(RealTree);
        return result;
    }

    public static object VendorImportPreviewDto(VendorImportPreview p) => new
    {
        previewId = p.PreviewId, vendor = p.Vendor.ToString(),
        fileName = p.FileName, fileSizeBytes = p.FileSizeBytes,
        wasEncrypted = p.WasEncrypted,
        people = p.People, families = p.Families, events = p.Events,
        places = p.Places, living = p.Living,
        witnesses = p.Witnesses, citations = p.Citations,
        flags = p.Flags,
        loss = p.Loss.Select(l => new
        {
            category = l.Category, count = l.Count, detail = l.Detail,
        }).ToArray(),
        warnings = p.Warnings.ToArray(),
        canConfirm = p.CanConfirm, errors = p.Errors.ToArray(),
        note = "Vendor-direct preview only — current tree unchanged. "
            + "Loss is reported, never silent.",
    };

    public static object KitImportPreviewDto(KitImportPreview p) => new
    {
        previewId = p.PreviewId,
        requestedFormat = p.RequestedFormat.ToString(),
        detectedFormat = p.DetectedFormat.ToString(),
        fileName = p.FileName, fileSizeBytes = p.FileSizeBytes,
        provenance = new
        {
            sourceFormat = p.Provenance.SourceFormat,
            sourceName = p.Provenance.SourceName,
            importedUtc = p.Provenance.ImportedUtc,
        },
        counts = new
        {
            rows = p.Counts.Rows, kits = p.Counts.Kits,
            newKits = p.Counts.NewKits, existingKits = p.Counts.ExistingKits,
            duplicateGuidsInFile = p.Counts.DuplicateGuidsInFile,
            matches = p.Counts.Matches, people = p.Counts.People,
            warnings = p.Counts.Warnings,
        },
        rows = p.Rows.Select(r => r.Fields).ToArray(),
        warnings = p.Warnings.ToArray(),
        newKitGuids = p.NewKitGuids.ToArray(),
        existingKitGuids = p.ExistingKitGuids.ToArray(),
        duplicateKitGuids = p.DuplicateKitGuids.ToArray(),
        homeKitId = p.HomeKitId, canConfirm = p.CanConfirm,
        errors = p.Errors.ToArray(),
        note = "Preview only — nothing has been imported yet.",
    };

    public static object KitImportResultDto(KitImportResult r) => new
    {
        previewId = r.PreviewId, detectedFormat = r.DetectedFormat.ToString(),
        fileName = r.FileName,
        provenance = new
        {
            sourceFormat = r.Provenance.SourceFormat,
            sourceName = r.Provenance.SourceName,
            importedUtc = r.Provenance.ImportedUtc,
        },
        kitsRegistered = r.KitsRegistered,
        kitsSkippedExisting = r.KitsSkippedExisting,
        kitsRefreshed = r.KitsRefreshed,
        matchesObserved = r.MatchesObserved,
        ownerPersonId = r.OwnerPersonId, managerId = r.ManagerId,
        homeKitId = r.HomeKitId, madePrimary = r.MadePrimary,
        notes = r.Notes.ToArray(),
    };

    public object ReviewQueueDto() => new
    {
        note = "Auto-review queue: approve/hold records intent only; no external site is edited.",
        items = KitManager.Queue.Select(i => new
        {
            id = i.Id, rule = i.Rule.ToString(), kitId = i.KitId,
            matchKitId = i.MatchKitId, title = i.Title, detail = i.Detail,
            proposedAction = i.ProposedAction, severity = i.Severity.ToString(),
            state = i.State.ToString(), createdUtc = i.CreatedUtc,
            history = i.History.Select(h => new
            {
                atUtc = h.AtUtc, actor = h.Actor, action = h.Action, detail = h.Detail,
            }).ToArray(),
        }).ToArray(),
    };

    /// <summary>Kit list DTO for a demo person (empty when no tested kits);
    /// reconstructed kit reported separately, never as tested.</summary>
    public object KitsDto(string demoPersonId)
    {
        if (!_registryPersonByDemoId.TryGetValue(demoPersonId, out var personId)
            || MultiKit.Person(personId) is not { } group)
            return new { kits = Array.Empty<object>(), reconstructedKit = (object?)null, warnings = Array.Empty<string>() };
        return new
        {
            kits = group.Kits.Select(k => new
            {
                kitId = k.KitId, kitName = k.KitName, service = k.ServiceBadge,
                isPrimary = k.IsPrimary, linkBasis = k.LinkBasis.ToString(),
                badge = (k.IsPrimary ? "★ " : "") + k.ServiceBadge,
            }).ToArray(),
            reconstructedKit = group.ReconstructedKit is null ? null : new
            {
                label = group.ReconstructedKit.DisplayLabel,
                tested = false, reconstructed = true,
            },
            warnings = group.Warnings.ToArray(),
        };
    }

    public sealed record DemoPerson(string Id, string Name, string Lifespan, bool Living,
        string[] Badges, string[] Flags, string Memo);
    public sealed record DemoLink(string ParentId, string ChildId, RelationshipKind Kind);
    public sealed record DemoTag(string Type, string Date, string Place, string Memo,
        string[] Witnesses, string[] Citations, bool Primary);

    // Invented family: Ada adopted out; twins with unknown zygosity.
    public static readonly DemoPerson[] People =
    [
        new("p-henry", "Henry Demo (synthetic)", "1901–1978", false, ["reconstructed-kit"], ["DNA-Tested=N"], "Synthetic grandfather; reconstructed kit building from descendants (virtual, never tested)."),
        new("p-clara", "Clara Demo (synthetic)", "1905–1989", false, ["brick-wall"], ["BrickWall=Y"], "Synthetic grandmother; parents unknown — brick wall."),
        new("p-ada", "Ada Demo (synthetic)", "1930–2009", false, ["dna-tested"], ["DNA-Tested=Y", "Adopted=Y"], "Biological child of Henry + Clara; raised by adoptive parents. DNA follows biological line, legal view follows adoptive."),
        new("p-walter", "Walter Adoptive (synthetic)", "1928–2001", false, [], [], "Adoptive father (legal)."),
        new("p-ruth", "Ruth Adoptive (synthetic)", "1931–2015", false, [], [], "Adoptive mother (legal)."),
        new("p-twin1", "Twin One Demo (synthetic)", "1955–", true, ["dna-tested", "living", "multiple-birth"], ["MultipleBirth=Twin"], "Twin; zygosity unknown — multiple birth always called out."),
        new("p-twin2", "Twin Two Demo (synthetic)", "1955–", true, ["living", "multiple-birth"], ["MultipleBirth=Twin"], "Twin; zygosity unknown."),
        new("p-home", "Home Person (synthetic)", "1980–", true, ["dna-tested", "living"], ["DNA-Tested=Y"], "Home kit owner (synthetic)."),
    ];

    public static readonly DemoLink[] Links =
    [
        new("p-henry", "p-ada", RelationshipKind.Biological),
        new("p-clara", "p-ada", RelationshipKind.Biological),
        new("p-walter", "p-ada", RelationshipKind.Adoptive),
        new("p-ruth", "p-ada", RelationshipKind.Adoptive),
        new("p-ada", "p-twin1", RelationshipKind.Biological),
        new("p-ada", "p-twin2", RelationshipKind.Biological),
        new("p-twin1", "p-home", RelationshipKind.Biological),
    ];

    public static readonly object[] BirthEvents =
    [
        new { id = "birth-twins", label = "Twins — zygosity unknown", multiplicity = "Twin",
              zygosity = "Unknown", children = new[] { "p-twin1", "p-twin2" },
              callout = "⫿? Multiple birth — zygosity unknown (always shown)" },
    ];

    public static DemoTag[] TagsFor(string personId) => personId switch
    {
        "p-ada" =>
        [
            new("BIRT", "12 Mar 1930", "Demo Town, Demo, USA", "Biological parents Henry + Clara.", ["Henry Demo (father)"], ["Synthetic birth record, p.1 — surety 3"], true),
            new("ADOP", "1931", "Demo Town, Demo, USA", "Adopted by Walter + Ruth (legal).", ["Walter Adoptive", "Ruth Adoptive"], ["Synthetic adoption order — surety 3"], false),
            new("MARR", "1953", "Demo Town, Demo, USA", "", ["Clara Demo (witness)"], ["Synthetic marriage record — surety 2"], true),
            new("DEAT", "4 Jun 2009", "Demo City, Demo, USA", "", ["Twin One Demo (informant)"], ["Synthetic death record — surety 3"], true),
        ],
        "p-twin1" or "p-twin2" =>
        [
            new("BIRT", "1955", "Demo Town, Demo, USA", "Twin birth event — zygosity unknown.", ["Ada Demo (mother)"], ["Synthetic birth record — surety 2"], true),
        ],
        _ =>
        [
            new("BIRT", "—", "Demo Town, Demo, USA", "Synthetic demo tag.", [], ["Synthetic source — surety 1"], true),
        ],
    };

    public static object Legend() => TreeIcons.Legend.Select(d => new
    {
        kind = d.Kind.ToString(), glyph = d.Badge.Glyph, color = d.Badge.Color,
        tooltip = d.Badge.Tooltip, lineStyle = d.LineStyle.ToString(), lineColor = d.LineColor,
    }).ToArray();

    public object PlacementDto(PlacementProposal p) => new
    {
        placementId = p.PlacementId, matchKitName = p.MatchKitName,
        matchKitId = p.MatchKitId, sharedCentimorgans = p.SharedCentimorgans,
        segmentCount = p.SegmentCount, confidence = Math.Round(p.Confidence, 2),
        tier = p.Tier.ToString(), state = p.State.ToString(),
        bestRelationship = p.BestCandidate?.Name, clusterId = p.ClusterId,
        path = p.MatchSidePathNodeIds.Select(Build.LabelOf).ToArray(),
        evidence = p.Evidence.Select(e => new { kind = e.Kind, description = e.Description }).ToArray(),
        history = p.History.ToArray(), reviewerNote = p.ReviewerNote,
    };
}
