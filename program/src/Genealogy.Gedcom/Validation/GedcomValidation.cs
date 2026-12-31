// Streaming GEDCOM validator report types (2026-12-29).
// Issues are counted in full but only a capped number of examples per
// rule are stored, so a 249 MB / 136k-person file stays memory-light.
// Example messages never embed raw line text: living people stay masked
// in every surface (name -> "Living", xref only).
namespace Genealogy.Gedcom.Validation;

public enum GedcomValidationSeverity
{
    Info,
    Warning,
    Error,
}

public sealed record GedcomValidationIssue(
    string RuleId,
    GedcomValidationSeverity Severity,
    int LineNumber,
    string? Xref,
    string Message);

public sealed record GedcomRuleCount(
    string RuleId,
    GedcomValidationSeverity Severity,
    long Count,
    IReadOnlyList<GedcomValidationIssue> Examples);

public sealed record GedcomValidationOptions
{
    public bool Structure { get; init; } = true;
    public bool Tags { get; init; } = true;
    public bool Pointers { get; init; } = true;
    public bool Dates { get; init; } = true;
    public bool Duplicates { get; init; } = true;
    public bool Header { get; init; } = true;
    public int MaxExamplesPerRule { get; init; } = 50;
    public bool MaskLivingNames { get; init; } = true;
    public int LivingBirthYearCutoff { get; init; } = 1925;
}

public sealed record GedcomValidationStats(
    long Lines,
    long Individuals,
    long Families,
    long Sources,
    long Records,
    string? GedcomVersion,
    string? Charset,
    string? Source,
    long DnaMarkersEvents,
    long DnaMarkersGuids,
    long DnaMarkersUniqueGuids,
    long DnaTagGuids,
    long DuplicatePersonGroups,
    long DuplicatePersonExcess);

public sealed class GedcomValidationReport
{
    private readonly Dictionary<string, (GedcomValidationSeverity Severity, long Count, List<GedcomValidationIssue> Examples)>
        _rules = new(StringComparer.Ordinal);

    internal GedcomValidationReport(int maxExamplesPerRule) =>
        MaxExamplesPerRule = Math.Max(0, maxExamplesPerRule);

    public int MaxExamplesPerRule { get; }
    public GedcomValidationStats Stats { get; internal set; } = new(
        0, 0, 0, 0, 0, null, null, null, 0, 0, 0, 0, 0, 0);

    /// <summary>Custom (underscore) tag occurrence counts, e.g. _APID.</summary>
    public Dictionary<string, long> CustomTagCounts { get; } =
        new(StringComparer.Ordinal);

    /// <summary>Nonstandard (unknown, no underscore) tag counts.</summary>
    public Dictionary<string, long> UnknownTagCounts { get; } =
        new(StringComparer.Ordinal);

    public IReadOnlyList<GedcomRuleCount> Rules => _rules
        .OrderByDescending(r => r.Value.Severity)
        .ThenByDescending(r => r.Value.Count)
        .ThenBy(r => r.Key, StringComparer.Ordinal)
        .Select(r => new GedcomRuleCount(
            r.Key, r.Value.Severity, r.Value.Count, r.Value.Examples))
        .ToArray();

    public long CountOf(GedcomValidationSeverity severity) =>
        _rules.Values.Where(r => r.Severity == severity).Sum(r => r.Count);

    public long Errors => CountOf(GedcomValidationSeverity.Error);
    public long Warnings => CountOf(GedcomValidationSeverity.Warning);
    public long Infos => CountOf(GedcomValidationSeverity.Info);
    public long TotalIssues => _rules.Values.Sum(r => r.Count);
    public bool HasErrors => Errors > 0;

    public long RuleCountOf(string ruleId) =>
        _rules.TryGetValue(ruleId, out var r) ? r.Count : 0;

    internal void Add(
        string ruleId, GedcomValidationSeverity severity,
        int lineNumber, string? xref, string message)
    {
        if (!_rules.TryGetValue(ruleId, out var entry))
        {
            entry = (severity, 0, []);
            _rules[ruleId] = entry;
        }
        var examples = entry.Examples;
        if (examples.Count < MaxExamplesPerRule)
            examples.Add(new GedcomValidationIssue(
                ruleId, severity, lineNumber, xref, message));
        _rules[ruleId] = (entry.Severity, entry.Count + 1, examples);
    }

    internal void AddCount(
        string ruleId, GedcomValidationSeverity severity, long count,
        IReadOnlyList<GedcomValidationIssue> examples)
    {
        if (count <= 0) return;
        if (!_rules.TryGetValue(ruleId, out var entry))
        {
            entry = (severity, 0, []);
            _rules[ruleId] = entry;
        }
        foreach (var example in examples)
        {
            if (entry.Examples.Count >= MaxExamplesPerRule) break;
            entry.Examples.Add(example);
        }
        _rules[ruleId] = (entry.Severity, entry.Count + count, entry.Examples);
    }
}
