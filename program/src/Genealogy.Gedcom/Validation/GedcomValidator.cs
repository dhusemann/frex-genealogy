using System.Text.RegularExpressions;
using Genealogy.Gedcom.Models;

namespace Genealogy.Gedcom.Validation;

public sealed class GedcomValidator
{
    private static readonly Regex XrefRegex =
        new("^@[A-Za-z0-9_:\\.-]+@$",
            RegexOptions.Compiled);

    public void Validate(
        GedcomDocument document,
        GedcomParseResult result)
    {
        if (document.Header is null)
        {
            result.Issues.Add(
                new GedcomIssue
                {
                    Severity = GedcomSeverity.Error,
                    Message = "Missing HEAD record"
                });
        }

        if (document.Trailer is null)
        {
            result.Issues.Add(
                new GedcomIssue
                {
                    Severity = GedcomSeverity.Warning,
                    Message = "Missing TRLR record"
                });
        }

        foreach (var root in document.Roots)
        {
            ValidateNode(root, result);
        }
    }

    private static void ValidateNode(
        GedcomNode node,
        GedcomParseResult result)
    {
        if (node.XrefId != null &&
            !XrefRegex.IsMatch(node.XrefId))
        {
            result.Issues.Add(
                new GedcomIssue
                {
                    Severity = GedcomSeverity.Error,
                    Message =
                        $"Invalid XREF {node.XrefId}"
                });
        }

        foreach (var child in node.Children)
        {
            ValidateNode(child, result);
        }
    }
}
