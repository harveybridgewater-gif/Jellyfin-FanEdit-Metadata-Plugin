using System;

namespace Jellyfin.Plugin.FaneditMetadata.Parsing;

/// <summary>
/// Reads the pixel size from the header of a JPEG, PNG, GIF or WebP file without decoding it,
/// so posters can be compared on any server OS.
/// </summary>
public static class ImageSize
{
    public static bool TryRead(ReadOnlySpan<byte> data, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (data.Length < 24)
        {
            return false;
        }

        // PNG: signature, then the IHDR chunk with big-endian width and height.
        if (data[0] == 0x89 && data[1] == (byte)'P' && data[2] == (byte)'N' && data[3] == (byte)'G')
        {
            width = BigEndian32(data[16..]);
            height = BigEndian32(data[20..]);
            return width > 0 && height > 0;
        }

        // GIF: "GIF8", little-endian 16-bit width and height.
        if (data[0] == (byte)'G' && data[1] == (byte)'I' && data[2] == (byte)'F')
        {
            width = data[6] | (data[7] << 8);
            height = data[8] | (data[9] << 8);
            return width > 0 && height > 0;
        }

        // WebP: RIFF....WEBP then a VP8 / VP8L / VP8X chunk.
        if (data.Length >= 30 && data[0] == (byte)'R' && data[1] == (byte)'I' && data[8] == (byte)'W' && data[9] == (byte)'E')
        {
            return TryWebP(data, out width, out height);
        }

        // JPEG: walk the segments to the first start-of-frame marker.
        if (data[0] == 0xFF && data[1] == 0xD8)
        {
            return TryJpeg(data, out width, out height);
        }

        return false;
    }

    private static bool TryJpeg(ReadOnlySpan<byte> data, out int width, out int height)
    {
        width = 0;
        height = 0;
        var i = 2;
        while (i + 9 < data.Length)
        {
            if (data[i] != 0xFF)
            {
                i++;
                continue;
            }

            var marker = data[i + 1];
            if (marker == 0xFF)
            {
                i++;
                continue;
            }

            // Markers without a length field.
            if (marker is 0xD8 or 0x01 || (marker >= 0xD0 && marker <= 0xD7))
            {
                i += 2;
                continue;
            }

            if (marker == 0xD9 || marker == 0xDA)
            {
                return false;
            }

            var length = (data[i + 2] << 8) | data[i + 3];
            var isStartOfFrame = marker >= 0xC0 && marker <= 0xCF && marker is not (0xC4 or 0xC8 or 0xCC);
            if (isStartOfFrame)
            {
                height = (data[i + 5] << 8) | data[i + 6];
                width = (data[i + 7] << 8) | data[i + 8];
                return width > 0 && height > 0;
            }

            if (length < 2)
            {
                return false;
            }

            i += 2 + length;
        }

        return false;
    }

    private static bool TryWebP(ReadOnlySpan<byte> data, out int width, out int height)
    {
        width = 0;
        height = 0;
        var chunk = data.Slice(12, 4);
        if (chunk.SequenceEqual("VP8X"u8))
        {
            width = 1 + (data[24] | (data[25] << 8) | (data[26] << 16));
            height = 1 + (data[27] | (data[28] << 8) | (data[29] << 16));
        }
        else if (chunk.SequenceEqual("VP8L"u8) && data[20] == 0x2F)
        {
            var bits = data[21] | (data[22] << 8) | (data[23] << 16) | (data[24] << 24);
            width = 1 + (bits & 0x3FFF);
            height = 1 + ((bits >> 14) & 0x3FFF);
        }
        else if (chunk.SequenceEqual("VP8 "u8))
        {
            width = (data[26] | (data[27] << 8)) & 0x3FFF;
            height = (data[28] | (data[29] << 8)) & 0x3FFF;
        }

        return width > 0 && height > 0;
    }

    private static int BigEndian32(ReadOnlySpan<byte> b) => (b[0] << 24) | (b[1] << 16) | (b[2] << 8) | b[3];
}
