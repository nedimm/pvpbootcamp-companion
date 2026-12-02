using System.IO.Compression;

namespace PvPBootcampCompanion;

/// <summary>A piece of a combat log to upload: whole lines only; End is the file position it reaches.</summary>
public sealed record LogPart(byte[] Text, long End);

/// <summary>
/// The new part of a combat log since the last upload, in pieces the server takes (whole lines, at most
/// <see cref="MaxPartBytes"/>). Each piece after the first line of the file gets that first line in front (the
/// COMBAT_LOG_VERSION header), so the server reads every piece the same way. A line WoW is still writing stays for the
/// next time.
/// </summary>
public static class LogParts
{
    public const int MaxPartBytes = 32 * 1024 * 1024;

    public static List<LogPart> Read(string path, long offset, int maxPartBytes = MaxPartBytes)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return Read(file, offset, maxPartBytes);
    }

    public static List<LogPart> Read(Stream file, long offset, int maxPartBytes = MaxPartBytes)
    {
        var length = file.Length;
        if (offset > length) offset = 0; // a new file under the same name
        var parts = new List<LogPart>();
        if (offset >= length) return parts;

        byte[] header = [];
        if (offset > 0)
        {
            file.Position = 0;
            header = ReadLine(file, 4096) ?? [];
        }

        var position = offset;
        var buffer = new byte[maxPartBytes];
        while (position < length)
        {
            file.Position = position;
            var want = (int)Math.Min(maxPartBytes - header.Length, length - position);
            var got = ReadFully(file, buffer, want);
            if (got == 0) break;
            var lastNewline = Array.LastIndexOf(buffer, (byte)'\n', got - 1);
            int take;
            if (lastNewline >= 0) take = lastNewline + 1;
            else if (got == maxPartBytes - header.Length) take = got; // one line longer than a piece: send it as it is
            else break; // the last line isn't finished yet
            var text = new byte[header.Length + take];
            header.CopyTo(text, 0);
            Array.Copy(buffer, 0, text, header.Length, take);
            position += take;
            parts.Add(new LogPart(text, position));
            if (header.Length == 0 && offset == 0)
            {
                // From the second piece on, the file's first line goes in front.
                file.Position = 0;
                header = ReadLine(file, 4096) ?? [];
            }
        }
        return parts;
    }

    public static byte[] Gzip(byte[] text)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal)) gzip.Write(text);
        return output.ToArray();
    }

    private static int ReadFully(Stream s, byte[] buffer, int count)
    {
        var total = 0;
        while (total < count)
        {
            var n = s.Read(buffer, total, count - total);
            if (n == 0) break;
            total += n;
        }
        return total;
    }

    private static byte[]? ReadLine(Stream s, int max)
    {
        var bytes = new List<byte>();
        int b;
        while (bytes.Count < max && (b = s.ReadByte()) >= 0)
        {
            bytes.Add((byte)b);
            if (b == '\n') return bytes.ToArray();
        }
        return null; // no complete first line
    }
}
