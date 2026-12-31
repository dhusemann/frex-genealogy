using Genealogy.Gedcom.Models;

namespace Genealogy.Gedcom.Parsing;

public static class GedcomTextProcessor
{
    public static void Process(
        GedcomDocument document)
    {
        foreach (var root in document.Roots)
        {
            ProcessNode(root);
        }
    }

    private static void ProcessNode(
        GedcomNode node)
    {
        foreach (var child in node.Children)
        {
            ProcessNode(child);
        }

        if (node.Children.Count == 0)
            return;

        var text =
            node.Value ?? string.Empty;

        foreach (var child in node.Children)
        {
            switch (child.Tag)
            {
                case "CONC":
                    text += child.Value ?? "";
                    break;

                case "CONT":
                    text += Environment.NewLine;
                    text += child.Value ?? "";
                    break;
            }
        }

        if (text.Length > 0)
        {
            node.Value = text;
        }
    }
}
