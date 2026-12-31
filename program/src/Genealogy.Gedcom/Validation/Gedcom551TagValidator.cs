using Genealogy.Gedcom.Models;

namespace Genealogy.Gedcom.Validation;

public sealed class Gedcom551TagValidator
{
    private static readonly HashSet<string> ValidTags =
    [
        "HEAD",
        "TRLR",
        "INDI",
        "FAM",
        "NAME",
        "SEX",
        "BIRT",
        "DEAT",
        "DATE",
        "PLAC",
        "NOTE",
        "SOUR",
        "OBJE",
        "HUSB",
        "WIFE",
        "CHIL",
        "MARR",
        "DIV",
        "FAMC",
        "FAMS",
        "REPO",
        "SUBM",
        "GEDC",
        "VERS",
        "CHAR",
        "FILE",
        "FORM"
    ];

    public void Validate(
        GedcomDocument document,
        GedcomParseResult result)
    {
        foreach (var root in document.Roots)
        {
            ValidateNode(root, result);
        }
    }

    private static void ValidateNode(
        GedcomNode node,
        GedcomParseResult result)
    {
        if (!ValidTags.Contains(node.Tag) &&
            !node.Tag.StartsWith("_",
                StringComparison.Ordinal))
        {
            result.Issues.Add(
                new GedcomIssue
                {
                    Severity = GedcomSeverity.Warning,
                    Message =
                        $"Unknown GEDCOM tag '{node.Tag}'"
                });
        }

        foreach (var child in node.Children)
        {
            ValidateNode(child, result);
        }
    }
}
