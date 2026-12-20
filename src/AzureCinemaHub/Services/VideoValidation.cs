using System.Buffers.Binary;

namespace AzureCinemaHub.Services;

public static class VideoValidation
{
    public const long MaxBytes = 50 * 1024 * 1024;
    public const long MaxRequestBytes = MaxBytes + 128 * 1024;
    private static readonly HashSet<string> Brands = new(StringComparer.Ordinal)
        { "isom", "iso2", "iso4", "iso5", "iso6", "mp41", "mp42", "avc1", "dash", "M4V ", "MSNV" };

    public static async Task<bool> IsMp4Async(IFormFile file, CancellationToken ct)
    {
        if (file.Length is < 16 or > MaxBytes ||
            !string.Equals(Path.GetExtension(file.FileName), ".mp4", StringComparison.OrdinalIgnoreCase))
            return false;
        await using var stream = file.OpenReadStream();
        var header = new byte[16];
        try { await stream.ReadExactlyAsync(header, ct); }
        catch (EndOfStreamException) { return false; }
        var size = BinaryPrimitives.ReadUInt32BigEndian(header);
        if (size < 16 || size > file.Length || size > 4096 || (size - 16) % 4 != 0 || !header.AsSpan(4, 4).SequenceEqual("ftyp"u8))
            return false;
        var accepted = Brands.Contains(System.Text.Encoding.ASCII.GetString(header, 8, 4));
        var brand = new byte[4];
        for (var remaining = (int)size - 16; !accepted && remaining > 0; remaining -= 4)
        {
            await stream.ReadExactlyAsync(brand, ct);
            accepted = Brands.Contains(System.Text.Encoding.ASCII.GetString(brand));
        }
        if (!accepted || !stream.CanSeek) return false;

        // Check top-level ISO BMFF structure without decoding or trusting an uploaded MIME type.
        // Browser decoding still depends on its codec support.
        stream.Position = size;
        bool metadata = false, media = false;
        var box = new byte[8];
        for (var count = 0; count < 2048 && stream.Position < file.Length; count++)
        {
            var start = stream.Position;
            if (file.Length - start < 8) return false;
            await stream.ReadExactlyAsync(box, ct);
            var name = System.Text.Encoding.ASCII.GetString(box, 4, 4);
            ulong bytes = BinaryPrimitives.ReadUInt32BigEndian(box);
            if (bytes == 1)
            {
                if (file.Length - start < 16) return false;
                await stream.ReadExactlyAsync(box, ct);
                bytes = BinaryPrimitives.ReadUInt64BigEndian(box);
            }
            else if (bytes == 0) bytes = (ulong)(file.Length - start);
            if (bytes < (ulong)(stream.Position - start) || bytes > (ulong)(file.Length - start)) return false;
            metadata |= name == "moov" && bytes > 8;
            media |= name == "mdat" && bytes > 8;
            stream.Position = start + (long)bytes;
        }
        return stream.Position == file.Length && metadata && media;
    }
}
