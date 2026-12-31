// Web UI visuals (project author, 2026-12-28: "Build web UI visuals first").
// ASP.NET Core serving static HTML/CSS/JS (wwwroot, no npm build) +
// JSON endpoints over synthetic demo data and the real blind
// DNA-to-tree engine / Cypher executor / AI stub.
// Run: dotnet run --project src/Genealogy.Api  ->  http://localhost:5000
using Genealogy.Api;
using Genealogy.Dna.Frex;
using Genealogy.Dna.Gedmatch;
using Genealogy.Dna.KitManagement;
using Genealogy.Dna.TreeBuilder;
using Genealogy.Gedcom.Editing;
using Genealogy.Gedcom.Parsing;
using Genealogy.Gedcom.Validation;
using Genealogy.Graph.Cypher;
using Genealogy.Graph.Genogram;
using Genealogy.Graph.Importers;
using Genealogy.Graph.Importers.Vendor;
using Genealogy.Graph.Persistence;
using Genealogy.Graph.Places;
using Genealogy.Graph.Workbench;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton<DemoStore>();
// Persistence: SQLite local store, FREX JSONL canonical. Path from
// GENEALOGY_DB env or ./data/frex.db. Imported tree restores on start.
var dbPath = Environment.GetEnvironmentVariable("GENEALOGY_DB")
    ?? Path.Combine(Directory.GetCurrentDirectory(), "data", "frex.db");
var frexStore = FrexStore.Open(dbPath);
builder.Services.AddSingleton(frexStore);
var app = builder.Build();
{
    var demo = app.Services.GetRequiredService<DemoStore>();
    demo.OnTreeInstalled = tree => frexStore.SaveTree(tree);
    if (frexStore.LoadTree() is { } restored) demo.RestoreTree(restored);
    demo.Ancestry.OnConfirmed = snapshot =>
        frexStore.SaveAncestryObservations(snapshot);
    demo.RestoreAncestry(frexStore.LoadAncestryObservations());
    demo.ManualEntry.OnChanged = (people, access) =>
        frexStore.SaveManualPeople(people, access);
    var (manualPeople, kitAccess) = frexStore.LoadManualPeople();
    demo.ManualEntry.Restore(manualPeople, kitAccess);
}

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/api/health", () => Results.Ok(new { service = "Genealogy.Api", status = "ok", demo = "synthetic" }));

app.MapGet("/api/demo", (DemoStore store) => Results.Ok(new
{
    note = "Synthetic demo data only — invented people/kits.",
    people = DemoStore.People.Select(p => new
    {
        p.Id, p.Name, p.Lifespan, p.Living, p.Badges, p.Flags, p.Memo,
        kits = store.KitsDto(p.Id),
        tags = DemoStore.TagsFor(p.Id),
        parents = DemoStore.Links.Where(l => l.ChildId == p.Id)
            .Select(l => new { id = l.ParentId, kind = l.Kind.ToString() }).ToArray(),
        children = DemoStore.Links.Where(l => l.ParentId == p.Id)
            .Select(l => new { id = l.ChildId, kind = l.Kind.ToString() }).ToArray(),
    }).ToArray(),
    links = DemoStore.Links.Select(l => new
    {
        parentId = l.ParentId, childId = l.ChildId, kind = l.Kind.ToString(),
    }).ToArray(),
    birthEvents = DemoStore.BirthEvents,
    legend = DemoStore.Legend(),
    researchLog = new[]
    {
        new { date = "2026-12-28", entry = "Synthetic demo: checked Clara Demo parents — brick wall, no candidates accepted." },
        new { date = "2026-12-28", entry = "Twin zygosity unknown; do not infer identical/fraternal from dates or photos." },
    },
}));

app.MapGet("/api/tree", (DemoStore store, string? q, int? skip, int? take) =>
    Results.Ok(store.RealTreeDto(q, skip ?? 0, take ?? 100)));

app.MapPost("/api/tree/sample", (DemoStore store) =>
{
    var candidates = new[]
    {
        Path.Combine(AppContext.BaseDirectory, "samples", "worked-data", "worked-tree-synthetic.ged"),
        Path.Combine(Directory.GetCurrentDirectory(), "samples", "worked-data", "worked-tree-synthetic.ged"),
        Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "samples", "worked-data", "worked-tree-synthetic.ged"),
    };
    var path = candidates.FirstOrDefault(File.Exists);
    if (path is null) return Results.NotFound(new { error = "Synthetic sample GEDCOM not found next to the program." });
    store.LoadTree(path, isSample: true, maskLiving: true);
    return Results.Ok(store.RealTreeDto());
});

app.MapPost("/api/tree/import", async (HttpRequest request, DemoStore store) =>
{
    if (!request.HasFormContentType)
        return Results.BadRequest(new { error = "Upload a GEDCOM file (multipart form, field 'file')." });
    var form = await request.ReadFormAsync();
    var file = form.Files.GetFile("file");
    if (file is null || file.Length == 0)
        return Results.BadRequest(new { error = "No GEDCOM file supplied; no real tree loaded." });
    var maskLiving = form["maskLiving"].ToString()
        .Equals("true", StringComparison.OrdinalIgnoreCase);
    var mode = form["mode"].ToString() is { Length: > 0 } m ? m : "full";
    var temp = Path.Combine(Path.GetTempPath(),
        $"genealogy-import-{Guid.NewGuid():N}.ged");
    try
    {
        await using (var stream = File.Create(temp))
            await file.CopyToAsync(stream);
        using var password = ZipPassword.FromString(form["password"].ToString());
        store.LoadTree(temp, isSample: false, maskLiving, mode, password);
        return Results.Ok(store.RealTreeDto());
    }
    catch (Exception ex) when (ex is InvalidDataException
                                   or EncryptedZipException
                                   or FileNotFoundException)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
    finally { if (File.Exists(temp)) File.Delete(temp); }
}).DisableAntiforgery();

// GEDCOM import dialog: multipart preview (streaming parse + progress,
// current tree unchanged) -> confirm full/subset-overlay / cancel.
app.MapGet("/api/tree/import/options", (DemoStore store) =>
    Results.Ok(store.GedcomImportOptionsDto()));

