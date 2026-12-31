using System.Globalization;
using System.Text;
using Genealogy.Graph.Edges;

namespace Genealogy.Graph.Genogram;

/// <summary>
/// Server-side SVG genogram renderer (McGoldrick symbols/lines) with
/// emotional, medical, household and DNA-matching overlay layers.
/// Dark theme default, light available. Living people masked by default:
/// name, years, conditions and kit GUIDs hidden. Multiple birth always
/// called out; zygosity unknown drawn dashed with "?" — never guessed.
/// </summary>
public static class GenogramSvg
{
    private const double R = 26; // symbol half-size

    public static string Render(
        GenogramDocument doc, Guid focusId, GenogramOptions? options = null)
    {
        options ??= GenogramOptions.ThreeGeneration;
        var layout = GenogramLayout.Layout(doc, focusId, options);
        var dark = options.DarkTheme;
        var bg = dark ? "#0d1117" : "#ffffff";
        var fg = dark ? "#e6edf3" : "#111827";
        var muted = dark ? "#9da7b3" : "#4b5563";
        var accent = dark ? "#58a6ff" : "#0969da";
        var selected = options.SelectedMatchId is { } sm
            ? doc.Dna?.Matches.FirstOrDefault(m => m.Id == sm) : null;
        var pathIds = selected?.PathPersonIds?.ToHashSet() ?? [];
        var mrcaIds = new[] { selected?.MrcaPartnerA, selected?.MrcaPartnerB }
            .Where(x => x is not null).Select(x => x!.Value).ToHashSet();

        string Esc(string s) => System.Net.WebUtility.HtmlEncode(s);
        string F(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
        bool Masked(GenogramPerson p) => options.MaskLiving && p.IsLiving;
        string Name(GenogramPerson p) => Masked(p) ? "Living" : p.Name;
        // Title/household labels can embed a living name
        // ("Genogram — Maya ...", "Maya household"): mask full
        // name and first-name word there too, or masking leaks.
        string MaskText(string s)
        {
            if (!options.MaskLiving) return s;
            foreach (var p in doc.People.Where(p => p.IsLiving))
            {
                s = s.Replace(p.Name, "Living",
                    StringComparison.OrdinalIgnoreCase);
                var first = p.Name.Split(' ')[0];
                if (first.Length > 1)
                    s = System.Text.RegularExpressions.Regex.Replace(s,
                        $@"\b{System.Text.RegularExpressions.Regex.Escape(first)}\b",
                        "Living",
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            }
            return s;
        }
        var title = MaskText(doc.Title);

        var sb = new StringBuilder();
        var legendH = 150;
        sb.AppendLine($"""<svg xmlns="http://www.w3.org/2000/svg" width="{F(layout.Width)}" height="{F(layout.Height + legendH)}" viewBox="0 0 {F(layout.Width)} {F(layout.Height + legendH)}" role="img" aria-label="{Esc(title)}">""");
        sb.AppendLine($"<rect width=\"100%\" height=\"100%\" fill=\"{bg}\"/>");
        sb.AppendLine($"<text x=\"20\" y=\"30\" fill=\"{fg}\" font-family=\"sans-serif\" font-size=\"18\" font-weight=\"bold\">{Esc(title)}</text>");

        // Pattern defs for medical shading slots.
        sb.AppendLine("<defs>");
        foreach (var (pattern, _) in doc.MedicalLegend())
            sb.AppendLine(PatternDef(pattern, fg));
        sb.AppendLine($"""<marker id="arrow" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse"><path d="M0,0 L10,5 L0,10 z" fill="{fg}"/></marker>""");
        sb.AppendLine("</defs>");

        // Households (behind everything).
        if (options.ShowHouseholds)
            foreach (var h in doc.HouseholdList)
            {
                var pts = h.MemberIds.Select(layout.Of).Where(p => p is not null)
                    .Select(p => p!).ToList();
                if (pts.Count == 0) continue;
                var x1 = pts.Min(p => p.X) - R - 18; var x2 = pts.Max(p => p.X) + R + 18;
                var y1 = pts.Min(p => p.Y) - R - 18; var y2 = pts.Max(p => p.Y) + R + 44;
                sb.AppendLine($"""<g class="household" data-label="{Esc(MaskText(h.Label))}"><rect x="{F(x1)}" y="{F(y1)}" width="{F(x2 - x1)}" height="{F(y2 - y1)}" rx="18" fill="none" stroke="{muted}" stroke-width="1.6" stroke-dasharray="2 5"/><text x="{F(x1 + 8)}" y="{F(y1 + 16)}" fill="{muted}" font-family="sans-serif" font-size="11">⌂ {Esc(MaskText(h.Label))}</text></g>""");
            }

        // Cluster tinting behind symbols.
        if (options.ShowClusters && doc.Dna is { } dnaClusters)
            foreach (var (personId, clusterId) in dnaClusters.ClusterByPerson())
                if (layout.Of(personId) is { } cp)
                    sb.AppendLine($"""<circle class="cluster-tint" data-cluster="{Esc(clusterId)}" cx="{F(cp.X)}" cy="{F(cp.Y)}" r="{F(R + 12)}" fill="{GenogramDnaLayer.ClusterColor(clusterId)}" opacity="0.22"/>""");

        // Union lines.
        foreach (var u in doc.Unions)
        {
            if (layout.Of(u.PartnerA) is not { } a || layout.Of(u.PartnerB) is not { } b)
                continue;
            var onPath = pathIds.Contains(u.PartnerA) && pathIds.Contains(u.PartnerB);
            var isMrca = mrcaIds.Contains(u.PartnerA) && mrcaIds.Contains(u.PartnerB);
            var stroke = isMrca ? "#f59e0b" : onPath ? accent : fg;
            var width = isMrca || onPath ? 3.4 : 1.8;
            var dash = u.Kind switch
            {
                GenogramUnionKind.Cohabitation or GenogramUnionKind.Engaged => " stroke-dasharray=\"7 5\"",
                GenogramUnionKind.Affair => " stroke-dasharray=\"2 5\"",
                _ => "",
            };
            sb.AppendLine($"""<g class="union" data-kind="{u.Kind}"><line x1="{F(a.X)}" y1="{F(a.Y)}" x2="{F(b.X)}" y2="{F(b.Y)}" stroke="{stroke}" stroke-width="{F(width)}"{dash}/>""");
            if (u.Kind == GenogramUnionKind.Committed)
                sb.AppendLine($"""<line x1="{F(a.X)}" y1="{F(a.Y + 5)}" x2="{F(b.X)}" y2="{F(b.Y + 5)}" stroke="{stroke}" stroke-width="{F(width)}"/>""");
            var mx = (a.X + b.X) / 2; var my = (a.Y + b.Y) / 2;
            if (u.Kind is GenogramUnionKind.Divorce or GenogramUnionKind.SeparatedDivorced)
                sb.AppendLine($"""<text x="{F(mx)}" y="{F(my - 6)}" fill="{fg}" font-family="sans-serif" font-size="15" text-anchor="middle">//</text>""");
            else if (u.Kind == GenogramUnionKind.Separation)
                sb.AppendLine($"""<text x="{F(mx)}" y="{F(my - 6)}" fill="{fg}" font-family="sans-serif" font-size="15" text-anchor="middle">/</text>""");
            else if (u.Kind == GenogramUnionKind.Engaged)
                sb.AppendLine($"""<text x="{F(mx)}" y="{F(my - 6)}" fill="{fg}" font-family="sans-serif" font-size="12" text-anchor="middle">E</text>""");
            var years = (u.StartYear, u.EndYear) switch
            {
                ({ } s, { } e) => $"{s}–{e}",
                ({ } s, null) => $"{s}",
                _ => "",
            };
            if (years.Length > 0)
                sb.AppendLine($"""<text x="{F(mx)}" y="{F(my + 16)}" fill="{muted}" font-family="sans-serif" font-size="10" text-anchor="middle">{years}</text>""");
            if (isMrca)
                sb.AppendLine($"""<text x="{F(mx)}" y="{F(my - 22)}" fill="#f59e0b" font-family="sans-serif" font-size="11" font-weight="bold" text-anchor="middle">MRCA</text>""");
            sb.AppendLine("</g>");
        }

        // Parent-child connectors, grouped by child set per parent pair.
        var childrenByParents = doc.ParentLinks
            .GroupBy(l => l.ChildId)
            .Select(g => (Child: g.Key, Links: g.ToList()))
            .ToList();
        foreach (var (childId, links) in childrenByParents)
        {
            if (layout.Of(childId) is not { } child) continue;
            var parents = links.Select(l => layout.Of(l.ParentId))
                .Where(p => p is not null).Select(p => p!).ToList();
            if (parents.Count == 0) continue;
            var px = parents.Average(p => p.X);
            var py = parents.Max(p => p.Y);
            var midY = (py + child.Y) / 2;
            var onPath = pathIds.Contains(childId)
                         && links.Any(l => pathIds.Contains(l.ParentId));
            var stroke = onPath ? accent : fg;
            var dash = links.All(l => l.Kind == RelationshipKind.Adoptive)
                ? " stroke-dasharray=\"6 4\""
                : links.All(l => l.Kind == RelationshipKind.Foster)
                    ? " stroke-dasharray=\"2 4\"" : "";
            sb.AppendLine($"""<path class="parent-child" d="M{F(px)},{F(py)} V{F(midY)} H{F(child.X)} V{F(child.Y - R)}" fill="none" stroke="{stroke}" stroke-width="{(onPath ? "3.2" : "1.6")}"{dash}/>""");
        }

        // Multiple-birth connectors: identical bar, fraternal V, unknown dashed + ?
        foreach (var birth in doc.Births.Where(b => b.IsMultiple))
        {
            var kids = birth.ChildIds.Select(layout.Of).Where(p => p is not null)
                .Select(p => p!).OrderBy(p => p.X).ToList();
            if (kids.Count < 2) continue;
            var y = kids.Min(k => k.Y) - R - 22;
            var dash = birth.Zygosity == Zygosity.Unknown ? " stroke-dasharray=\"5 4\"" : "";
            if (birth.Zygosity == Zygosity.Monozygotic)
                sb.AppendLine($"""<line class="identical-bar" x1="{F(kids.First().X)}" y1="{F(y)}" x2="{F(kids.Last().X)}" y2="{F(y)}" stroke="{fg}" stroke-width="2.4"/>""");
            else
                foreach (var k in kids)
                    sb.AppendLine($"""<line class="fraternal-v" x1="{F(kids.Average(p => p.X))}" y1="{F(y - 14)}" x2="{F(k.X)}" y2="{F(k.Y - R)}" stroke="{fg}" stroke-width="1.4"{dash}/>""");
            sb.AppendLine($"""<text class="multiple-birth-callout" x="{F(kids.Average(p => p.X))}" y="{F(y - 20)}" fill="{accent}" font-family="sans-serif" font-size="11" font-weight="bold" text-anchor="middle">⫿{(birth.Zygosity == Zygosity.Unknown ? "?" : "")} {Esc(birth.Label)}</text>""");
        }

        // Emotional lines.
        if (options.ShowEmotionalLines)
            foreach (var e in doc.Emotional)
            {
                if (layout.Of(e.FromId) is not { } a || layout.Of(e.ToId) is not { } b)
                    continue;
                sb.AppendLine(EmotionalLine(e, a, b, fg, F));
            }

        // DNA match overlay lines.
        if (options.ShowDna && doc.Dna is { } dna)
            foreach (var m in dna.Matches)
            {
                if (layout.Of(m.PersonA) is not { } a || layout.Of(m.PersonB) is not { } b)
                    continue;
                if (options.SelectedPersonId is { } sp
                    && m.PersonA != sp && m.PersonB != sp && m.Id != options.SelectedMatchId)
                    continue;
                var isSel = m.Id == options.SelectedMatchId;
                var mx = (a.X + b.X) / 2; var my = (a.Y + b.Y) / 2 - 14;
                sb.AppendLine($"""<g class="dna-match" data-status="{m.Status}" data-match="{m.Id}"><line x1="{F(a.X)}" y1="{F(a.Y)}" x2="{F(b.X)}" y2="{F(b.Y)}" stroke="{m.StatusColor}" stroke-width="{(isSel ? "3.6" : "2.2")}" stroke-dasharray="1 0" opacity="0.9"/><rect x="{F(mx - 74)}" y="{F(my - 13)}" width="148" height="18" rx="9" fill="{bg}" stroke="{m.StatusColor}"/><text x="{F(mx)}" y="{F(my)}" fill="{fg}" font-family="sans-serif" font-size="10.5" text-anchor="middle">{Esc(m.Label)}</text></g>""");
            }

        // People symbols.
        foreach (var p in doc.People)
        {
            if (layout.Of(p.Id) is not { } pos) continue;
            sb.AppendLine(PersonSymbol(doc, p, pos, options, fg, muted, accent, bg,
                mrcaIds.Contains(p.Id), pathIds.Contains(p.Id), Esc, F, Name, Masked));
        }

        // Legend.
        var ly = layout.Height + 24;
        sb.AppendLine($"""<g class="legend" font-family="sans-serif" font-size="11" fill="{fg}">""");
        sb.AppendLine($"""<text x="20" y="{F(ly)}" font-weight="bold">Legend</text>""");
        var items = new List<string>
        {
            "■ male  ● female  ◆ unknown/nonbinary  ✕ deceased  ◎ index person",
            "△ pregnancy  [ ] adopted  ┄ foster  // divorce  / separation  ┄ cohabitation",
            "⫿ identical bar  ⋁ fraternal V  ⫿? multiple birth, zygosity unknown",
        };
        if (options.ShowEmotionalLines)
            items.Add("═ close  ≡ fused  ∿ conflictual  ┄ distant  ╪ cut-off  → focused/neglect/abuse");
        if (options.ShowDna)
            items.Add("DNA: — black solid/placed  — blue unplaced  — orange abnormal cM  🧬 tested kit  ◐ reconstructed");
        var row = 0;
        foreach (var item in items)
            sb.AppendLine($"""<text x="20" y="{F(ly + 18 + row++ * 16)}">{Esc(item)}</text>""");
        if (options.ShowMedical && doc.MedicalLegend().Count > 0)
        {
            var x = 20.0;
            var y = ly + 18 + row * 16;
            sb.AppendLine($"""<text x="{F(x)}" y="{F(y)}">Medical:</text>""");
            x += 58;
            foreach (var (pattern, condition) in doc.MedicalLegend())
            {
                sb.AppendLine($"""<rect x="{F(x)}" y="{F(y - 11)}" width="16" height="16" fill="url(#pat-{pattern})" stroke="{fg}"/><text x="{F(x + 20)}" y="{F(y)}">{Esc(condition)}</text>""");
                x += 34 + condition.Length * 7;
            }
        }
        sb.AppendLine("</g></svg>");
        return sb.ToString();
    }

    private static string PatternDef(GenogramPattern pattern, string fg) => pattern switch
    {
        GenogramPattern.SolidDark =>
            $"""<pattern id="pat-{pattern}" width="8" height="8" patternUnits="userSpaceOnUse"><rect width="8" height="8" fill="{fg}"/></pattern>""",
        GenogramPattern.HalfLeft =>
            $"""<pattern id="pat-{pattern}" width="52" height="52" patternUnits="userSpaceOnUse"><rect width="26" height="52" fill="{fg}"/></pattern>""",
        GenogramPattern.HalfRight =>
            $"""<pattern id="pat-{pattern}" width="52" height="52" patternUnits="userSpaceOnUse"><rect x="26" width="26" height="52" fill="{fg}"/></pattern>""",
        GenogramPattern.HalfTop =>
            $"""<pattern id="pat-{pattern}" width="52" height="52" patternUnits="userSpaceOnUse"><rect width="52" height="26" fill="{fg}"/></pattern>""",
        GenogramPattern.HalfBottom =>
            $"""<pattern id="pat-{pattern}" width="52" height="52" patternUnits="userSpaceOnUse"><rect y="26" width="52" height="26" fill="{fg}"/></pattern>""",
        GenogramPattern.DiagonalStripes =>
            $"""<pattern id="pat-{pattern}" width="8" height="8" patternUnits="userSpaceOnUse" patternTransform="rotate(45)"><rect width="4" height="8" fill="{fg}"/></pattern>""",
        GenogramPattern.CrossHatch =>
            $"""<pattern id="pat-{pattern}" width="8" height="8" patternUnits="userSpaceOnUse"><path d="M0,0 L8,8 M8,0 L0,8" stroke="{fg}" stroke-width="1.4"/></pattern>""",
        GenogramPattern.Dots =>
            $"""<pattern id="pat-{pattern}" width="9" height="9" patternUnits="userSpaceOnUse"><circle cx="4" cy="4" r="2" fill="{fg}"/></pattern>""",
        GenogramPattern.QuarterTopLeft =>
            $"""<pattern id="pat-{pattern}" width="52" height="52" patternUnits="userSpaceOnUse"><rect width="26" height="26" fill="{fg}"/></pattern>""",
        GenogramPattern.QuarterBottomRight =>
            $"""<pattern id="pat-{pattern}" width="52" height="52" patternUnits="userSpaceOnUse"><rect x="26" y="26" width="26" height="26" fill="{fg}"/></pattern>""",
        _ => "",
    };

    private static string EmotionalLine(
        GenogramEmotionalLine e, GenogramPosition a, GenogramPosition b,
        string fg, Func<double, string> f)
    {
        var sb = new StringBuilder();
        var color = e.Kind switch
        {
            GenogramEmotionalKind.Hostile or GenogramEmotionalKind.Abuse => "#dc2626",
            GenogramEmotionalKind.Close or GenogramEmotionalKind.VeryCloseFused
                or GenogramEmotionalKind.Harmonious => "#16a34a",
            GenogramEmotionalKind.CutOff or GenogramEmotionalKind.Distant => "#6b7280",
            _ => "#d97706",
        };
        sb.Append($"""<g class="emotional" data-kind="{e.Kind}">""");
        switch (e.Kind)
        {
            case GenogramEmotionalKind.Conflictual:
            case GenogramEmotionalKind.Hostile:
            case GenogramEmotionalKind.CloseHostile:
            case GenogramEmotionalKind.Abuse:
                if (e.Kind == GenogramEmotionalKind.CloseHostile)
                    sb.Append($"""<line x1="{f(a.X)}" y1="{f(a.Y - 5)}" x2="{f(b.X)}" y2="{f(b.Y - 5)}" stroke="{color}" stroke-width="2"/>""");
                sb.Append($"""<polyline points="{Zigzag(a, b, f)}" fill="none" stroke="{color}" stroke-width="2.2"{(e.IsDirected ? " marker-end=\"url(#arrow)\"" : "")}/>""");
                break;
            case GenogramEmotionalKind.Close:
            case GenogramEmotionalKind.VeryCloseFused:
                var lines = e.Kind == GenogramEmotionalKind.Close ? 2 : 3;
                for (var i = 0; i < lines; i++)
                {
                    var off = (i - (lines - 1) / 2.0) * 5;
                    sb.Append($"""<line x1="{f(a.X)}" y1="{f(a.Y + off)}" x2="{f(b.X)}" y2="{f(b.Y + off)}" stroke="{color}" stroke-width="2"/>""");
                }
                break;
            case GenogramEmotionalKind.CutOff:
                sb.Append($"""<line x1="{f(a.X)}" y1="{f(a.Y)}" x2="{f(b.X)}" y2="{f(b.Y)}" stroke="{color}" stroke-width="2"/>""");
                var mx = (a.X + b.X) / 2; var my = (a.Y + b.Y) / 2;
                sb.Append($"""<path d="M{f(mx - 8)},{f(my - 12)} V{f(my + 12)} M{f(mx + 8)},{f(my - 12)} V{f(my + 12)}" stroke="{color}" stroke-width="2.6"/>""");
                break;
            case GenogramEmotionalKind.Distant:
            case GenogramEmotionalKind.Indifferent:
                sb.Append($"""<line x1="{f(a.X)}" y1="{f(a.Y)}" x2="{f(b.X)}" y2="{f(b.Y)}" stroke="{color}" stroke-width="1.8" stroke-dasharray="2 6"/>""");
                break;
            case GenogramEmotionalKind.Neglect:
                sb.Append($"""<line x1="{f(a.X)}" y1="{f(a.Y)}" x2="{f(b.X)}" y2="{f(b.Y)}" stroke="{color}" stroke-width="2" stroke-dasharray="10 6" marker-end="url(#arrow)"/>""");
                break;
            case GenogramEmotionalKind.FocusedOn:
                sb.Append($"""<line x1="{f(a.X)}" y1="{f(a.Y)}" x2="{f(b.X)}" y2="{f(b.Y)}" stroke="{color}" stroke-width="2.4" marker-end="url(#arrow)"/>""");
                break;
            default: // Harmonious
                sb.Append($"""<line x1="{f(a.X)}" y1="{f(a.Y)}" x2="{f(b.X)}" y2="{f(b.Y)}" stroke="{color}" stroke-width="2"/>""");
                sb.Append($"""<circle cx="{f((a.X + b.X) / 2)}" cy="{f((a.Y + b.Y) / 2)}" r="5" fill="none" stroke="{color}" stroke-width="2"/>""");
                break;
        }
        sb.Append("</g>");
        return sb.ToString();
    }

    private static string Zigzag(GenogramPosition a, GenogramPosition b, Func<double, string> f)
    {
        var pts = new List<string>();
        const int steps = 12;
        var dx = b.X - a.X; var dy = b.Y - a.Y;
        var len = Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
        var nx = -dy / len; var ny = dx / len;
        for (var i = 0; i <= steps; i++)
        {
            var t = i / (double)steps;
            var off = i is 0 or steps ? 0 : (i % 2 == 0 ? 7 : -7);
            pts.Add($"{f(a.X + dx * t + nx * off)},{f(a.Y + dy * t + ny * off)}");
        }
        return string.Join(" ", pts);
    }

    private static string PersonSymbol(
        GenogramDocument doc, GenogramPerson p, GenogramPosition pos,
        GenogramOptions options, string fg, string muted, string accent, string bg,
        bool isMrca, bool onPath,
        Func<string, string> esc, Func<double, string> f,
        Func<GenogramPerson, string> name, Func<GenogramPerson, bool> masked)
    {
        var sb = new StringBuilder();
        var stroke = isMrca ? "#f59e0b" : onPath ? accent : fg;
        var width = isMrca || onPath ? 3.4 : 2.0;
        var small = p.LifeStatus is GenogramLifeStatus.Stillbirth
            or GenogramLifeStatus.Miscarriage or GenogramLifeStatus.InducedAbortion;
        var r = small ? R * 0.55 : R;
        sb.Append($"""<g class="person" data-id="{p.Id}" data-gender="{p.Gender}">""");

        // Medical shading: first condition fills, others listed in label.
        var conditions = options.ShowMedical && !masked(p)
            ? doc.Medical.Where(c => c.PersonId == p.Id).ToList() : [];
        var fill = conditions.FirstOrDefault(c => c.Pattern != GenogramPattern.None) is { } fc
            ? $"url(#pat-{fc.Pattern})" : bg;

        string Shape(double rr, string fillValue, string strokeValue, double w, string extra = "") =>
            p.Shape switch
            {
                GenogramShape.Square =>
                    $"""<rect x="{f(pos.X - rr)}" y="{f(pos.Y - rr)}" width="{f(rr * 2)}" height="{f(rr * 2)}" fill="{fillValue}" stroke="{strokeValue}" stroke-width="{f(w)}"{extra}/>""",
                GenogramShape.Circle =>
                    $"""<circle cx="{f(pos.X)}" cy="{f(pos.Y)}" r="{f(rr)}" fill="{fillValue}" stroke="{strokeValue}" stroke-width="{f(w)}"{extra}/>""",
                _ => $"""<polygon points="{f(pos.X)},{f(pos.Y - rr)} {f(pos.X + rr)},{f(pos.Y)} {f(pos.X)},{f(pos.Y + rr)} {f(pos.X - rr)},{f(pos.Y)}" fill="{fillValue}" stroke="{strokeValue}" stroke-width="{f(w)}"{extra}/>""",
            };

        if (p.IsIndexPerson)
            sb.Append(Shape(r + 6, "none", stroke, 1.6));
        if (p.Placement != GenogramPlacement.None)
        {
            var dash = p.Placement == GenogramPlacement.Foster
                ? " stroke-dasharray=\"5 4\"" : "";
            sb.Append($"""<path class="placement-brackets" d="M{f(pos.X - r - 9)},{f(pos.Y - r - 4)} H{f(pos.X - r - 16)} V{f(pos.Y + r + 4)} H{f(pos.X - r - 9)} M{f(pos.X + r + 9)},{f(pos.Y - r - 4)} H{f(pos.X + r + 16)} V{f(pos.Y + r + 4)} H{f(pos.X + r + 9)}" fill="none" stroke="{fg}" stroke-width="2"{dash}/>""");
        }
        if (p.LifeStatus is GenogramLifeStatus.Miscarriage or GenogramLifeStatus.InducedAbortion)
        {
            sb.Append($"""<polygon class="pregnancy-loss" points="{f(pos.X)},{f(pos.Y - r)} {f(pos.X + r)},{f(pos.Y + r)} {f(pos.X - r)},{f(pos.Y + r)}" fill="{fg}" stroke="{fg}"/>""");
        }
        else
        {
            sb.Append(Shape(r, fill, stroke, width));
            // Transgender inner shape / nonbinary inner diamond.
            if (p.Gender == GenogramGender.TransgenderMan)
                sb.Append($"""<circle cx="{f(pos.X)}" cy="{f(pos.Y)}" r="{f(r * 0.55)}" fill="none" stroke="{fg}" stroke-width="1.6"/>""");
            else if (p.Gender == GenogramGender.TransgenderWoman)
                sb.Append($"""<rect x="{f(pos.X - r * 0.5)}" y="{f(pos.Y - r * 0.5)}" width="{f(r)}" height="{f(r)}" fill="none" stroke="{fg}" stroke-width="1.6"/>""");
            else if (p.Gender == GenogramGender.Nonbinary)
                sb.Append($"""<polygon points="{f(pos.X)},{f(pos.Y - r * 0.55)} {f(pos.X + r * 0.55)},{f(pos.Y)} {f(pos.X)},{f(pos.Y + r * 0.55)} {f(pos.X - r * 0.55)},{f(pos.Y)}" fill="none" stroke="{fg}" stroke-width="1.6"/>""");
        }
        if (p.LifeStatus == GenogramLifeStatus.Pregnancy)
            sb.Append($"""<polygon class="pregnancy" points="{f(pos.X)},{f(pos.Y - r * 0.6)} {f(pos.X + r * 0.6)},{f(pos.Y + r * 0.6)} {f(pos.X - r * 0.6)},{f(pos.Y + r * 0.6)}" fill="none" stroke="{fg}" stroke-width="1.8"/>""");
        if (p.IsDeceased || p.LifeStatus == GenogramLifeStatus.Stillbirth
            || p.LifeStatus == GenogramLifeStatus.InducedAbortion)
            sb.Append($"""<path class="deceased-x" d="M{f(pos.X - r)},{f(pos.Y - r)} L{f(pos.X + r)},{f(pos.Y + r)} M{f(pos.X + r)},{f(pos.Y - r)} L{f(pos.X - r)},{f(pos.Y + r)}" stroke="{fg}" stroke-width="1.8"/>""");

        // DNA kit badges: helix dot in service colour / reconstructed ◐.
        if (options.ShowDna && doc.Dna is { } dna)
        {
            var kits = dna.KitsFor(p.Id);
            for (var i = 0; i < kits.Count; i++)
            {
                var kit = kits[i];
                var bx = pos.X + r - 4 + i * 16; var by = pos.Y - r - 8;
                var title = masked(p) ? "kit (masked)"
                    : $"{kit.Label} kit {kit.KitId}";
                sb.Append($"""<g class="kit-badge" data-service="{esc(kit.Service)}" data-reconstructed="{kit.IsReconstructed}"><title>{esc(title)}</title><circle cx="{f(bx)}" cy="{f(by)}" r="8" fill="{kit.ServiceColor}" stroke="{bg}" stroke-width="1.6"/><text x="{f(bx)}" y="{f(by + 3.5)}" fill="#fff" font-family="sans-serif" font-size="9" text-anchor="middle">{(kit.IsReconstructed ? "◐" : "🧬")}</text></g>""");
            }
        }

        var labelY = pos.Y + r + 18;
        // Combined mode: compact card attached under the symbol — symbol
        // carries shape/line meaning, card carries detail (complementary).
        // CardsOnly: wider card, symbol still drawn small above it.
        if (options.DisplayMode != GenogramDisplayMode.SymbolsOnly)
        {
            var cardW = options.DisplayMode == GenogramDisplayMode.CardsOnly ? 132 : 118;
            var kits = options.ShowDna && doc.Dna is { } kd ? kd.KitsFor(p.Id) : [];
            var status = kits.Any(k => !k.IsReconstructed) ? "🧬 tested"
                : kits.Count > 0 ? "◐ reconstructed" : "untested";
            sb.Append($"""<g class="person-card" data-person="{p.Id}"><rect x="{f(pos.X - cardW / 2)}" y="{f(labelY - 14)}" width="{cardW}" height="52" rx="8" fill="{bg}" stroke="{stroke}" stroke-width="1.2" opacity="0.94"/><text x="{f(pos.X)}" y="{f(labelY + 34)}" fill="{muted}" font-family="sans-serif" font-size="9" text-anchor="middle">{esc(status)}{(p.IsIndexPerson ? " · index" : "")}</text></g>""");
        }
        sb.Append($"""<text x="{f(pos.X)}" y="{f(labelY)}" fill="{fg}" font-family="sans-serif" font-size="12" font-weight="{(p.IsIndexPerson ? "bold" : "normal")}" text-anchor="middle">{esc(name(p))}</text>""");
        if (!masked(p))
        {
            var years = (p.BirthYear, p.DeathYear) switch
            {
                ({ } b, { } d) => $"{b}–{d}",
                ({ } b, null) => p.IsLiving ? $"b. {b}" : $"{b}–",
                _ => "",
            };
            if (years.Length > 0)
                sb.Append($"""<text x="{f(pos.X)}" y="{f(labelY + 15)}" fill="{muted}" font-family="sans-serif" font-size="10.5" text-anchor="middle">{years}</text>""");
            var notes = new List<string>();
            foreach (var c in conditions)
                notes.Add(c.Condition
                    + (c.AgeAtOnset is { } age ? $" @{age}" : "")
                    + (c.IsCauseOfDeath ? " †" : ""));
            if (p.CauseOfDeath is { Length: > 0 } cod) notes.Add($"† {cod}");
            foreach (var a in doc.AnnotationList.Where(a => a.PersonId == p.Id))
                notes.Add($"{a.Symbol ?? ""} {a.Text}".Trim());
            if (options.ShowDna && doc.Dna is { } dna2)
                foreach (var kit in dna2.KitsFor(p.Id).Where(k => k.IsReconstructed))
                    notes.Add(kit.Label);
            var ny = labelY + 30;
            foreach (var note in notes.Take(3))
            {
                sb.Append($"""<text x="{f(pos.X)}" y="{f(ny)}" fill="{muted}" font-family="sans-serif" font-size="9.5" text-anchor="middle">{esc(note)}</text>""");
                ny += 12;
            }
        }
        sb.Append("</g>");
        return sb.ToString();
    }
}
