using Application.Common.Images;
using FluentAssertions;

namespace Application.Tests.Common
{
    public class ImageHeaderReaderTests
    {
        // Minimal headers, 640x480 unless stated otherwise
        private const string Png = "89504E470D0A1A0A 0000000D 49484452 00000280 000001E0 0806000000";
        private const string Jpeg = "FFD8 FFE00004 0000 FFC0000B 08 01E0 0280 01 011100";
        private const string ProgressiveJpegWithTables = "FFD8 FFC40004 0000 FFFFC2000B 08 01E0 0280 01 011100";
        private const string LossyWebp = "52494646 1A000000 57454250 56503820 0E000000 100200 9D012A 8002 E001 00000000";
        private const string LosslessWebp = "52494646 11000000 57454250 5650384C 05000000 2F 7FC27700";
        private const string ExtendedWebp = "52494646 16000000 57454250 56503858 0A000000 10000000 7F0200 DF0100";

        [Theory]
        [InlineData(Png, ImageFileFormat.Png)]
        [InlineData(Jpeg, ImageFileFormat.Jpeg)]
        [InlineData(ProgressiveJpegWithTables, ImageFileFormat.Jpeg)]
        [InlineData(LossyWebp, ImageFileFormat.Webp)]
        [InlineData(LosslessWebp, ImageFileFormat.Webp)]
        [InlineData(ExtendedWebp, ImageFileFormat.Webp)]
        public void TryRead_ReturnsFormatAndDimensions(string hex, ImageFileFormat expectedFormat)
        {
            var result = ImageHeaderReader.TryRead(Bytes(hex), out var header);

            result.Should().BeTrue();
            header.Should().Be(new ImageHeader(expectedFormat, 640, 480));
        }

        [Theory]
        [InlineData("")]
        [InlineData("47494638396101000100")] // GIF
        [InlineData("424D 3A000000 00000000 36000000")] // BMP
        [InlineData("49492A00 08000000 00000000")] // TIFF
        [InlineData("52494646 04000000 57415645 666D7420")] // RIFF, but WAVE
        [InlineData("89504E470D0A1A0A 0000000D 49484452 00000000 000001E0")] // zero width
        [InlineData("FFD8 FFDA0004 0000")] // scan data before any frame
        [InlineData("FFD8 FFE0FFFF 0000")] // segment longer than the file
        [InlineData("FFD8 FFD9")] // no frame at all
        public void TryRead_RejectsUnsupportedOrMalformedData(string hex)
        {
            ImageHeaderReader.TryRead(Bytes(hex), out _).Should().BeFalse();
        }

        [Theory]
        [InlineData(Png)]
        [InlineData(Jpeg)]
        [InlineData(ProgressiveJpegWithTables)]
        [InlineData(LossyWebp)]
        [InlineData(LosslessWebp)]
        [InlineData(ExtendedWebp)]
        public void TryRead_NeverThrowsOnTruncatedData(string hex)
        {
            var data = Bytes(hex);

            for (var length = 0; length < data.Length; length++)
            {
                var truncated = data[..length];
                var read = () => ImageHeaderReader.TryRead(truncated, out _);

                read.Should().NotThrow($"{length} bytes is a truncated file, not an error");
            }
        }

        private static byte[] Bytes(string hex) => Convert.FromHexString(hex.Replace(" ", string.Empty));
    }
}
