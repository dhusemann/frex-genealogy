// Forensic guide mode (project author, 2026-12-31): a SETTING, not a
// credential. Guides forensic-style work — proof-standard checklist,
// team roles, consent, chain of custody, cited report — and never
// claims a forensic genealogist credential (e.g. CAFG FGC) the user
// does not hold. Team collects; lead reviews and signs.
using System.Text;

namespace Genealogy.Graph.Workbench;

public enum TeamRole { LeadReviewer, Collector, DnaAnalyst, ReportWriter, Observer }

public sealed record ForensicSettings(
    bool Enabled = false,
    IReadOnlyDictionary<string, TeamRole>? Team = null,
    bool RequireConsentForLiving = true,
    bool RequireChainOfCustody = true)
{
    public const string NoCredentialClaim =
        "Forensic-style guide only. This report does not claim a forensic " +
        "genealogist credential and is not legal advice.";

    public bool Can(string member, string action)
    {
        if (!Enabled) return true; // normal genealogy mode: no gate
        var role = Team?.GetValueOrDefault(member, TeamRole.Observer) ?? TeamRole.Observer;
        return action switch
        {
            "sign-report" or "accept-conclusion" => role == TeamRole.LeadReviewer,
            "collect" => role is TeamRole.LeadReviewer or TeamRole.Collector or TeamRole.DnaAnalyst,
            "dna" => role is TeamRole.LeadReviewer or TeamRole.DnaAnalyst,
            "write-report" => role is TeamRole.LeadReviewer or TeamRole.ReportWriter,
            _ => role != TeamRole.Observer,
        };
    }
}

public sealed record ChecklistItem(string Item, bool Done, string? Note = null);

public static class ForensicReport
{
    public static IReadOnlyList<ChecklistItem> Checklist(
        AssertionWorkbench wb, string personId, ForensicSettings settings,
        bool consentOnFile = false, bool custodyLogged = false)
    {
        var card = wb.Card(personId, personId);
        return
        [
            new("Every conclusion cites its assertions", card.Conclusions.Values.All(c => c.Rationale.Length > 0)),
            new("Conflicts shown, not hidden", true, $"{wb.Conflicts(personId).Count} conflicting predicate(s) in workbench"),
            new("Negative evidence searched and acknowledged", wb.Negative.Any(n => n.PersonId == personId)),
            new("DNA alignment/non-alignment recorded", wb.Dna.Any(d => d.PersonId == personId)),
            new("Consent on file for living-person work", !settings.RequireConsentForLiving || consentOnFile),
            new("Chain of custody logged", !settings.RequireChainOfCustody || custodyLogged),
            new("No credential claimed", true, ForensicSettings.NoCredentialClaim),
        ];
    }

    /// <summary>Cited markdown report; lead signs, team work attributed.</summary>
    public static string Build(AssertionWorkbench wb, FanCluster fan,
        string personId, string displayName, ForensicSettings settings,
        string signedBy, bool consentOnFile = false, bool custodyLogged = false)
    {
        if (settings.Enabled && !settings.Can(signedBy, "sign-report"))
            throw new InvalidOperationException(
                $"'{signedBy}' is not LeadReviewer; only the lead reviews and signs.");
        var card = wb.Card(personId, displayName);
        var sb = new StringBuilder();
        sb.AppendLine($"# Research report — {displayName}");
        sb.AppendLine();
        sb.AppendLine($"> {ForensicSettings.NoCredentialClaim}");
        sb.AppendLine();
        sb.AppendLine("## Conclusions (one per predicate; evidence underneath)");
        foreach (var c in card.Conclusions.Values.OrderBy(c => c.Predicate.ToString()))
            sb.AppendLine($"- **{c.Predicate}**: {c.Value} — {c.Strength} (score {c.Score:0.00}, runner-up {c.RunnerUpScore:0.00})");
        sb.AppendLine();
        sb.AppendLine("## Assertions, conflicts and negative evidence");
        foreach (var (predicate, values) in wb.Conflicts(personId))
        {
            sb.AppendLine($"### {predicate}");
            foreach (var v in values)
            {
                sb.AppendLine($"- {v.Value} (score {v.Score:0.00})");
                foreach (var r in v.Reasons) sb.AppendLine($"  - {r}");
            }
        }
        sb.AppendLine();
        sb.AppendLine("## FAN cluster (Friends, Associates, Neighbors)");
        foreach (var l in fan.Cluster(personId))
            sb.AppendLine($"- {l.Relation}: {l.OtherName}, {l.Place} — {l.Evidence}");
        sb.AppendLine();
        sb.AppendLine("## Checklist");
        foreach (var item in Checklist(wb, personId, settings, consentOnFile, custodyLogged))
            sb.AppendLine($"- [{(item.Done ? "x" : " ")}] {item.Item}{(item.Note is null ? "" : $" — {item.Note}")}");
        sb.AppendLine();
        sb.AppendLine($"Signed: {signedBy} ({(settings.Enabled ? "LeadReviewer" : "forensic mode off")})");
        return sb.ToString();
    }
}
