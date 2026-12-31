using Genealogy.Gedcom.Models;

namespace Genealogy.Gedcom.Parsing;

public sealed class GedcomReferenceResolver
{
    private static readonly HashSet<string>
        ReferenceTags =
        [
            "HUSB",
            "WIFE",
            "CHIL",
            "FAMC",
            "FAMS",
            "SOUR",
            "OBJE",
            "REPO",
            "SUBM"
        ];

    public void Validate(
        GedcomDocument document,
        GedcomParseResult result)
    {
        foreach (var root in document.Roots)
        {
            Visit(
                root,
                document,
                result);
        }
    }

    private static void Visit(
        GedcomNode node,
        GedcomDocument document,
        GedcomParseResult result)
    {
        if (ReferenceTags.Contains(node.Tag) &&
            node.Value != null &&
            node.Value.StartsWith('@') &&
            node.Value.EndsWith('@'))
        {
            if (!document.Records.ContainsKey(node.Value))
            {
                result.Issues.Add(
                    new GedcomIssue
                    {
                        Severity =
                            GedcomSeverity.Error,

                        Message =
                            $"Broken reference '{node.Value}'"
                    });
            }
        }

        foreach (var child in node.Children)
        {
            Visit(
                child,
                document,
                result);
        }
    }
}
