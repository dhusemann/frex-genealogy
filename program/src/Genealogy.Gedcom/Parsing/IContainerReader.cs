// NEW SCAFFOLD (not extracted): GedZipReader in the chat implements
// IContainerReader, but the interface itself was never defined there.
namespace Genealogy.Gedcom.Parsing;

public interface IContainerReader
{
    Stream OpenGedcom();
}
