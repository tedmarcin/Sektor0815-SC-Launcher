using System.Buffers.Binary;

namespace Sektor;

internal static class EnglishSource
{
    internal static string Load(string root, string build, CancellationToken token)
    {
        try { return ReadEnglish(root, build, token); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            OverflowException or ZstdSharp.ZstdException or System.Text.DecoderFallbackException)
        {
            throw new InvalidDataException(T("BaseMismatch"), ex);
        }
    }

    // Read the ZIP64 directory in fixed-size windows. Never load the full P4K into RAM.
    static ushort U16(ReadOnlySpan<byte> b, int i) => BinaryPrimitives.ReadUInt16LittleEndian(b[i..]);
    static uint U32(ReadOnlySpan<byte> b, int i) => BinaryPrimitives.ReadUInt32LittleEndian(b[i..]);
    static long I64(ReadOnlySpan<byte> b, int i) => BinaryPrimitives.ReadInt64LittleEndian(b[i..]);
    static byte[] Read(FileStream f, long pos, int count)
    {
        if (pos < 0 || count < 0 || count > 67108864 || pos > f.Length - count) throw new InvalidDataException(T("BaseMismatch"));
        var b = new byte[count]; f.Position = pos; f.ReadExactly(b); return b;
    }
    static string ReadEnglish(string root, string build, CancellationToken token)
    {
        string file = Path.Combine(root, "Data.p4k");
        var stamp = File.GetLastWriteTimeUtc(file);
        using var f = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        var length = f.Length;
        var tail = Read(f, length - Math.Min(length, 66000), (int)Math.Min(length, 66000));
        int end = tail.AsSpan().LastIndexOf("PK\x05\x06"u8);
        if (end < 20 || U32(tail, end - 20) != 0x07064b50) throw new InvalidDataException(T("BaseMismatch"));
        var zip = Read(f, I64(tail, end - 12), 56);
        if (U32(zip, 0) != 0x06064b50) throw new InvalidDataException(T("BaseMismatch"));
        long start = I64(zip, 48), limit = checked(start + I64(zip, 40));
        if (start < 0 || limit > length || start >= limit) throw new InvalidDataException(T("BaseMismatch"));
        const int block = 4 * 1024 * 1024;
        byte[] chunk = new byte[block + 256];
        ReadOnlySpan<byte> name = @"Data\Localization\english\global.ini"u8;
        for (long at = limit; at > start;)
        {
            token.ThrowIfCancellationRequested();
            long from = Math.Max(start, at - block);
            int size = (int)Math.Min(limit - from, block + 256);
            f.Position = from; f.ReadExactly(chunk.AsSpan(0, size));
            int idx = chunk.AsSpan(0, size).IndexOf(name);
            at = from;
            if (idx < 0) continue;
            var h = Read(f, from + idx - 46, 46 + name.Length + 28);
            if (U32(h, 0) != 0x02014b50 || U16(h, 28) != name.Length) continue;
            int extra = 46 + name.Length;
            if (U16(h, extra) != 1 || U16(h, extra + 2) < 24 || U32(h, 20) != uint.MaxValue ||
                U32(h, 24) != uint.MaxValue || U32(h, 42) != uint.MaxValue || (U16(h, 8) & 1) != 0)
                throw new InvalidDataException(T("BaseMismatch"));
            int raw = checked((int)I64(h, extra + 4)), packed = checked((int)I64(h, extra + 12));
            long offset = I64(h, extra + 20);
            var local = Read(f, offset, 30 + name.Length);
            if (U32(local, 0) != 0x04034b50 || (U16(local, 6) & 1) != 0 || U16(local, 26) != name.Length ||
                !local.AsSpan(30).SequenceEqual(name) || raw < 1 || raw > 67108864)
                throw new InvalidDataException(T("BaseMismatch"));
            byte[] data = Read(f, offset + 30 + name.Length + U16(local, 28), packed);
            if (U16(h, 10) is 100 or 93)
            {
                using var decoder = new ZstdSharp.Decompressor();
                data = decoder.Unwrap(data, raw).ToArray();
            }
            else if (U16(h, 10) != 0) throw new InvalidDataException(T("BaseMismatch"));
            if (data.Length != raw || length != f.Length || stamp != File.GetLastWriteTimeUtc(file) || build != GameFiles.TryBuild(root))
                throw new InvalidDataException(T("BaseMismatch"));
            return GameFiles.Decode(data);
        }
        throw new InvalidDataException(T("BaseMismatch"));
    }
}
