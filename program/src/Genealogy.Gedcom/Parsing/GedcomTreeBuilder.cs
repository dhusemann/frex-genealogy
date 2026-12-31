using Genealogy.Gedcom.Models;

namespace Genealogy.Gedcom.Parsing;

public sealed class GedcomTreeBuilder
{
    public GedcomDocument Build(
        IReadOnlyList<GedcomLine> lines)
    {
        var document =
            new GedcomDocument();

        var stack =
            new Stack<GedcomNode>();

        GedcomLine? previous = null;

        foreach (var line in lines)
        {
            if (previous != null)
            {
                if (line.Level > previous.Level + 1)
                {
                    throw new FormatException(
                        $"Invalid level jump at line {line.LineNumber}");
                }
            }

            previous = line;

            var node = new GedcomNode
            {
                Level = line.Level,
                XrefId = line.XrefId,
                Tag = line.Tag,
                Value = line.Value
            };

            while (stack.Count > 0 &&
                   stack.Peek().Level >= node.Level)
            {
                stack.Pop();
            }

            if (stack.Count == 0)
            {
                document.Roots.Add(node);
            }
            else
            {
                node.Parent = stack.Peek();

                stack.Peek()
                    .Children
                    .Add(node);
            }

            if (!string.IsNullOrWhiteSpace(node.XrefId))
            {
                if (document.Records.ContainsKey(node.XrefId))
                {
                    throw new FormatException(
                        $"Duplicate XREF: {node.XrefId}");
                }

                document.Records.Add(
                    node.XrefId,
                    node);
            }

            stack.Push(node);
        }

        return document;
    }
}
