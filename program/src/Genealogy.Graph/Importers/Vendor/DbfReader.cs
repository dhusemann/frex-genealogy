// Minimal DBF (dBase III/IV + Visual FoxPro) reader for TMG
// project tables. No heavy dependencies: header, field
// descriptors, fixed-width records, deleted-row flag, and memo
// fields (.fpt VFP / .dbt dBase) when the memo file sits beside
// the table. Read-only; values surface as strings (dates ISO
// where the field type says so) for the alias-mapping layer.
using System.Globalization;
using System.Text;

namespace Genealogy.Graph.Importers.Vendor;

public sealed record DbfField(string Name, char Type, int Length, int Decimals);

public sealed record DbfTable(
    string Name,
    IReadOnlyList<DbfField> Fields,
    IReadOnlyList<IReadOnlyDictionary<string, string?>> Rows,
    int DeletedRows,
    IReadOnlyList<string> Warnings);

public static class DbfReader
{
    /// <summary>Parse DBF bytes; memoBytes is the sibling .fpt/.dbt
    /// content when available (memo fields then resolve to text).</summary>
    public static DbfTable Parse(
        string name, byte[] content, byte[]? memoBytes = null)
    {
        var warnings = new List<string>();
        if (content.Length < 32)
            throw new InvalidDataException(
                $"'{name}' is too small to be a DBF table.");
        // 0x02 FoxBASE, 0x03 dBase III, 0x30/0x31/0x32 VFP,
        // 0x83/0x8B dBase III/IV with memo, 0xF5 FoxPro with memo.
        var version = content[0];
        var recordCount = BitConverter.ToUInt32(content, 4);
        var headerLength = BitConverter.ToUInt16(content, 8);
        var recordLength = BitConverter.ToUInt16(content, 10);
        if (headerLength < 33 || recordLength == 0
            || headerLength > content.Length)
            throw new InvalidDataException(
                $"'{name}' has an implausible DBF header "
                + $"(version 0x{version:X2}, header {headerLength}, "
                + $"record {recordLength}).");

        var fields = new List<DbfField>();
        for (var offset = 32; offset + 32 <= headerLength; offset += 32)
        {
            if (content[offset] == 0x0D) break; // header terminator
            var fieldName = DecodeText(content.AsSpan(offset, 11))
                .TrimEnd('\0', ' ');
            if (fieldName.Length == 0) continue;
            var type = (char)content[offset + 11];
            var length = content[offset + 16];
            var decimals = content[offset + 17];
            // VFP integer/datetime fields store length differently;
            // fixed sizes by type win over the descriptor byte.
            length = type switch
            {
                'I' => 4,
                'Y' => 8,
                'T' => 8,
                'B' => 8,
                'L' => 1,
                'D' => 8,
                _ => length,
            };
            fields.Add(new DbfField(fieldName, type, length, decimals));
        }
        if (fields.Count == 0)
            throw new InvalidDataException(
                $"'{name}' DBF header lists no fields.");

        var memo = memoBytes is null ? null : new MemoFile(memoBytes);
        var rows = new List<IReadOnlyDictionary<string, string?>>();
        var deleted = 0;
        for (var i = 0; i < recordCount; i++)
        {
            var start = headerLength + (long)i * recordLength;
            if (start + recordLength > content.Length)
            {
                warnings.Add(
                    $"Table {name}: header claims {recordCount} records "
                    + $"but file ends at record {i}; rest ignored.");
                break;
            }
            var record = content.AsSpan((int)start, recordLength);
            if (record[0] == (byte)'*') { deleted++; continue; }
            var row = new Dictionary<string, string?>(
                StringComparer.OrdinalIgnoreCase);
            var pos = 1; // deletion flag byte
            foreach (var field in fields)
            {
                if (pos + field.Length > record.Length)
                {
                    row[field.Name] = null;
                    continue;
                }
                row[field.Name] = ReadValue(
                    record.Slice(pos, field.Length), field, memo,
                    name, warnings);
                pos += field.Length;
            }
            rows.Add(row);
        }
        return new DbfTable(name, fields, rows, deleted, warnings);
    }

