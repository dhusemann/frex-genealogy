using FluentAssertions;
using Genealogy.Graph.Genogram;
using Xunit;

namespace Genealogy.Graph.Tests;

public class GenogramFullTests
{
    private static GenogramDocument Doc() => SyntheticGenogram.Build();

    [Fact]
    public void SyntheticDocumentValidates()
    {
        Doc().Validate().Should().BeEmpty();
        Doc().MedicalLegend().Should().HaveCount(2);
    }

    [Fact]
    public void PatternSlotCannotMeanTwoConditions()
    {
        var doc = Doc() with
        {
            Conditions =
            [
                new(Guid.NewGuid(), SyntheticGenogram.Index, "A (fictional)",
                    GenogramPattern.SolidDark),
                new(Guid.NewGuid(), SyntheticGenogram.Partner, "B (fictional)",
                    GenogramPattern.SolidDark),
            ],
        };
        doc.Validate().Should().Contain(i => i.Contains("one slot"));
    }

    [Fact]
    public void LayoutThreeGenerationsPartnersAdjacentChildrenBelow()
    {
        var layout = GenogramLayout.Layout(Doc(), SyntheticGenogram.Index);
        layout.Of(SyntheticGenogram.Father)!.Generation.Should().Be(-1);
        layout.Of(SyntheticGenogram.Index)!.Generation.Should().Be(0);
        layout.Of(SyntheticGenogram.Child)!.Generation.Should().Be(1);
        layout.Of(SyntheticGenogram.Child)!.Y
            .Should().BeGreaterThan(layout.Of(SyntheticGenogram.Index)!.Y);
        // Partners side by side: same row, neighbouring columns.
        var father = layout.Of(SyntheticGenogram.Father)!;
        var mother = layout.Of(SyntheticGenogram.Mother)!;
        father.Y.Should().Be(mother.Y);
        Math.Abs(father.X - mother.X).Should().Be(GenogramLayout.ColumnWidth);
        // Twins grouped in same generation.
        layout.Of(SyntheticGenogram.TwinSibling)!.Generation.Should().Be(0);
    }

    [Fact]
    public void SvgContainsSymbolsLinesAndCallouts()
    {
        var svg = GenogramSvg.Render(Doc(), SyntheticGenogram.Index,
            new GenogramOptions(MaskLiving: false));
        svg.Should().Contain("class=\"union\"");
        svg.Should().Contain("class=\"emotional\"");
        svg.Should().Contain("class=\"household\"");
        svg.Should().Contain("multiple-birth-callout");
        svg.Should().Contain("zygosity unknown");
        svg.Should().Contain("deceased-x");
        svg.Should().Contain("placement-brackets"); // adopted sibling
        svg.Should().Contain("Legend");
        svg.Should().Contain("Heart disease (fictional)");
    }

    [Fact]
    public void CombinedModeDrawsCardWithSymbol()
    {
        var combined = GenogramSvg.Render(Doc(), SyntheticGenogram.Index,
            new GenogramOptions(MaskLiving: false,
                DisplayMode: GenogramDisplayMode.Combined));
        combined.Should().Contain("class=\"person-card\"");
        combined.Should().Contain("Maya Fictional");
        var symbolsOnly = GenogramSvg.Render(Doc(), SyntheticGenogram.Index,
            new GenogramOptions(MaskLiving: false,
                DisplayMode: GenogramDisplayMode.SymbolsOnly));
        symbolsOnly.Should().NotContain("class=\"person-card\"");
        var cardsOnly = GenogramSvg.Render(Doc(), SyntheticGenogram.Index,
            new GenogramOptions(MaskLiving: false,
                DisplayMode: GenogramDisplayMode.CardsOnly));
        cardsOnly.Should().Contain("class=\"person-card\"");
    }

    [Fact]
    public void LivingMaskedByDefault()
    {
        var svg = GenogramSvg.Render(Doc(), SyntheticGenogram.Index);
        svg.Should().NotContain("Maya Fictional");
        svg.Should().Contain("Living");
        // Deceased fictional grandparents still named.
        svg.Should().Contain("Walter Fictional");
    }

    [Fact]
    public void DnaOverlayBadgesMatchesAndFit()
    {
        var doc = Doc();
        doc.Dna!.KitsFor(SyntheticGenogram.Index).Should().HaveCount(2);
        doc.Dna.KitsFor(SyntheticGenogram.Father)
            .Should().OnlyContain(k => k.IsReconstructed);
        var cousin = doc.Dna.Matches.Single(m => m.PersonB == SyntheticGenogram.Cousin);
        cousin.FitVerdict.Should().Contain("fits expected");
        cousin.MrcaPartnerA.Should().Be(SyntheticGenogram.Grandfather);
        var half = doc.Dna.Matches.Single(m => m.IsHalf);
        half.Label.Should().Contain("half");

        var svg = GenogramSvg.Render(doc, SyntheticGenogram.Index,
            new GenogramOptions(MaskLiving: false, ShowClusters: true,
                SelectedMatchId: cousin.Id));
        svg.Should().Contain("class=\"dna-match\"");
        svg.Should().Contain("812 cM/27 seg");
        svg.Should().Contain("class=\"kit-badge\"");
        svg.Should().Contain("class=\"cluster-tint\"");
        svg.Should().Contain("MRCA");
        svg.Should().Contain("reconstructed");
    }

    [Fact]
    public void DnaStatusColoursBlackBlueOrange()
    {
        var doc = Doc();
        doc.Dna!.Matches.Should().Contain(m => m.Status == GenogramDnaStatus.Solid
            && m.StatusColor == "#111827");
        doc.Dna.Matches.Should().Contain(m => m.Status == GenogramDnaStatus.Unplaced
            && m.StatusColor == "#2563eb");
        new GenogramMatchOverlay(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            Guid.NewGuid(), Guid.NewGuid(), 900, 20, GenogramDnaStatus.AbnormalCm)
            .StatusColor.Should().Be("#ea580c");
    }

    [Fact]
    public void EmotionalDirectedKindsAndUnionKinds()
    {
        var doc = Doc();
        doc.Emotional.Should().Contain(e =>
            e.Kind == GenogramEmotionalKind.FocusedOn && e.IsDirected);
        doc.Unions.Should().Contain(u => u.Kind == GenogramUnionKind.Cohabitation);
        doc.Unions.Should().Contain(u => u.Kind == GenogramUnionKind.Committed);
        Enum.GetNames<GenogramEmotionalKind>().Should().Contain(
            ["Close", "VeryCloseFused", "Conflictual", "Distant", "CutOff",
             "Hostile", "CloseHostile", "FocusedOn", "Neglect", "Abuse"]);
        Enum.GetNames<GenogramUnionKind>().Should().Contain(
            ["Marriage", "Divorce", "Separation", "Cohabitation", "Engaged"]);
    }

    [Fact]
    public void LightThemeRenders()
    {
        GenogramSvg.Render(Doc(), SyntheticGenogram.Index,
            new GenogramOptions(DarkTheme: false))
            .Should().Contain("#ffffff");
    }
}