app.MapPost("/api/tree/import/preview", async (HttpRequest request, DemoStore store) =>
{
    if (!request.HasFormContentType)
        return Results.BadRequest(new { error = "Upload a GEDCOM file (multipart form, field 'file') plus dialog choices." });
    var form = await request.ReadFormAsync();
    var file = form.Files.GetFile("file");
    if (file is null || file.Length == 0)
        return Results.BadRequest(new { error = "Choose a GEDCOM file first; current tree unchanged." });
    if (file.Length > GedcomImportService.MaxFileBytes)
        return Results.BadRequest(new { error = $"File exceeds {GedcomImportService.MaxFileBytes} byte GEDCOM import limit; current tree unchanged." });
    string Field(string name) => form[name].ToString().Trim();
    bool Bool(string name, bool fallback) => Field(name) switch
    {
        "" => fallback,
        var v when v.Equals("true", StringComparison.OrdinalIgnoreCase) => true,
        var v when v.Equals("false", StringComparison.OrdinalIgnoreCase) => false,
        _ => fallback,
    };
    // Accept dialog labels as well as enum names.
    var modeRaw = Field("mode").Replace("-", "").Replace("_", "").Replace(" ", "");
    var sourceRaw = Field("source").Replace("-", "").Replace("_", "").Replace(" ", "");
    if (!Enum.TryParse<GedcomImportMode>(
            modeRaw.Length == 0 ? "Full" : modeRaw, ignoreCase: true, out var mode)
        || !Enum.TryParse<GedcomSource>(
            sourceRaw.Equals("FTM", StringComparison.OrdinalIgnoreCase)
                ? "FamilyTreeMaker" : sourceRaw.Length == 0 ? "Ancestry" : sourceRaw,
            ignoreCase: true, out var source))
        return Results.BadRequest(new { error = "Mode must be Full or SubsetOverlay; source Ancestry, FamilyTreeMaker (FTM), or Other. Current tree unchanged." });
    await using var buffer = new MemoryStream();
    await file.CopyToAsync(buffer);
    try
    {
        using var password = ZipPassword.FromString(form["password"].ToString());
        var preview = store.GedcomImport.Preview(buffer.ToArray(), file.FileName,
            new GedcomImportOptions(mode, source,
                MaskLiving: Bool("maskLiving", true),
                LinkDnaMarkers: Bool("linkDnaMarkers", true),
                SameSourceXrefs: Bool("sameSourceXrefs", false),
                Actor: "Project author (web UI GEDCOM import dialog)"),
            store.RealTree, store.KnownKitObservations(), password);
        return Results.Ok(DemoStore.GedcomImportPreviewDto(preview));
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
}).DisableAntiforgery();

app.MapPost("/api/tree/import/{previewId}/confirm", (string previewId, DemoStore store) =>
{
    try { return Results.Ok(store.GedcomImportResultDto(store.ConfirmGedcomImport(previewId))); }
    catch (ArgumentException ex) { return Results.NotFound(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.BadRequest(new { error = ex.Message }); }
});

app.MapPost("/api/tree/import/{previewId}/cancel", (string previewId, DemoStore store) =>
    store.GedcomImport.Cancel(previewId)
        ? Results.Ok(new { cancelled = true, note = "Preview discarded; current tree unchanged." })
        : Results.NotFound(new { error = "Unknown or already-used GEDCOM import preview." }));

// Blank-DNA-base-first: blank project, DNA first, GEDCOM second,
// reconcile by DNA Markers GUID (never name-only).
app.MapGet("/api/dna-base", (DemoStore store) => Results.Ok(store.DnaBaseDto()));
app.MapPost("/api/dna-base/reset", (DemoStore store) =>
{ store.DnaBaseReset(); return Results.Ok(store.DnaBaseDto()); });
app.MapPost("/api/dna-base/import-demo-dna", (DemoStore store) =>
{ store.DnaBaseImportDemoDna(); return Results.Ok(store.DnaBaseDto()); });
app.MapPost("/api/dna-base/import-sample-tree", (DemoStore store) =>
{
    var candidates = new[]
    {
        Path.Combine(AppContext.BaseDirectory, "samples", "worked-data", "worked-tree-synthetic.ged"),
        Path.Combine(Directory.GetCurrentDirectory(), "samples", "worked-data", "worked-tree-synthetic.ged"),
        Path.Combine(Directory.GetCurrentDirectory(), "..", "..", "samples", "worked-data", "worked-tree-synthetic.ged"),
    };
    var path = candidates.FirstOrDefault(File.Exists);
    if (path is null) return Results.NotFound(new { error = "Synthetic sample GEDCOM not found." });
    store.DnaBaseImportTree(path, isSample: true);
    return Results.Ok(store.DnaBaseDto());
});
app.MapPost("/api/dna-base/reconcile", (DemoStore store) =>
{
    try { store.DnaBaseReconcile(); return Results.Ok(store.DnaBaseDto()); }
    catch (InvalidOperationException ex) { return Results.BadRequest(new { error = ex.Message }); }
});

app.MapGet("/api/kits", (DemoStore store) => Results.Ok(store.ManagedKitsDto()));

app.MapGet("/api/kits/review-queue", (DemoStore store) => Results.Ok(store.ReviewQueueDto()));

// Kit-management import dialog: multipart preview (parse/report only,
// registry unchanged) -> confirm (apply staged preview once) / cancel.
app.MapGet("/api/kits/import/options", (DemoStore store) =>
    Results.Ok(store.KitImportOptionsDto()));

app.MapPost("/api/kits/import/preview", async (HttpRequest request, DemoStore store) =>
{
    if (!request.HasFormContentType)
        return Results.BadRequest(new { error = "Upload a file (multipart form, field 'file') plus dialog choices." });
    var form = await request.ReadFormAsync();
    var file = form.Files.GetFile("file");
    if (file is null || file.Length == 0)
        return Results.BadRequest(new { error = "Choose a CSV/GEDCOM/SQLite/raw file first; nothing imported." });
    if (file.Length > KitImportService.MaxFileBytes)
        return Results.BadRequest(new { error = $"File exceeds {KitImportService.MaxFileBytes} byte import limit; nothing imported." });

    string Field(string name) => form[name].ToString().Trim();
    bool TryEnum<T>(string name, T fallback, out T value) where T : struct, Enum
    {
        var raw = Field(name);
        if (raw.Length == 0) { value = fallback; return true; }
        return Enum.TryParse(raw, ignoreCase: true, out value);
    }
    bool TryGuid(string name, out Guid? value)
    {
        var raw = Field(name);
        if (raw.Length == 0) { value = null; return true; }
        if (Guid.TryParse(raw, out var parsed)) { value = parsed; return true; }
        value = null; return false;
    }
    if (!TryEnum("service", DnaService.Unknown, out var service)
        || !TryEnum("permission", KitPermission.ViewOnly, out var permission)
        || !TryEnum("format", KitImportFormat.Auto, out var format)
        || !TryEnum("duplicatePolicy", DuplicateGuidPolicy.SkipExisting, out var duplicatePolicy)
        || !TryGuid("ownerPersonId", out var ownerPersonId)
        || !TryGuid("managerId", out var managerId)
        || !TryGuid("homeKitId", out var homeKitId))
        return Results.BadRequest(new { error = "Dialog choice not recognised (service/permission/format/duplicatePolicy or a GUID field); nothing imported." });

    await using var buffer = new MemoryStream();
    await file.CopyToAsync(buffer);
    try
    {
        using var password = ZipPassword.FromString(form["password"].ToString());
        var preview = store.KitImport.Preview(buffer.ToArray(), file.FileName,
            new KitImportOptions(
                Service: service,
                OwnerPersonId: ownerPersonId,
                OwnerName: Field("ownerName") is { Length: > 0 } on ? on : null,
                ManagerId: managerId,
                ManagerName: Field("managerName") is { Length: > 0 } mn ? mn : null,
                Permission: permission,
                MakePrimary: Field("makePrimary").Equals("true", StringComparison.OrdinalIgnoreCase),
                HomeKitId: homeKitId,
                HomeKitName: Field("homeKitName") is { Length: > 0 } hn ? hn : null,
                Format: format,
                DuplicatePolicy: duplicatePolicy,
                Actor: "Project author (web UI import dialog)"), password);
        return Results.Ok(DemoStore.KitImportPreviewDto(preview));
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
}).DisableAntiforgery();

app.MapPost("/api/kits/import/{previewId}/confirm", (string previewId, DemoStore store) =>
{
    try
    {
        var result = store.KitImport.Confirm(previewId);
        return Results.Ok(new
        {
            import = DemoStore.KitImportResultDto(result),
            kits = store.ManagedKitsDto(),
        });
    }
    catch (ArgumentException ex) { return Results.NotFound(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.BadRequest(new { error = ex.Message }); }
});

app.MapPost("/api/kits/import/{previewId}/cancel", (string previewId, DemoStore store) =>
    store.KitImport.Cancel(previewId)
        ? Results.Ok(new { cancelled = true, note = "Preview discarded; nothing was imported." })
        : Results.NotFound(new { error = "Unknown or already-used import preview." }));

app.MapPost("/api/kits/review-queue/{id}/approve", (string id, DemoStore store) =>
{
    try
    {
        var item = store.KitManager.Approve(id, "Project author (web UI demo)");
        return Results.Ok(new { item = new { id = item.Id, state = item.State.ToString() },
            note = "Approved proposal only — no external site edited." });
    }
    catch (ArgumentException ex) { return Results.NotFound(new { error = ex.Message }); }
});

app.MapPost("/api/kits/review-queue/{id}/hold", (string id, DemoStore store) =>
{
    try
    {
        var item = store.KitManager.Hold(id, "Project author (web UI demo)");
        return Results.Ok(new { item = new { id = item.Id, state = item.State.ToString() },
            note = "Held; auto-review will not regenerate or reset it." });
    }
    catch (ArgumentException ex) { return Results.NotFound(new { error = ex.Message }); }
});

app.MapGet("/api/clusters", (DemoStore store) => Results.Ok(new
{
    clusters = store.Build.Clusters.Select(c => new
    {
        clusterId = c.ClusterId, density = Math.Round(c.Density, 2),
        containsHomeKit = c.ContainsHomeKit,
        members = c.MemberKitIds.Select(id => new
        {
            kitId = id, name = store.Observations.NameOf(id),
            sharedCentimorgans = store.Observations.BestMatch(SyntheticSample.Home, id)?.SharedCentimorgans,
        }).ToArray(),
    }).ToArray(),
    sharedEdges = store.Observations.Matches
        .Where(m => m.KitAId != SyntheticSample.Home && m.KitBId != SyntheticSample.Home)
        .Select(m => new
        {
            a = store.Observations.NameOf(m.KitAId), b = store.Observations.NameOf(m.KitBId),
            sharedCentimorgans = m.SharedCentimorgans,
        }).ToArray(),
}));

app.MapGet("/api/placements", (DemoStore store) => Results.Ok(new
{
    note = "Placed != accepted. Only Approve accepts; only Reject rejects.",
    placements = store.Build.Placements.Select(store.PlacementDto).ToArray(),
    reconstructedKits = store.Review.ReconstructedKits.Count,
}));

app.MapPost("/api/placements/{id}/approve", (string id, DemoStore store) =>
{
    try
    {
        var result = store.Review.Approve(id, "Approved in web UI demo");
        return Results.Ok(new
        {
            placement = store.PlacementDto(result.Placement),
            reconstructedKitsCredited = result.ReconstructedKits.Count,
            note = "Reconstructed kits are virtual — never tested kits.",
        });
    }
    catch (ArgumentException ex) { return Results.NotFound(new { error = ex.Message }); }
});

app.MapPost("/api/placements/{id}/reject", (string id, DemoStore store) =>
{
    try { return Results.Ok(new { placement = store.PlacementDto(store.Review.Reject(id, "Rejected in web UI demo")) }); }
    catch (ArgumentException ex) { return Results.NotFound(new { error = ex.Message }); }
});

app.MapPost("/api/cypher", (CypherRequest req, DemoStore store) =>
{
    if (string.IsNullOrWhiteSpace(req.Query))
        return Results.BadRequest(new { error = "Query is empty." });
    try
    {
        var result = new CypherExecutor(store.Graph).Execute(req.Query);
        return Results.Ok(new
        {
            columns = result.Columns,
            rows = result.Rows.Select(r => r.ToDictionary(kv => kv.Key, kv => kv.Value?.ToString())).ToArray(),
        });
    }
    catch (Exception ex) when (ex is CypherValidationException or FormatException or ArgumentException)
    {
        return Results.BadRequest(new { error = ex.Message, note = "Read-only Cypher subset; writes are rejected." });
    }
});

// AI generate stub: deterministic offline stub, no live LLM/key yet.
// Real provider plugs into IAiCypherGenerator; validation still applies.
app.MapPost("/api/ai/cypher", async (AiRequest req, DemoStore store) =>
{
    if (string.IsNullOrWhiteSpace(req.Question))
        return Results.BadRequest(new { error = "Question is empty." });
    var stub = new StubAiCypherGenerator(q =>
        q.Contains("kit", StringComparison.OrdinalIgnoreCase)
            ? new AiGeneratedCypher(
                "MATCH (p:Person)-[r:TESTED_BY]->(k:Kit) RETURN p.name AS person, k.service AS service, r.isPrimary AS isPrimary, r.linkBasis AS linkBasis LIMIT 50",
                "Tested kits per person across services; primary kit flagged.")
            : q.Contains("adopt", StringComparison.OrdinalIgnoreCase)
            ? new AiGeneratedCypher(
                "MATCH (p:Person)-[r:PARENT_OF]->(c:Person) WHERE r.isLegal = true RETURN p.name AS parent, c.name AS child, r.kind AS kind LIMIT 50",
                "Legal parent links (biological + adoptive + guardian).")
            : q.Contains("proposal", StringComparison.OrdinalIgnoreCase)
              || q.Contains("placement", StringComparison.OrdinalIgnoreCase)
            ? new AiGeneratedCypher(
                "MATCH (p:Proposal) WHERE p.confidence > 0.4 RETURN p.matchKitName AS match, p.tier AS tier, p.state AS state LIMIT 50",
                "Placement proposals above 0.4 confidence; placed is not accepted.")
            : new AiGeneratedCypher(
                "MATCH (p:Person)-[r:PARENT_OF]->(c:Person) WHERE r.isBiological = true RETURN p.name AS parent, c.name AS child LIMIT 50",
                "Biological parent links — the DNA line."));
    var service = new AiCypherService(stub, new CypherExecutor(store.Graph));
    try
    {
        var answer = await service.AskAsync(req.Question);
        return Results.Ok(new
        {
            question = answer.Question, cypher = answer.Cypher,
            explanation = answer.Explanation, provider = "stub (offline, no live LLM wired)",
            columns = answer.Result?.Columns,
            rows = answer.Result?.Rows.Select(r => r.ToDictionary(kv => kv.Key, kv => kv.Value?.ToString())).ToArray(),
        });
    }
    catch (Exception ex) when (ex is CypherValidationException or FormatException or ArgumentException)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
});

// GEDCOM validator + editor: upload streams to a temp file, grouped
// counts + capped examples returned, living names masked. Fix is
// dry-run counts first; download writes a NEW file, original untouched.
static object ValidationDto(GedcomValidationReport report) => new
{
    stats = report.Stats,
    errors = report.Errors,
    warnings = report.Warnings,
    infos = report.Infos,
    totalIssues = report.TotalIssues,
    customTagCounts = report.CustomTagCounts,
    unknownTagCounts = report.UnknownTagCounts,
    rules = report.Rules.Select(r => new
    {
        ruleId = r.RuleId,
        severity = r.Severity.ToString(),
        count = r.Count,
        examples = r.Examples.Select(e => new
        {
            e.LineNumber, e.Xref, e.Message,
        }).ToArray(),
    }).ToArray(),
};

static object FixDto(GedcomFixReport report) => new
{
    dryRun = report.DryRun,
    linesIn = report.LinesIn,
    linesOut = report.LinesOut,
    totalFixes = report.TotalFixes,
    rules = report.Rules.Select(r => new
    {
        ruleId = r.RuleId,
        count = r.Count,
        examples = r.Examples.Select(e => new
        {
            e.LineNumber, e.Message,
        }).ToArray(),
    }).ToArray(),
};

async Task<string?> SaveUpload(HttpRequest request)
{
    if (!request.HasFormContentType) return null;
    var form = await request.ReadFormAsync();
    var file = form.Files.GetFile("file");
    if (file is null || file.Length == 0) return null;
    var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
    if (ext is not (".ged" or ".gedcom" or ".gdz" or ".zip"
                    or ".ftmb" or ".ftm"))
        ext = ".ged";
    var temp = Path.Combine(Path.GetTempPath(),
        $"genealogy-gedcom-{Guid.NewGuid():N}{ext}");
    await using (var stream = File.Create(temp))
        await file.CopyToAsync(stream);
    return temp;
}

app.MapPost("/api/gedcom/validate", async (HttpRequest request) =>
{
    var temp = await SaveUpload(request);
    if (temp is null)
        return Results.BadRequest(new { error = "Upload a GEDCOM file (multipart form, field 'file')." });
    try
    {
        var form = await request.ReadFormAsync();
        bool On(string name) => form[name].ToString() != "false";
        using var password = ZipPassword.FromString(
            form["password"].ToString());
        if (Path.GetExtension(temp).Equals(".ftm",
                StringComparison.OrdinalIgnoreCase))
        {
            // Bare .ftm: probe report, not a GEDCOM validation.
            var probe = FtmProbe.ProbeFile(temp, password);
            return Results.Ok(new
            {
                ftmProbe = DemoStore.FtmProbeDto(probe),
                note = "Bare .ftm tree file — probe only. Export "
                    + "GEDCOM from FTM to validate/import.",
            });
        }
        var report = new GedcomStreamValidator().ValidateFile(temp,
            new GedcomValidationOptions
            {
                Structure = On("structure"),
                Tags = On("tags"),
                Pointers = On("pointers"),
                Dates = On("dates"),
                Duplicates = On("duplicates"),
                Header = On("header"),
            }, password);
        return Results.Ok(ValidationDto(report));
    }
    catch (Exception ex) when (ex is EncryptedZipException
                                   or InvalidDataException)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
    finally { if (File.Exists(temp)) File.Delete(temp); }
}).DisableAntiforgery();

app.MapPost("/api/gedcom/fix", async (HttpRequest request) =>
{
    var temp = await SaveUpload(request);
    if (temp is null)
        return Results.BadRequest(new { error = "Upload a GEDCOM file (multipart form, field 'file')." });
    var fixedExt = Path.GetExtension(temp).Equals(".gdz",
        StringComparison.OrdinalIgnoreCase) ? ".gdz" : ".ged";
    var fixedPath = Path.Combine(Path.GetTempPath(),
        $"genealogy-gedcom-fixed-{Guid.NewGuid():N}{fixedExt}");
    try
    {
        var form = await request.ReadFormAsync();
        bool On(string name) => form[name].ToString() != "false";
        var stripTags = form["stripTags"].ToString()
            .Split(',', StringSplitOptions.RemoveEmptyEntries
                | StringSplitOptions.TrimEntries)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var options = new GedcomFixOptions
        {
            TrimTrailingSpaces = On("trimTrailingSpaces"),
            RemoveBlankLines = On("removeBlankLines"),
            SplitLongLines = On("splitLongLines"),
            FixLevelJumps = On("fixLevelJumps"),
            AddMissingTrlr = On("addMissingTrlr"),
            RemoveIdenticalDuplicateRecords = On("removeDuplicates"),
            NormalizeDates = On("normalizeDates"),
            StripInvalidCharacters = On("stripInvalidCharacters"),
            FixReciprocity = On("fixReciprocity"),
            StripTags = stripTags,
        };
        var download = form["download"].ToString()
            .Equals("true", StringComparison.OrdinalIgnoreCase);
        using var password = ZipPassword.FromString(
            form["password"].ToString());
        var validator = new GedcomStreamValidator();
        var before = validator.ValidateFile(temp, password: password);
        var fix = new GedcomFixer().FixFile(temp, fixedPath, options,
            dryRun: !download, password);
        if (download)
        {
            var bytes = await File.ReadAllBytesAsync(fixedPath);
            return Results.File(bytes, "application/octet-stream",
                "fixed" + fixedExt);
        }
        // Dry run: also fix to temp to report before/after, then delete.
        new GedcomFixer().FixFile(temp, fixedPath, options,
            password: password);
        var after = validator.ValidateFile(fixedPath);
        return Results.Ok(new
        {
            fix = FixDto(fix),
            before = ValidationDto(before),
            after = ValidationDto(after),
            inputWasEncrypted = fix.InputWasEncrypted,
            note = "Dry run — nothing downloaded. Download writes a new fixed file (.gdz keeps media); your original is never overwritten."
                + (fix.InputWasEncrypted
                    ? " Input was password-protected; the fixed output is PLAIN, not re-protected."
                    : ""),
        });
    }
    catch (Exception ex) when (ex is EncryptedZipException
                                   or InvalidDataException)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
    finally
    {
        if (File.Exists(temp)) File.Delete(temp);
        if (File.Exists(fixedPath)) File.Delete(fixedPath);
    }
}).DisableAntiforgery();

// FTM probe: .ftmb inventory / .ftm SQLite read-only probe.
// Report only — never imports, never writes the FTM file.
app.MapPost("/api/ftm/probe", async (HttpRequest request) =>
{
    if (!request.HasFormContentType)
        return Results.BadRequest(new { error = "Upload an .ftm/.ftmb file (multipart form, field 'file')." });
    var form = await request.ReadFormAsync();
    var file = form.Files.GetFile("file");
    if (file is null || file.Length == 0)
        return Results.BadRequest(new { error = "Choose an .ftm/.ftmb file first." });
    await using var buffer = new MemoryStream();
    await file.CopyToAsync(buffer);
    using var password = ZipPassword.FromString(form["password"].ToString());
    try
    {
        var probe = FtmProbe.ProbeBytes(
            buffer.ToArray(), file.FileName, password);
        return Results.Ok(new { ftmProbe = DemoStore.FtmProbeDto(probe) });
    }
    catch (Exception ex) when (ex is EncryptedZipException
                                   or InvalidDataException)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
}).DisableAntiforgery();

// Vendor-direct import: TMG zip, RootsMagic .rmtree, FH GEDCOM 7,
// FTM .ftm/.ftmb. Preview counts/loss first; confirm installs.
app.MapPost("/api/vendor/import/preview", async (HttpRequest request, DemoStore store) =>
{
    if (!request.HasFormContentType)
        return Results.BadRequest(new { error = "Upload a vendor file (multipart form, field 'file')." });
    var form = await request.ReadFormAsync();
    var file = form.Files.GetFile("file");
    if (file is null || file.Length == 0)
        return Results.BadRequest(new { error = "Choose a vendor file first; current tree unchanged." });
    if (file.Length > VendorImportService.MaxFileBytes)
        return Results.BadRequest(new { error = $"File exceeds {VendorImportService.MaxFileBytes} byte vendor import limit; current tree unchanged." });
    VendorKind? vendor = Enum.TryParse<VendorKind>(
        form["vendor"].ToString(), ignoreCase: true, out var parsed)
        ? parsed : null;
    await using var buffer = new MemoryStream();
    await file.CopyToAsync(buffer);
    using var password = ZipPassword.FromString(form["password"].ToString());
    try
    {
        var preview = store.VendorImport.Preview(
            buffer.ToArray(), file.FileName, vendor, password);
        return Results.Ok(DemoStore.VendorImportPreviewDto(preview));
    }
    catch (ArgumentException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
}).DisableAntiforgery();

app.MapPost("/api/vendor/import/{previewId}/confirm",
    (string previewId, DemoStore store) =>
    {
        try
        {
            var result = store.ConfirmVendorImport(previewId);
            return Results.Ok(new
            {
                vendor = result.Vendor.ToString(),
                fileName = result.FileName,
                people = result.InstalledTree.People.Count,
                families = result.InstalledTree.Families.Count,
                loss = result.Loss.Select(l => new
                {
                    category = l.Category, count = l.Count,
                    detail = l.Detail,
                }).ToArray(),
                notes = result.Notes.ToArray(),
                tree = store.RealTreeDto(),
            });
        }
        catch (ArgumentException ex)
        {
            return Results.NotFound(new { error = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return Results.BadRequest(new { error = ex.Message });
        }
    });

app.MapPost("/api/vendor/import/{previewId}/cancel",
    (string previewId, DemoStore store) =>
        store.VendorImport.Cancel(previewId)
            ? Results.Ok(new { cancelled = true, note = "Preview discarded; current tree unchanged." })
            : Results.NotFound(new { error = "Unknown or already-used vendor import preview." }));

// Genogram (full professional symbols/lines + DNA matching overlay).
// Cards and symbols are complementary: combined mode is first-class.
// Synthetic fictional demo document; living masked by default.
static (GenogramDocument Doc, Guid Focus, GenogramOptions Options) GenogramRequest(
    string? focus, string? emotional, string? medical, string? households,
    string? dna, string? clusters, string? maskLiving, string? theme,
    string? mode, string? match, string? person)
{
    var doc = SyntheticGenogram.Build();
    var focusId = SyntheticGenogram.Index;
    if (Guid.TryParse(focus, out var fg) && doc.Person(fg) is not null)
        focusId = fg;
    else if (!string.IsNullOrWhiteSpace(focus))
        focusId = doc.People.FirstOrDefault(p =>
            p.Name.Contains(focus, StringComparison.OrdinalIgnoreCase))?.Id ?? focusId;
    bool On(string? v, bool fallback) => v switch
    {
        null or "" => fallback,
        _ => v.Equals("true", StringComparison.OrdinalIgnoreCase),
    };
    var options = new GenogramOptions(
        ShowEmotionalLines: On(emotional, true),
        ShowMedical: On(medical, true),
        ShowHouseholds: On(households, true),
        MaskLiving: On(maskLiving, true),
        DarkTheme: !string.Equals(theme, "light", StringComparison.OrdinalIgnoreCase),
        ShowDna: On(dna, true),
        ShowClusters: On(clusters, false),
        SelectedMatchId: Guid.TryParse(match, out var mg) ? mg : null,
        SelectedPersonId: Guid.TryParse(person, out var pg) ? pg : null,
        DisplayMode: Enum.TryParse<GenogramDisplayMode>(mode, true, out var dm)
            ? dm : GenogramDisplayMode.Combined);
    return (doc, focusId, options);
}

app.MapGet("/api/genogram", (string? focus, string? emotional, string? medical,
    string? households, string? dna, string? clusters, string? maskLiving,
    string? theme, string? mode, string? match, string? person) =>
{
    var (doc, focusId, options) = GenogramRequest(focus, emotional, medical,
        households, dna, clusters, maskLiving, theme, mode, match, person);
    var layout = GenogramLayout.Layout(doc, focusId, options);
    bool Masked(GenogramPerson p) => options.MaskLiving && p.IsLiving;
    string NameOf(Guid id) => doc.Person(id) is { } p
        ? Masked(p) ? "Living" : p.Name : id.ToString();
    var selected = options.SelectedMatchId is { } sm
        ? doc.Dna?.Matches.FirstOrDefault(m => m.Id == sm) : null;
    return Results.Ok(new
    {
        note = "Synthetic fictional genogram. Cards and symbols are complementary — combined mode default. Living masked by default.",
        title = options.MaskLiving
            ? doc.People.Where(p => p.IsLiving).Aggregate(doc.Title,
                (s, p) => s.Replace(p.Name, "Living",
                    StringComparison.OrdinalIgnoreCase))
            : doc.Title,
        focusId,
        displayMode = options.DisplayMode.ToString(),
        people = doc.People.Select(p => new
        {
            id = p.Id, name = NameOf(p.Id), gender = p.Gender.ToString(),
            birthYear = Masked(p) ? null : p.BirthYear,
            deathYear = p.DeathYear, living = p.IsLiving,
            indexPerson = p.IsIndexPerson,
            lifeStatus = p.LifeStatus.ToString(),
            placement = p.Placement.ToString(),
            generation = layout.Of(p.Id)?.Generation,
            x = layout.Of(p.Id)?.X, y = layout.Of(p.Id)?.Y,
            kits = (doc.Dna?.KitsFor(p.Id) ?? []).Select(k => new
            {
                kitId = Masked(p) ? null : (Guid?)k.KitId,
                service = k.Service, color = k.ServiceColor,
                reconstructed = k.IsReconstructed,
                coveragePercent = k.CoveragePercent,
                label = k.Label,
            }).ToArray(),
            conditions = Masked(p) ? [] : doc.Medical
                .Where(c => c.PersonId == p.Id)
                .Select(c => new { c.Condition, pattern = c.Pattern.ToString(), c.AgeAtOnset }).ToArray(),
        }).ToArray(),
        unions = doc.Unions.Select(u => new
        {
            id = u.Id, partnerA = u.PartnerA, partnerB = u.PartnerB,
            kind = u.Kind.ToString(), u.StartYear, u.EndYear,
        }).ToArray(),
        emotionalLines = doc.Emotional.Select(e => new
        {
            id = e.Id, fromId = e.FromId, toId = e.ToId,
            kind = e.Kind.ToString(), directed = e.IsDirected,
        }).ToArray(),
        medicalLegend = doc.MedicalLegend().Select(l => new
        {
            pattern = l.Pattern.ToString(), condition = l.Condition,
        }).ToArray(),
        households = doc.HouseholdList.Select(h => new
        {
            id = h.Id, label = h.Label, memberIds = h.MemberIds.ToArray(),
        }).ToArray(),
        birthEvents = doc.Births.Select(b => new
        {
            id = b.Id, childIds = b.ChildIds.ToArray(),
            zygosity = b.Zygosity.ToString(), label = b.Label,
        }).ToArray(),
        matches = (doc.Dna?.Matches ?? []).Select(m => new
        {
            id = m.Id, personA = m.PersonA, personB = m.PersonB,
            nameA = NameOf(m.PersonA), nameB = NameOf(m.PersonB),
            kitA = m.KitA, kitB = m.KitB,
            sharedCentimorgans = m.SharedCentimorgans, segments = m.Segments,
            status = m.Status.ToString(), statusColor = m.StatusColor,
            placedRelationship = m.PlacedRelationship, isHalf = m.IsHalf,
            expectedCmLow = m.ExpectedCmLow, expectedCmHigh = m.ExpectedCmHigh,
            fitVerdict = m.FitVerdict, label = m.Label,
            sharedMatchCount = m.SharedMatchCount, clusterId = m.ClusterId,
            mrca = new[] { m.MrcaPartnerA, m.MrcaPartnerB }
                .Where(x => x is not null)
                .Select(x => new { id = x!.Value, name = NameOf(x.Value) }).ToArray(),
            path = (m.PathPersonIds ?? [])
                .Select(id => new { id, name = NameOf(id) }).ToArray(),
        }).ToArray(),
        selectedMatch = selected is null ? null : new
        {
            id = selected.Id, label = selected.Label,
            fitVerdict = selected.FitVerdict,
            pathNames = (selected.PathPersonIds ?? []).Select(NameOf).ToArray(),
            mrcaNames = new[] { selected.MrcaPartnerA, selected.MrcaPartnerB }
                .Where(x => x is not null).Select(x => NameOf(x!.Value)).ToArray(),
        },
        svg = GenogramSvg.Render(doc, focusId, options),
    });
});

app.MapGet("/api/genogram.svg", (string? focus, string? emotional, string? medical,
    string? households, string? dna, string? clusters, string? maskLiving,
    string? theme, string? mode, string? match, string? person) =>
{
    var (doc, focusId, options) = GenogramRequest(focus, emotional, medical,
        households, dna, clusters, maskLiving, theme, mode, match, person);
    return Results.File(
        System.Text.Encoding.UTF8.GetBytes(GenogramSvg.Render(doc, focusId, options)),
        "image/svg+xml", "genogram.svg");
});

// GEDmatch segment importer: export files project author downloads for kits he
// controls. No scraping, no unofficial API, never raw genotype data.
app.MapGet("/api/gedmatch", (DemoStore store, string? kitA, string? kitB) =>
    Results.Ok(store.GedmatchDto(kitA, kitB)));

app.MapPost("/api/gedmatch/import/preview", async (HttpRequest request, DemoStore store) =>
{
    if (!request.HasFormContentType)
        return Results.BadRequest(new { error = "Upload a GEDmatch export file (multipart form, field 'file')." });
    var form = await request.ReadFormAsync();
    var file = form.Files.GetFile("file");
    if (file is null || file.Length == 0)
        return Results.BadRequest(new { error = "Choose a GEDmatch export first; nothing imported." });
    await using var buffer = new MemoryStream();
    await file.CopyToAsync(buffer);
    var kind = Enum.TryParse<GedmatchExportKind>(
        form["kind"].ToString(), ignoreCase: true, out var parsed)
        ? parsed : GedmatchExportKind.Unknown;
    var consent = DnaConsentScope.PlacementWork;
    if (form["segmentExchange"].ToString() == "true")
        consent |= DnaConsentScope.SegmentExchange;
    try
    {
        var preview = GedmatchImporter.Preview(
            buffer.ToArray(), file.FileName,
            form["homeKit"].ToString() is { Length: > 0 } hk ? hk : null,
            kind, consent, DateTimeOffset.UtcNow);
        store.Gedmatch.Stage(preview);
        return Results.Ok(DemoStore.GedmatchPreviewDto(preview));
    }
    catch (InvalidDataException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
}).DisableAntiforgery();

app.MapPost("/api/gedmatch/import/{previewId}/confirm",
    (string previewId, DemoStore store) =>
    {
        try
        {
            var r = store.Gedmatch.Confirm(previewId);
            return Results.Ok(new
            {
                matchesAdded = r.MatchesAdded,
                segmentsAdded = r.SegmentsAdded,
                segmentsDuplicate = r.SegmentsDuplicate,
                triangulationGroups = r.TriangulationGroups,
                notes = r.Notes,
                gedmatch = store.GedmatchDto(null, null),
            });
        }
        catch (ArgumentException ex)
        {
            return Results.NotFound(new { error = ex.Message });
        }
    });

app.MapPost("/api/gedmatch/import/{previewId}/cancel",
    (string previewId, DemoStore store) =>
        store.Gedmatch.Cancel(previewId)
            ? Results.Ok(new { cancelled = true, note = "Preview discarded; nothing imported." })
            : Results.NotFound(new { error = "Unknown or already-used GEDmatch import preview." }));

app.MapGet("/api/gedmatch/frex", (DemoStore store) =>
{
    var jsonl = FrexSegmentExchange.ExportJsonl(
        store.Gedmatch.Segments, store.Gedmatch.Matches);
    var issues = FrexSegmentExchange.Validate(jsonl);
    return issues.Count > 0
        ? Results.BadRequest(new { error = "FREX validation failed.", issues })
        : Results.File(System.Text.Encoding.UTF8.GetBytes(jsonl),
            "application/x-ndjson", "segments.frex.jsonl");
});

// Assertion workbench + FAN + cemetery + forensic mode (2026-12-31).
// Elias Hartwell fixture; cemetery rows synthetic demo.
app.MapGet("/api/workbench", (bool? forensic) =>
{
    var (wb, fan, cemetery) = SyntheticWorkbenchFixture.Build();
    var card = wb.Card(SyntheticWorkbenchFixture.Elias, "Elias Nathan Hartwell");
    var settings = new ForensicSettings(Enabled: forensic ?? false,
        Team: new Dictionary<string, TeamRole> { ["Project author"] = TeamRole.LeadReviewer });
    return Results.Ok(new
    {
        note = "One birth, one death on card; assertions/conflicts/negative evidence underneath. Cemetery demo synthetic.",
        forensicEnabled = settings.Enabled,
        noCredentialClaim = ForensicSettings.NoCredentialClaim,
        card = new
        {
            card.PersonId, name = card.MaskedName,
            conclusions = card.Conclusions.Values.Select(c => new
            {
                predicate = c.Predicate.ToString(), c.Value,
                strength = c.Strength.ToString(), c.Score, c.RunnerUpScore, c.HasConflict,
            }).ToArray(),
        },
        conflicts = wb.Conflicts(SyntheticWorkbenchFixture.Elias).Select(x => new
        {
            predicate = x.Predicate.ToString(),
            values = x.Values.Select(v => new { v.Value, v.Score, v.Reasons }).ToArray(),
        }).ToArray(),
        dna = wb.Dna.Select(d => new { d.HypothesisValue, d.Aligned, d.MatchCount, d.MinCm, d.MaxCm, weakLowCm = d.IsWeakLowCm, label = d.Label, d.Note }).ToArray(),
        negative = wb.Negative.Select(n => new { n.AgainstValue, n.SearchedWhat, n.Repository, searchedOn = n.SearchedOn.ToString("yyyy-MM-dd"), n.ExpectedIfTrue, n.Thoroughness }).ToArray(),
        fan = fan.Cluster(SyntheticWorkbenchFixture.Elias).Select(l => new
        {
            relation = l.Relation.ToString(), l.OtherName, l.Place, placeGuid = l.PlaceGuid, l.FromYear, l.ToYear, l.Evidence, l.Confidence,
        }).ToArray(),
        cemetery = cemetery.Adjacency("synthetic-a").Select(a => new
        {
            other = a.B.PersonName, a.B.Cemetery, cemeteryPlaceGuid = a.B.CemeteryPlaceGuid, a.B.Section, a.B.Lot, a.B.Plot,
            a.Basis, a.Confidence, a.B.SextonRecord,
        }).ToArray(),
        checklist = ForensicReport.Checklist(wb, SyntheticWorkbenchFixture.Elias, settings, true, true),
    });
});

app.MapGet("/api/workbench/report", (bool? forensic) =>
{
    var (wb, fan, _) = SyntheticWorkbenchFixture.Build();
    var settings = new ForensicSettings(Enabled: forensic ?? true,
        Team: new Dictionary<string, TeamRole> { ["Project author"] = TeamRole.LeadReviewer });
    var md = ForensicReport.Build(wb, fan, SyntheticWorkbenchFixture.Elias,
        "Elias Nathan Hartwell", settings, "Project author", consentOnFile: true, custodyLogged: true);
    return Results.File(System.Text.Encoding.UTF8.GetBytes(md), "text/markdown", "synthetic-workbench-report.md");
});

// Location database layer: ONE shared store with frex-places CLI.
// Reads load fresh from FrexStore every request (no stale copy, no
// divergence); demo seed only when store has no places yet.
PlaceDatabase LoadPlacesShared(FrexStore store, out bool seededDemo)
{
    var db = store.LoadPlaces();
    seededDemo = db.Count == 0;
    if (!seededDemo) return db;
    db = PlaceDemo.Build();
    store.SavePlaces(db); // stable GUIDs, shared with frex-places
    return db;
}
app.MapGet("/api/places", (string? q, int? year, FrexStore store) =>
{
    var db = LoadPlacesShared(store, out _);
    var rows = string.IsNullOrWhiteSpace(q) ? db.All.ToList() : db.Search(q, year).ToList();
    return Results.Ok(new
    {
        note = "Reference base + local overlay; local never overwritten upstream. Demo ids synthetic.",
        count = db.Count, local = db.LocalCount,
        places = rows.Select(p => new
        {
            guid = p.Guid, name = p.NameAsOf(year), kind = p.Kind.ToString(),
            layer = p.Layer.ToString(), formatted = p.Format(year),
            lat = p.Latitude, lon = p.Longitude,
            alternates = p.Names.Select(n => n.Name).ToArray(),
            refs = p.Refs.Select(r => $"{r.System}:{r.Id}").ToArray(),
        }).ToArray(),
    });
});
app.MapGet("/api/places/standardize", (string q, int? year, FrexStore store) =>
{
    var db = LoadPlacesShared(store, out _);
    var hit = db.Standardize(q, year);
    return hit is null ? Results.NotFound(new { q, standardized = (string?)null })
        : Results.Ok(new { q, guid = hit.Value.Place.Guid, standardized = hit.Value.Standardized });
});

app.MapGet("/api/places/frex", (bool? localOnly, FrexStore store) =>
{
    var db = LoadPlacesShared(store, out _);
    var jsonl = FrexPlaces.ExportJsonl(db,
        localOnly == true ? FrexPlaceScope.LocalOnly : FrexPlaceScope.Full, "Project author");
    return Results.File(System.Text.Encoding.UTF8.GetBytes(jsonl),
        "application/x-ndjson", "places.frex.jsonl");
});

// Fast bulk place management: paged search, dedupe/merge preview,
// batch standardize, container tree/open (person-card GUID link).
app.MapGet("/api/places/page", (string? q, int? skip, int? take, int? year, FrexStore store) =>
{
    var db = LoadPlacesShared(store, out _);
    var page = Genealogy.Graph.Places.PlaceBulk.SearchPaged(
        db, q, skip ?? 0, take ?? 100, year);
    return Results.Ok(new
    {
        total = page.Total, skip = page.Skip, take = page.Take, hasMore = page.HasMore,
        items = page.Items.Select(p => new
        {
            guid = p.Guid, name = p.Name, kind = p.Kind.ToString(),
            formatted = db.FormatFull(p.Guid, year),
            parentPlaceGuid = p.ParentPlaceGuid,
            address = p.Address?.Display(), // private masked
            originalWording = p.OriginalWording,
        }).ToArray(),
    });
});
app.MapGet("/api/places/{guid:guid}/open", (Guid guid, FrexStore store) =>
{
    var db = LoadPlacesShared(store, out _);
    var view = db.Open(guid);
    return view is null ? Results.NotFound()
        : Results.Ok(new
        {
            guid = view.Place.Guid, name = view.Place.Name,
            kind = view.Place.Kind.ToString(),
            formatted = db.FormatFull(guid),
            path = view.Path.Select(p => new { p.Guid, p.Name }).ToArray(),
            children = view.Children.Select(p => new
                { p.Guid, p.Name, kind = p.Kind.ToString() }).ToArray(),
            descendants = view.Descendants.Count,
            media = view.Media.Select(m => new
                { kind = m.Kind.ToString(), m.Uri, m.Title }).ToArray(),
            address = view.Place.Address?.Display(),
            originalWording = view.Place.OriginalWording,
        });
});
app.MapGet("/api/places/tree", (FrexStore store) =>
{
    var db = LoadPlacesShared(store, out _);
    return Results.Ok(Genealogy.Graph.Places.PlaceBulk.ContainerTree(db)
        .Select(r => new
        {
            guid = r.Place.Guid, name = r.Place.Name,
            kind = r.Place.Kind.ToString(), depth = r.Depth,
            childCount = r.ChildCount, path = r.Path,
        }).ToArray());
});
app.MapGet("/api/places/dedupe", (FrexStore store) =>
{
    var db = LoadPlacesShared(store, out _);
    return Results.Ok(Genealogy.Graph.Places.PlaceBulk.DedupeCandidates(db)
        .Select(c => new
        {
            score = c.Score, reasons = c.Reasons,
            a = new { c.A.Guid, formatted = db.FormatFull(c.A.Guid) },
            b = new { c.B.Guid, formatted = db.FormatFull(c.B.Guid) },
        }).ToArray());
});
app.MapPost("/api/places/batch-standardize", (string[] typed, FrexStore store) =>
{
    var db = LoadPlacesShared(store, out _);
    return Results.Ok(Genealogy.Graph.Places.PlaceBulk
        .BatchStandardize(db, typed)
        .Select(i => new { i.Typed, i.Guid, i.Standardized, i.Resolved })
        .ToArray());
});

// Person/event location editing in main program, same shared store:
// edit place once by GUID; assign event place GUID on person card.
app.MapPut("/api/places/{guid:guid}", (Guid guid, PlaceEditRequest req, FrexStore store) =>
{
    var revision = store.PlacesRevision;
    var db = LoadPlacesShared(store, out var seeded);
    var place = db.ByGuid(guid);
    if (place is null) return Results.NotFound(new { guid });
    var edited = place with
    {
        Name = string.IsNullOrWhiteSpace(req.Name) ? place.Name : req.Name.Trim(),
        Kind = Enum.TryParse<PlaceKind>(req.Kind, true, out var kind) ? kind : place.Kind,
        ParentPlaceGuid = req.ParentPlaceGuid ?? place.ParentPlaceGuid,
        OriginalWording = req.OriginalWording ?? place.OriginalWording,
        Privacy = Enum.TryParse<PlacePrivacy>(req.Privacy, true, out var pv) ? pv : place.Privacy,
        Address = req.Street is null && req.PostalCode is null ? place.Address
            : new PlaceAddress(req.Street, req.Unit, req.PostalCode,
                req.OriginalWording,
                Enum.TryParse<PlacePrivacy>(req.AddressPrivacy, true, out var ap)
                    ? ap : PlacePrivacy.LivingPrivate),
        Latitude = req.Latitude ?? place.Latitude,
        Longitude = req.Longitude ?? place.Longitude,
    };
    if (req.Latitude is not null && req.Longitude is not null)
        edited = edited with
        {
            CoordinateAssertions = edited.Coordinates.Append(
                new CoordinateAssertion(req.Latitude.Value, req.Longitude.Value,
                    CoordinatePrecision.Place, "main program edit",
                    DateTimeOffset.UtcNow, "main program")).ToList(),
        };
    db.Replace(edited);
    var issues = db.ValidateContainers();
    if (issues.Count > 0) return Results.BadRequest(new { issues });
    try { store.SavePlaces(db, store.PlacesRevision); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
    return Results.Ok(new
    {
        guid, formatted = db.FormatFull(guid), seededDemo = seeded,
        revision = store.PlacesRevision,
    });
});
app.MapPost("/api/places", (PlaceEditRequest req, FrexStore store) =>
{
    if (string.IsNullOrWhiteSpace(req.Name))
        return Results.BadRequest(new { error = "name required" });
    var revision = store.PlacesRevision;
    var db = LoadPlacesShared(store, out var seeded);
    var place = db.AddLocal(req.Name.Trim(),
        Enum.TryParse<PlaceKind>(req.Kind, true, out var kind) ? kind : PlaceKind.Other,
        req.County, req.State, req.Country, req.Latitude, req.Longitude,
        parentPlaceGuid: req.ParentPlaceGuid,
        originalWording: req.OriginalWording);
    try { store.SavePlaces(db, store.PlacesRevision); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
    return Results.Ok(new { guid = place.Guid, formatted = db.FormatFull(place.Guid) });
});
app.MapPost("/api/people/{personId}/events/{role}/place",
    (string personId, string role, EventPlaceRequest req, FrexStore store) =>
{
    var db = LoadPlacesShared(store, out _);
    if (db.ByGuid(req.PlaceGuid) is null)
        return Results.NotFound(new { req.PlaceGuid });
    var link = store.AssignEventPlace(personId, role, req.PlaceGuid);
    return Results.Ok(new
    {
        link.PersonId, link.Role, link.PlaceGuid,
        formatted = db.FormatFull(req.PlaceGuid),
    });
});
app.MapGet("/api/people/{personId}/places", (string personId, FrexStore store) =>
{
    var db = LoadPlacesShared(store, out _);
    return Results.Ok(store.LoadPersonPlaceLinks()
        .Where(l => l.PersonId == personId)
        .Select(l => new
        {
            l.Role, l.PlaceGuid, formatted = db.FormatFull(l.PlaceGuid),
        }).ToArray());
});

// Event location edit propagation (FTM-style, preview-first): edit
// at one event, list every matching use + near variants with
// investigation warnings, apply per-item / all-exact / none.
static List<EventPlaceUse> UsesFrom(FrexStore store, EventEditRequest req)
    => req.Uses is { Length: > 0 } supplied
        ? supplied.Select(u => new EventPlaceUse(
            u.Id, u.PersonId, u.Role, u.PersonName, u.Year, u.PlaceGuid,
            u.TypedPlace, u.OriginalWording, null, u.Latitude, u.Longitude)).ToList()
        : store.LoadPersonPlaceLinks().Select(l => new EventPlaceUse(
            $"{l.PersonId}:{l.Role}", l.PersonId, l.Role, PlaceGuid: l.PlaceGuid)).ToList();
static object PreviewPayload(PlaceDatabase db, PropagationPreview preview) => new
{
    sourceUseId = preview.SourceUseId, isFieldEdit = preview.IsFieldEdit,
    correctedPlaceGuid = preview.CorrectedPlace.Guid,
    correctedFormatted = db.FormatFull(preview.CorrectedPlace.Guid),
    exactCount = preview.ExactCount, variantCount = preview.VariantCount,
    warningCount = preview.WarningCount,
    items = preview.Items.Select(i => new
    {
        useId = i.Use.Id, i.Use.PersonId, i.Use.PersonName, i.Use.Role,
        i.Use.Year, match = i.Match.ToString(), i.MatchReason,
        i.Before, i.After, i.DefaultSelected,
        warnings = i.Warnings.Select(w => new
        {
            w.Code, severity = w.Severity.ToString(), w.Message,
            w.Guidance, w.RelatedPlaceGuids, w.DistanceKm,
        }).ToArray(),
    }).ToArray(),
};
app.MapPost("/api/places/event-edit/preview",
    (EventEditRequest req, FrexStore store) =>
{
    var db = LoadPlacesShared(store, out _);
    var corrected = db.ByGuid(req.NewPlaceGuid);
    if (corrected is null) return Results.NotFound(new { req.NewPlaceGuid });
    try
    {
        var preview = PlacePropagation.Preview(
            db, UsesFrom(store, req), req.SourceUseId, corrected);
        return Results.Ok(PreviewPayload(db, preview));
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});
app.MapPost("/api/places/event-edit/apply",
    (EventEditRequest req, FrexStore store) =>
{
    var db = LoadPlacesShared(store, out _);
    var corrected = db.ByGuid(req.NewPlaceGuid);
    if (corrected is null) return Results.NotFound(new { req.NewPlaceGuid });
    var uses = UsesFrom(store, req);
    try
    {
        var preview = PlacePropagation.Preview(db, uses, req.SourceUseId, corrected);
        var selection = Enum.TryParse<PropagationSelection>(
            req.Selection, true, out var sel) ? sel : PropagationSelection.PerItem;
        var report = PlacePropagation.Apply(db, uses, preview, selection,
            req.SelectedUseIds);
        // Persist place changes (legacy split) + updated event links.
        try { store.SavePlaces(db, store.PlacesRevision); }
        catch (InvalidOperationException ex)
        { return Results.Conflict(new { error = ex.Message }); }
        store.SavePersonPlaceLinks(report.UpdatedUses
            .Where(u => u.PlaceGuid is not null)
            .Select(u => new PersonPlaceLink(u.PersonId, u.PlaceGuid!.Value, u.Role)));
        return Results.Ok(new
        {
            report.Summary, report.UpdatedUseIds, report.HeldUseIds,
            report.LegacyPlaceGuid, revision = store.PlacesRevision,
        });
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
});
app.MapGet("/api/places/{guid:guid}/investigate",
    (Guid guid, int? year, string? typed, double? lat, double? lon, FrexStore store) =>
{
    var db = LoadPlacesShared(store, out _);
    var place = db.ByGuid(guid);
    if (place is null) return Results.NotFound(new { guid });
    var use = new EventPlaceUse("investigate", "", "event",
        Year: year, PlaceGuid: guid, TypedPlace: typed,
        Latitude: lat, Longitude: lon);
    return Results.Ok(PlacePropagation.Investigate(db, use, place)
        .Select(w => new
        {
            w.Code, severity = w.Severity.ToString(), w.Message,
            w.Guidance, w.RelatedPlaceGuids, w.DistanceKm,
        }).ToArray());
});

// Ancestry multi-kit import: JSON batch, one file per kit (CSV/TSV
// content), preview -> confirm/cancel. GUID-keyed, never name-merged;
// confirmed observations persist and feed the blind builder.
app.MapGet("/api/ancestry/kits", (DemoStore store) => Results.Ok(new
{
    kits = store.Ancestry.Store.Kits.Select(k => new
    {
        kitId = k.KitId, name = k.KitName, home = k.IsHomeKit,
        meta = store.Ancestry.Store.KitMeta(k.KitId),
    }).ToArray(),
    matches = store.Ancestry.Store.Matches.Count,
    sharedMatches = store.Ancestry.Store.SharedMatches.Count,
    note = "Observations only; no scraping, never raw DNA.",
}));
app.MapPost("/api/ancestry/import/preview",
    (AncestryImportRequest req, DemoStore store) =>
    {
        if (req.Files is null || req.Files.Length == 0)
            return Results.BadRequest(new
                { error = "Send files: [{fileName, content, homeKitId, ownerName, managerName, permission, control}]." });
        try
        {
            var inputs = req.Files.Select(f => new AncestryKitFileInput(
                f.FileName, f.Content, f.HomeKitId, f.HomeKitName,
                f.OwnerPersonId, f.OwnerName, f.ManagerId, f.ManagerName,
                Enum.TryParse<KitPermission>(f.Permission, true, out var perm)
                    ? perm : KitPermission.ViewOnly,
                Enum.TryParse<KitControl>(f.Control, true, out var ctrl)
                    ? ctrl : KitControl.MatchOnly,
                f.MakePrimary)).ToList();
            return Results.Ok(store.Ancestry.Preview(inputs, req.AccessorPersonId));
        }
        catch (ArgumentException ex)
        { return Results.BadRequest(new { error = ex.Message }); }
    }).DisableAntiforgery();
app.MapPost("/api/ancestry/import/{previewId}/confirm",
    async (string previewId, HttpRequest request, DemoStore store) =>
    {
        Dictionary<Guid, KitImportDecision>? decisions = null;
        if (request.ContentLength > 0)
        {
            var body = await request.ReadFromJsonAsync<AncestryConfirmRequest>();
            decisions = body?.Decisions?.ToDictionary(
                kv => Guid.Parse(kv.Key),
                kv => Enum.TryParse<KitImportDecision>(kv.Value, true, out var d)
                    ? d : KitImportDecision.Later);
        }
        try { return Results.Ok(store.Ancestry.Confirm(previewId, decisions)); }
        catch (ArgumentException ex)
        { return Results.NotFound(new { error = ex.Message }); }
        catch (InvalidOperationException ex)
        { return Results.BadRequest(new { error = ex.Message }); }
    }).DisableAntiforgery();
app.MapPost("/api/ancestry/import/{previewId}/cancel",
    (string previewId, DemoStore store) => store.Ancestry.Cancel(previewId)
        ? Results.Ok(new { cancelled = true, note = "Preview discarded; nothing imported." })
        : Results.NotFound(new { error = "Unknown or already-used import preview." }))
    .DisableAntiforgery();
app.MapGet("/api/ancestry/blind-build/{homeKitId:guid}",
    (Guid homeKitId, DemoStore store) =>
    {
        var build = store.Ancestry.BuildBlind(homeKitId);
        return Results.Ok(new
        {
            homeKitId,
            clusters = build.Clusters.Count,
            placements = build.Placements.Count,
            note = "Blind proposals only; placed != accepted.",
        });
    });

// Manual data entry: first person, their kits, kit access, and the
// per-kit import offers those access records produce.
app.MapGet("/api/people/manual", (DemoStore store) => Results.Ok(new
{
    people = store.ManualEntry.People.ToArray(),
    access = store.ManualEntry.AccessRecords.ToArray(),
}));
app.MapPost("/api/people/manual", (ManualPersonInput input, DemoStore store,
    FrexStore frex) =>
{
    try
    {
        var places = LoadPlacesShared(frex, out _);
        return Results.Ok(store.ManualEntry.CreatePerson(input, places));
    }
    catch (ArgumentException ex)
    { return Results.BadRequest(new { error = ex.Message }); }
}).DisableAntiforgery();
app.MapPost("/api/people/manual/{personId:guid}/kits",
    (Guid personId, ManualKitInput input, DemoStore store) =>
    {
        try { return Results.Ok(store.ManualEntry.AddKitForPerson(personId, input)); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        { return Results.BadRequest(new { error = ex.Message }); }
    }).DisableAntiforgery();
app.MapPost("/api/people/manual/{personId:guid}/kit-access",
    (Guid personId, KitAccessRequest req, DemoStore store) =>
    {
        try
        {
            return Results.Ok(store.ManualEntry.RecordKitAccess(
                personId, req.KitId, req.KitName,
                Enum.TryParse<DnaService>(req.Service, true, out var svc)
                    ? svc : DnaService.Ancestry,
                Enum.TryParse<KitPermission>(req.Access, true, out var access)
                    ? access : KitPermission.ViewOnly,
                req.OwnerPersonId, req.OwnerName,
                note: req.Note));
        }
        catch (ArgumentException ex)
        { return Results.BadRequest(new { error = ex.Message }); }
    }).DisableAntiforgery();
app.MapGet("/api/people/manual/{personId:guid}/kit-access",
    (Guid personId, DemoStore store) =>
        Results.Ok(store.ManualEntry.AccessibleKits(personId)));
app.MapGet("/api/ancestry/import/offers/{personId:guid}",
    (Guid personId, DemoStore store) => Results.Ok(new
    {
        prompts = store.Ancestry.OfferAccessibleKits(personId),
        note = "Prompt per accessible kit at preview: Import, Skip or Later.",
    }));

// Store status / canonical export / backup / FREX import (thin UI).
app.MapGet("/api/store/status", (FrexStore store) => Results.Ok(store.Status()));
app.MapGet("/api/store/export", (FrexStore store) => Results.File(
    System.Text.Encoding.UTF8.GetBytes(store.ExportJsonl()),
    "application/x-ndjson", "frex-export.jsonl"));
app.MapPost("/api/store/backup", (FrexStore store) =>
{
    var path = store.Backup(Path.Combine(
        Path.GetDirectoryName(store.Path)!, "backups",
        $"frex-{DateTime.UtcNow:yyyyMMdd-HHmmss}.db"));
    return Results.Ok(new { backup = path });
});
app.MapPost("/api/store/import", async (HttpRequest request, FrexStore store, DemoStore demo) =>
{
    using var reader = new StreamReader(request.Body);
    var jsonl = await reader.ReadToEndAsync();
    if (string.IsNullOrWhiteSpace(jsonl))
        return Results.BadRequest(new { error = "POST FREX JSONL body." });
    var report = store.ImportJsonl(jsonl, "api-import");
    if (store.LoadTree() is { } tree) demo.RestoreTree(tree);
    return Results.Ok(report);
}).DisableAntiforgery();

app.Run();

public sealed record CypherRequest(string Query);
public sealed record AncestryImportRequest(
    AncestryFileDto[]? Files, Guid? AccessorPersonId = null);
public sealed record AncestryConfirmRequest(
    Dictionary<string, string>? Decisions);
public sealed record KitAccessRequest(
    Guid KitId, string KitName, string? Service = null,
    string? Access = null, Guid? OwnerPersonId = null,
    string? OwnerName = null, string? Note = null);
public sealed record AncestryFileDto(
    string FileName, string Content, Guid? HomeKitId = null,
    string? HomeKitName = null, Guid? OwnerPersonId = null,
    string? OwnerName = null, Guid? ManagerId = null,
    string? ManagerName = null, string? Permission = null,
    string? Control = null, bool MakePrimary = false);
public sealed record AiRequest(string Question);


public sealed record PlaceEditRequest(
    string? Name = null, string? Kind = null, string? County = null,
    string? State = null, string? Country = null,
    Guid? ParentPlaceGuid = null, string? OriginalWording = null,
    string? Privacy = null, string? Street = null, string? Unit = null,
    string? PostalCode = null, string? AddressPrivacy = null,
    double? Latitude = null, double? Longitude = null);
public sealed record EventPlaceRequest(Guid PlaceGuid);
public sealed record EventUseDto(
    string Id, string PersonId, string Role, string? PersonName = null,
    int? Year = null, Guid? PlaceGuid = null, string? TypedPlace = null,
    string? OriginalWording = null, double? Latitude = null,
    double? Longitude = null);
public sealed record EventEditRequest(
    string SourceUseId, Guid NewPlaceGuid, EventUseDto[]? Uses = null,
    string? Selection = null, string[]? SelectedUseIds = null);
