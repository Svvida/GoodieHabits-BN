using System.Buffers.Binary;

namespace Application.Common.Images
{
    public enum ImageFileFormat
    {
        Jpeg,
        Png,
        Webp
    }

    public readonly record struct ImageHeader(ImageFileFormat Format, int Width, int Height);

    /// <summary>
    /// Reads the format and pixel dimensions of a JPEG, PNG or WEBP file from its header.
    /// Pixel data is never decoded, so a file with a valid header and a broken body passes here
    /// and is rejected by the image host that does decode it.
    /// </summary>
    public static class ImageHeaderReader
    {
        private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

        public static bool TryRead(ReadOnlySpan<byte> data, out ImageHeader header)
        {
            if (data.StartsWith(PngSignature))
                return TryReadPng(data, out header);

            if (data.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8]))
                return TryReadJpeg(data, out header);

            if (data.Length >= 16 && data.StartsWith("RIFF"u8) && data.Slice(8, 4).SequenceEqual("WEBP"u8))
                return TryReadWebp(data, out header);

            header = default;
            return false;
        }

        private static bool TryReadPng(ReadOnlySpan<byte> data, out ImageHeader header)
        {
            header = default;

            // Signature, then the IHDR chunk, which must come first: length, type, width, height
            if (data.Length < 24 || !data.Slice(12, 4).SequenceEqual("IHDR"u8))
                return false;

            var width = BinaryPrimitives.ReadUInt32BigEndian(data[16..]);
            var height = BinaryPrimitives.ReadUInt32BigEndian(data[20..]);

            if (width > int.MaxValue || height > int.MaxValue)
                return false;

            return TryCreate(ImageFileFormat.Png, (int)width, (int)height, out header);
        }

        private static bool TryReadJpeg(ReadOnlySpan<byte> data, out ImageHeader header)
        {
            header = default;
            var position = 2; // past the start-of-image marker

            // Walk the segments until a start-of-frame one, which carries the dimensions
            while (position < data.Length)
            {
                // Like common decoders, tolerate stray bytes between segments
                var next = data[position..].IndexOf((byte)0xFF);
                if (next < 0)
                    return false;

                position += next;
                while (position < data.Length && data[position] == 0xFF)
                    position++; // fill bytes

                if (position >= data.Length)
                    return false;

                var marker = data[position++];

                if (marker is 0x00 or 0x01 or (>= 0xD0 and <= 0xD8))
                    continue; // markers without a payload

                if (marker is 0xD9 or 0xDA)
                    return false; // end of image or start of scan before any frame

                if (position + 2 > data.Length)
                    return false;

                int length = BinaryPrimitives.ReadUInt16BigEndian(data[position..]);
                if (length < 2 || position + length > data.Length)
                    return false;

                // C0-CF are start-of-frame markers, apart from DHT (C4), JPG (C8) and DAC (CC)
                if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
                {
                    if (length < 7)
                        return false;

                    // length (2), precision (1), height (2), width (2)
                    var height = BinaryPrimitives.ReadUInt16BigEndian(data[(position + 3)..]);
                    var width = BinaryPrimitives.ReadUInt16BigEndian(data[(position + 5)..]);

                    return TryCreate(ImageFileFormat.Jpeg, width, height, out header);
                }

                position += length;
            }

            return false;
        }

        private static bool TryReadWebp(ReadOnlySpan<byte> data, out ImageHeader header)
        {
            header = default;
            var chunkType = data.Slice(12, 4);

            // The first chunk's payload starts at offset 20
            if (chunkType.SequenceEqual("VP8 "u8))
            {
                // Lossy: a key frame (low bit clear), then the start code, then 14-bit width and height
                if (data.Length < 30 || (data[20] & 0x01) != 0 || !data.Slice(23, 3).SequenceEqual((ReadOnlySpan<byte>)[0x9D, 0x01, 0x2A]))
                    return false;

                var width = BinaryPrimitives.ReadUInt16LittleEndian(data[26..]) & 0x3FFF;
                var height = BinaryPrimitives.ReadUInt16LittleEndian(data[28..]) & 0x3FFF;

                return TryCreate(ImageFileFormat.Webp, width, height, out header);
            }

            if (chunkType.SequenceEqual("VP8L"u8))
            {
                // Lossless: a signature byte, then width-1 and height-1 packed as two 14-bit values
                if (data.Length < 25 || data[20] != 0x2F)
                    return false;

                var bits = BinaryPrimitives.ReadUInt32LittleEndian(data[21..]);
                var width = (int)(bits & 0x3FFF) + 1;
                var height = (int)((bits >> 14) & 0x3FFF) + 1;

                return TryCreate(ImageFileFormat.Webp, width, height, out header);
            }

            if (chunkType.SequenceEqual("VP8X"u8))
            {
                // Extended: flags and reserved bytes, then 24-bit canvas width-1 and height-1
                if (data.Length < 30)
                    return false;

                var width = ReadUInt24LittleEndian(data[24..]) + 1;
                var height = ReadUInt24LittleEndian(data[27..]) + 1;

                return TryCreate(ImageFileFormat.Webp, width, height, out header);
            }

            return false;
        }

        private static int ReadUInt24LittleEndian(ReadOnlySpan<byte> data) => data[0] | (data[1] << 8) | (data[2] << 16);

        private static bool TryCreate(ImageFileFormat format, int width, int height, out ImageHeader header)
        {
            var isValid = width > 0 && height > 0;
            header = isValid ? new ImageHeader(format, width, height) : default;
            return isValid;
        }
    }
}
