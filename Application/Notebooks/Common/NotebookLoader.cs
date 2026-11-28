using Domain.Exceptions;
using Domain.Interfaces;
using Domain.Models;

namespace Application.Notebooks.Common
{
    internal static class NotebookLoader
    {
        /// <summary>
        /// The user's notebook with its entries, tracked — or a 404 when it doesn't exist or belongs to someone
        /// else (never a 403: that would confirm the id exists).
        /// </summary>
        public static async Task<Notebook> LoadOwnedAsync(
            IUnitOfWork unitOfWork, int notebookId, int userProfileId, CancellationToken cancellationToken)
        {
            return await unitOfWork.Notebooks
                .GetOwnedByIdAsync(notebookId, userProfileId, asNoTracking: false, cancellationToken)
                .ConfigureAwait(false)
                ?? throw new NotFoundException($"Notebook with ID {notebookId} not found.");
        }
    }
}
