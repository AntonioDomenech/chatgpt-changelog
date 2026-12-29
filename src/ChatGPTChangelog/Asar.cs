using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ChatGPTChangelog;

// ASAR is a Chromium pickle containing a JSON directory followed by packed file bytes.
// Read in place. Never use an archive member name as a filesystem path or execute JS.
internal static class Asar
{
    const int MaxHeader = 64 * 1024 * 1024;
    const int MaxScript = 96 * 1024 * 1024;
    const long MaxTotal = 1L << 30;
    static readonly UTF8Encoding Utf8 = new(false, true);

    public static ArchiveStats Read(string path, Action<string> accept)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var hash = Convert.ToHexStringLower(SHA256.HashData(file));
        file.Position = 0;
        Span<byte> header = stackalloc byte[16];
        file.ReadExactly(header);
        var headerLength = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        var jsonLength = BinaryPrimitives.ReadUInt32LittleEndian(header[12..]);
        if (BinaryPrimitives.ReadUInt32LittleEndian(header) != 4 ||
            headerLength is < 8 or > MaxHeader ||
            BinaryPrimitives.ReadUInt32LittleEndian(header[8..]) != headerLength - 4 ||
            jsonLength == 0 || jsonLength > headerLength - 8 ||
            8L + headerLength > file.Length)
            throw new InvalidDataException("Invalid ASAR header in " + Path.GetFileName(path));

        var json = new byte[jsonLength];
        file.ReadExactly(json);
        using var index = JsonDocument.Parse(json);
        var entries = new List<(long Offset, int Size)>();
        Collect(index.RootElement.GetProperty("files"), entries);
        long total = 0, end = 0;
        // The packager may point two names at the same bytes.
        var scripts = entries.Distinct().OrderBy(item => item.Offset).ToArray();
        foreach (var (offset, size) in scripts)
        {
            if (offset < end || size < 0 || size > MaxScript ||
                offset > file.Length - 8L - headerLength - size || (total += size) > MaxTotal)
                throw new InvalidDataException("Invalid or overlapping ASAR script range.");
            end = offset + size;
            file.Position = 8L + headerLength + offset;
            var bytes = GC.AllocateUninitializedArray<byte>(size);
            file.ReadExactly(bytes);
            accept(Utf8.GetString(bytes));
        }
        if (entries.Count == 0) throw new InvalidDataException("No packed JavaScript resources found.");
        return new(hash, scripts.Length, 0);
    }

    static void Collect(JsonElement files, List<(long, int)> entries)
    {
        foreach (var member in files.EnumerateObject())
        {
            var node = member.Value;
            if (node.TryGetProperty("files", out var nested)) Collect(nested, entries);
            else if ((member.Name.EndsWith(".js", StringComparison.OrdinalIgnoreCase) ||
                      member.Name.EndsWith(".mjs", StringComparison.OrdinalIgnoreCase)) &&
                     !node.TryGetProperty("link", out _) &&
                     !(node.TryGetProperty("unpacked", out var unpacked) && unpacked.GetBoolean()))
            {
                var size = node.GetProperty("size").GetInt32();
                if (size == 0) continue;
                if (!long.TryParse(node.GetProperty("offset").GetString(), out var offset) || offset < 0)
                    throw new InvalidDataException("Invalid ASAR offset.");
                entries.Add((offset, size));
            }
        }
    }
}
