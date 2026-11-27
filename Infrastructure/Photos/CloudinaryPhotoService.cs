using System.Net;
using Application.Common.Interfaces;
using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Domain.Exceptions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Infrastructure.Photos
{
    public class CloudinaryPhotoService(Cloudinary cloudinary, IOptions<CloudinarySettings> settings, ILogger<CloudinaryPhotoService> logger) : IPhotoService
    {
        private readonly CloudinarySettings _settings = settings.Value;
        public async Task<string> UploadPhotoAsync(Stream fileStream, string fileName, int userProfileId)
        {
            var publicId = $"{userProfileId}";

            var uploadParams = new ImageUploadParams()
            {
                File = new FileDescription(fileName, fileStream),
                PublicId = publicId,
                Overwrite = true,
                Folder = _settings.AvatarsFolder,
                UniqueFilename = false,
                Invalidate = true,
                Transformation = new Transformation()
                    .Quality("auto").Width(400).Height(400).Crop("thumb").Gravity("face")
            };

            var uploadResult = await cloudinary.UploadAsync(uploadParams).ConfigureAwait(false);

            // Failures come back on the result rather than as exceptions, with no public ID to store
            if (uploadResult.Error is not null)
            {
                logger.LogWarning("Cloudinary upload failed with {StatusCode}: {Error}", uploadResult.StatusCode, uploadResult.Error.Message);

                throw uploadResult.StatusCode == HttpStatusCode.BadRequest
                    ? new InvalidArgumentException("The image could not be processed.")
                    : new AppException("Image upload failed. Please try again later.", (int)HttpStatusCode.BadGateway);
            }

            return uploadResult.PublicId;
        }

        public async Task DeletePhotoAsync(string avatarUrl)
        {
            var deletionParams = new DeletionParams(avatarUrl)
            {
                Invalidate = true
            };
            await cloudinary.DestroyAsync(deletionParams).ConfigureAwait(false);
        }
    }
}
