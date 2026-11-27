using Application.Common.Images;
using Domain.Enums;

namespace Api.Helpers
{
    public static class ImageValidator
    {
        public const long MaxFileSize = 5 * 1024 * 1024; // 5 MB
        public const int MaxDimension = 4000; // 4000 pixels

        public static ImageValidationResult Validate(IFormFile file)
        {
            if (file is null || file.Length == 0)
                return ImageValidationResult.IsEmpty;

            if (file.Length > MaxFileSize)
                return ImageValidationResult.IsTooLarge;

            var data = new byte[file.Length];
            using (var stream = file.OpenReadStream())
            {
                stream.ReadExactly(data);
            }

            // Only JPEG, PNG and WEBP are recognised
            if (!ImageHeaderReader.TryRead(data, out var header))
                return ImageValidationResult.UnsupportedFormat;

            if (header.Width > MaxDimension || header.Height > MaxDimension)
                return ImageValidationResult.InvalidDimensions;

            return ImageValidationResult.Valid;
        }
    }
}
