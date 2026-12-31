// Standard GEDCOM tag sets for validation. 5.5.1 set is the full
// lineage-linked vocabulary; 7.0 set is the full 7.0 vocabulary (verified against the
// official maximal70.ged, which exercises every standard tag)
// (CONC and several 5.5.1-only tags removed, new tags added).
// Custom underscore tags are never "unknown" — they are reported
// separately as Info grouped by tag (Ancestry _APID etc.).
namespace Genealogy.Gedcom.Validation;

public static class GedcomTagSets
{
    public static IReadOnlySet<string> ForVersion(string? version) =>
        version is not null && version.StartsWith("7", StringComparison.Ordinal)
            ? Gedcom70
            : Gedcom551;

    public static readonly IReadOnlySet<string> Gedcom551 =
        new HashSet<string>(StringComparer.Ordinal)
        {
            "ABBR", "ADDR", "ADR1", "ADR2", "ADR3", "ADOP", "AFN",
            "AGE", "AGNC", "ALIA", "ANCI", "ANUL", "ASSO", "AUTH",
            "BAPM", "BAPL", "BARM", "BASM", "BIRT", "BLES", "BLOB",
            "BURI", "CALN", "CAST", "CAUS", "CENS", "CHAN", "CHAR",
            "CHIL", "CHR", "CHRA", "CITY", "CONC", "CONF", "CONL",
            "CONT", "COPR", "CORP", "CREM", "CTRY", "DATA", "DATE",
            "DEAT", "DESC", "DESI", "DEST", "DIV", "DIVF", "DSCR",
            "EDUC", "EMAIL", "EMIG", "ENDL", "ENGA", "EVEN", "FACT",
            "FAM", "FAMC", "FAMF", "FAMS", "FAX", "FCOM", "FILE",
            "FORM", "GEDC", "GIVN", "GRAD", "HEAD", "HUSB", "IDNO",
            "IMMI", "INDI", "LANG", "LATI", "LONG", "MAP", "MARB",
            "MARC", "MARL", "MARR", "MARS", "MEDI", "NAME", "NATI",
            "NATU", "NCHI", "NICK", "NMR", "NOTE", "NPFX", "NSFX",
            "OBJE", "OCCU", "ORDI", "ORDN", "PAGE", "PEDI", "PHON",
            "PLAC", "POST", "PROB", "PROP", "PUBL", "QUAY", "REFN",
            "RELA", "RELI", "REPO", "RESI", "RESN", "RETI", "RFN",
            "RIN", "ROLE", "ROMN", "SEX", "SLGC", "SLGS", "SOUR",
            "SPFX", "SSN", "STAE", "STAT", "SUBM", "SUBN", "SURN",
            "TEMP", "TEXT", "TIME", "TITL", "TRLR", "TYPE", "VERS",
            "WIFE", "WILL", "WWW",
        };

    public static readonly IReadOnlySet<string> Gedcom70 =
        new HashSet<string>(StringComparer.Ordinal)
        {
            "ABBR", "ADDR", "ADOP", "AGE", "AGNC", "ALIA", "ANUL",
            "ASSO", "AUTH", "BAPM", "BARM", "BASM", "BIRT", "BLES",
            "BURI", "CALN", "CAST", "CAUS", "CENS", "CHAN", "CHIL",
            "CHR", "CHRA", "CITY", "CONF", "CONT", "COPR", "CORP",
            "CREA", "CREM", "CTRY", "DATA", "DATE", "DEAT", "DIV",
            "DIVF", "DSCR", "EDUC", "EMAIL", "EMIG", "ENGA", "EVEN",
            "EXID", "FACT", "FAM", "FAMC", "FAMS", "FAX", "FCOM",
            "FILE", "FORM", "GEDC", "GIVN", "GRAD", "HEAD", "HUSB",
            "IDNO", "IMMI", "INDI", "LANG", "LATI", "LONG", "MAP",
            "MARB", "MARC", "MARL", "MARR", "MARS", "MEDI", "MIME",
            "NAME", "NATI", "NATU", "NCHI", "NICK", "NMR", "NO",
            "NOTE", "NPFX", "NSFX", "OBJE", "OCCU", "ORDN", "PAGE",
            "PEDI", "PHON", "PHRASE", "PLAC", "POST", "PROB", "PROP",
            "PUBL", "QUAY", "REFN", "RELA", "RELI", "REPO", "RESI",
            "RESN", "RETI", "ROLE", "SCHMA", "SDATE", "SEX", "SNOTE",
            "SOUR", "SPFX", "SSN", "STAE", "STAT", "SUBM", "SURN",
            "TAG", "TEXT", "TIME", "TITL", "TRAN", "TRLR", "TYPE",
            "UID", "VERS", "WIFE", "WILL", "WWW",
            // LDS ordinances, crop/media geometry, misc 7.0 tags
            // (present in official maximal70.ged).
            "ANCI", "BAPL", "CONL", "CROP", "DESI", "DEST", "ENDL",
            "HEIGHT", "INIL", "LEFT", "SLGC", "SLGS", "TEMP", "TOP",
            "WIDTH",
        };

    /// <summary>Tags whose value is a pointer to another record.</summary>
    public static readonly IReadOnlySet<string> PointerTags =
        new HashSet<string>(StringComparer.Ordinal)
        {
            "ALIA", "ANCI", "ASSO", "CHIL", "DESI", "FAMC", "FAMS",
            "HUSB", "NOTE", "OBJE", "REPO", "SNOTE", "SOUR", "SUBM",
            "SUBN", "WIFE",
        };
}