    private static string? ReadValue(
        ReadOnlySpan<byte> raw, DbfField field, MemoFile? memo,
        string tableName, List<string> warnings)
    {
        switch (field.Type)
        {
            case 'C':
            {
                var text = DecodeText(raw).TrimEnd(' ', '\0');
                return text.Length == 0 ? null : text;
            }
            case 'N':
            case 'F':
            {
                var text = Encoding.ASCII.GetString(raw).Trim();
                return text.Length == 0 ? null : text;
            }
            case 'D':
            {
                var text = Encoding.ASCII.GetString(raw).Trim();
                if (text.Length == 8
                    && DateTime.TryParseExact(text, "yyyyMMdd",
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out var date))
                    return date.ToString("yyyy-MM-dd",
                        CultureInfo.InvariantCulture);
                return text.Length == 0 || text == "00000000"
                    ? null : text;
            }
            case 'L':
            {
                var c = (char)raw[0];
                return c is 'T' or 't' or 'Y' or 'y' ? "true"
                    : c is 'F' or 'f' or 'N' or 'n' ? "false" : null;
            }
            case 'I':
                return BitConverter.ToInt32(raw).ToString(
                    CultureInfo.InvariantCulture);
            case 'Y':
                return (BitConverter.ToInt64(raw) / 10000m).ToString(
                    CultureInfo.InvariantCulture);
            case 'B':
                return BitConverter.ToDouble(raw).ToString(
                    CultureInfo.InvariantCulture);
            case 'T':
            {
                // VFP datetime: Julian day + milliseconds.
                var julian = BitConverter.ToInt32(raw);
                var millis = BitConverter.ToInt32(raw[4..]);
                if (julian == 0) return null;
                var date = DateTime.FromOADate(julian - 2415019)
                    .AddMilliseconds(millis);
                return date.ToString("yyyy-MM-dd HH:mm:ss",
                    CultureInfo.InvariantCulture);
            }
            case 'M':
            case 'G':
            case 'P':
            {
                // Memo pointer: ASCII block number (dBase) or
                // 4-byte binary block number (VFP, length 4).
                long block;
                if (field.Length == 4)
                    block = BitConverter.ToUInt32(raw);
                else
                {
                    var text = Encoding.ASCII.GetString(raw).Trim();
                    if (!long.TryParse(text, out block)) return null;
                }
                if (block == 0) return null;
                if (memo is null)
                {
                    if (!warnings.Any(w => w.Contains("memo file")))
                        warnings.Add(
                            $"Table {tableName}: memo field "
                            + $"'{field.Name}' present but no .fpt/.dbt "
                            + "memo file supplied; memo text lost.");
                    return null;
                }
                return memo.Read(block);
            }
            default:
            {
                var text = DecodeText(raw).TrimEnd(' ', '\0');
                return text.Length == 0 ? null : text;
            }
        }
    }

    /// <summary>Windows-1252-ish decode without the CodePages
    /// package (TMG-era text). ASCII passes through; 0x80-0x9F
    /// maps through the cp1252 table; rest is Latin-1.</summary>
    internal static string DecodeText(ReadOnlySpan<byte> raw)
    {
        Span<char> chars = stackalloc char[raw.Length];
        for (var i = 0; i < raw.Length; i++)
        {
            var b = raw[i];
            chars[i] = b switch
            {
                < 0x80 => (char)b,
                0x80 => '€', 0x82 => '‚', 0x83 => 'ƒ', 0x84 => '„',
                0x85 => '…', 0x86 => '†', 0x87 => '‡', 0x88 => 'ˆ',
                0x89 => '‰', 0x8A => 'Š', 0x8B => '‹', 0x8C => 'Œ',
                0x8E => 'Ž', 0x91 => '‘', 0x92 => '’', 0x93 => '“',
                0x94 => '”', 0x95 => '•', 0x96 => '–', 0x97 => '—',
                0x98 => '˜', 0x99 => '™', 0x9A => 'š', 0x9B => '›',
                0x9C => 'œ', 0x9E => 'ž', 0x9F => 'Ÿ',
                _ => (char)b,
            };
        }
        return new string(chars);
    }

    /// <summary>VFP .fpt / dBase .dbt memo blocks.</summary>
    private sealed class MemoFile(byte[] content)
    {
        // VFP: block size at offset 6 (big-endian u16), each memo
        // has an 8-byte header (type + length, big-endian).
        // dBase III .dbt: 512-byte blocks, text to 0x1A.
        private readonly int _blockSize = content.Length >= 8
            ? Math.Max(1, (content[6] << 8) | content[7])
            : 512;

        public string? Read(long block)
        {
            var start = block * _blockSize;
            if (start < 0 || start >= content.Length) return null;
            // VFP memo header check: type 0/1/2 + plausible length.
            if (start + 8 <= content.Length)
            {
                var type = (content[start] << 24) | (content[start + 1] << 16)
                    | (content[start + 2] << 8) | content[start + 3];
                var length = (content[start + 4] << 24)
                    | (content[start + 5] << 16)
                    | (content[start + 6] << 8) | content[start + 7];
                if (type is 0 or 1 or 2 && length > 0
                    && start + 8 + length <= content.Length)
                {
                    return DecodeText(content.AsSpan(
                        (int)start + 8, length)).TrimEnd('\0', ' ');
                }
            }
            // dBase style: raw text until 0x1A or block end chain.
            var end = (int)start;
            while (end < content.Length && content[end] != 0x1A) end++;
            var text = DecodeText(content.AsSpan((int)start, end - (int)start))
                .TrimEnd('\0', ' ', '\r', '\n');
            return text.Length == 0 ? null : text;
        }
    }
}
