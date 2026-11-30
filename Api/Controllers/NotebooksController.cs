using Api.Helpers;
using Application.Notebooks.Commands.AppendNotebookEntry;
using Application.Notebooks.Commands.CreateNotebook;
using Application.Notebooks.Commands.DeleteNotebook;
using Application.Notebooks.Commands.ReorderNotebooks;
using Application.Notebooks.Commands.ReplaceNotebookEntries;
using Application.Notebooks.Commands.SetNotebookArchived;
using Application.Notebooks.Commands.SetNotebookEntryChecked;
using Application.Notebooks.Commands.SetNotebookPinned;
using Application.Notebooks.Commands.UpdateNotebook;
using Application.Notebooks.Dtos;
using Application.Notebooks.Queries.GetNotebookById;
using Application.Notebooks.Queries.GetNotebooks;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    /// <summary>
    /// Notes, checklists and catalogs (docs/notebooks-module.md). Every write that touches a notebook
    /// returns the whole notebook, so the client repaints from one response.
    /// </summary>
    [ApiController]
    [Authorize]
    [Route("api/notebooks")]
    // Error bodies come in three shapes (docs/notebooks-api-schema.ts), so no single schema is claimed for them.
    [ProducesErrorResponseType(typeof(void))]
    public class NotebooksController(ISender sender) : ControllerBase
    {
        /// <summary>
        /// The grid — pinned first, then manual order — with counts and a short preview per card.
        /// <para>
        /// <c>search</c>: every word must appear in the notebook's title or in any of its entries. When searching,
        /// an omitted <c>archived</c> covers the archive too; without a search it defaults to the main grid.
        /// </para>
        /// </summary>
        [HttpGet]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<ActionResult<IEnumerable<NotebookSummaryDto>>> GetAsync(
            [FromQuery] bool? archived = null, [FromQuery] string? search = null, CancellationToken cancellationToken = default)
        {
            var query = new GetNotebooksQuery(User.GetCurrentUserProfileId(), archived, search);
            return Ok(await sender.Send(query, cancellationToken).ConfigureAwait(false));
        }

        [HttpGet("{id:int}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<NotebookDto>> GetByIdAsync(int id, CancellationToken cancellationToken = default)
        {
            var query = new GetNotebookByIdQuery(id, User.GetCurrentUserProfileId());
            return Ok(await sender.Send(query, cancellationToken).ConfigureAwait(false));
        }

        /// <summary>Creates a notebook at the top of the grid, optionally with its first entries.</summary>
        [HttpPost]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status409Conflict)]
        public async Task<ActionResult<NotebookDto>> CreateAsync(
            [FromBody] CreateNotebookRequest request, CancellationToken cancellationToken = default)
        {
            var command = new CreateNotebookCommand(
                request.Title ?? string.Empty, request.Kind, request.ColorHex, request.Entries ?? [], User.GetCurrentUserProfileId());
            return Ok(await sender.Send(command, cancellationToken).ConfigureAwait(false));
        }

        /// <summary>Title and colour. The kind is fixed at create.</summary>
        [HttpPut("{id:int}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<NotebookDto>> UpdateAsync(
            int id, [FromBody] UpdateNotebookRequest request, CancellationToken cancellationToken = default)
        {
            var command = new UpdateNotebookCommand(id, request.Title, request.ColorHex, User.GetCurrentUserProfileId());
            return Ok(await sender.Send(command, cancellationToken).ConfigureAwait(false));
        }

        [HttpDelete("{id:int}")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<IActionResult> DeleteAsync(int id, CancellationToken cancellationToken = default)
        {
            await sender.Send(new DeleteNotebookCommand(id, User.GetCurrentUserProfileId()), cancellationToken)
                .ConfigureAwait(false);
            return NoContent();
        }

        [HttpPatch("{id:int}/pinned")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<NotebookDto>> SetPinnedAsync(
            int id, [FromBody] SetNotebookPinnedRequest request, CancellationToken cancellationToken = default)
        {
            var command = new SetNotebookPinnedCommand(id, request.IsPinned, User.GetCurrentUserProfileId());
            return Ok(await sender.Send(command, cancellationToken).ConfigureAwait(false));
        }

        [HttpPatch("{id:int}/archived")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<NotebookDto>> SetArchivedAsync(
            int id, [FromBody] SetNotebookArchivedRequest request, CancellationToken cancellationToken = default)
        {
            var command = new SetNotebookArchivedCommand(id, request.IsArchived, User.GetCurrentUserProfileId());
            return Ok(await sender.Send(command, cancellationToken).ConfigureAwait(false));
        }

        /// <summary>
        /// Full replacement of the ordering: every one of the user's notebook ids, archived included, in the new
        /// order. Anything else is a 400.
        /// </summary>
        [HttpPut("order")]
        [ProducesResponseType(StatusCodes.Status204NoContent)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        public async Task<IActionResult> ReorderAsync(
            [FromBody] ReorderNotebooksRequest request, CancellationToken cancellationToken = default)
        {
            var command = new ReorderNotebooksCommand(request.NotebookIds ?? [], User.GetCurrentUserProfileId());
            await sender.Send(command, cancellationToken).ConfigureAwait(false);
            return NoContent();
        }

        /// <summary>
        /// Full replacement of the entries. With an <c>id</c>: updated in place. Without: created. Left out:
        /// <b>deleted</b> — an empty array clears the notebook.
        /// </summary>
        [HttpPut("{id:int}/entries")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<NotebookDto>> ReplaceEntriesAsync(
            int id, [FromBody] ReplaceNotebookEntriesRequest request, CancellationToken cancellationToken = default)
        {
            var command = new ReplaceNotebookEntriesCommand(id, request.Entries, User.GetCurrentUserProfileId());
            return Ok(await sender.Send(command, cancellationToken).ConfigureAwait(false));
        }

        /// <summary>Adds one entry at the end (quick add from the widget).</summary>
        [HttpPost("{id:int}/entries")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<NotebookDto>> AppendEntryAsync(
            int id, [FromBody] AppendNotebookEntryRequest request, CancellationToken cancellationToken = default)
        {
            var command = new AppendNotebookEntryCommand(id, request.ToInput(), User.GetCurrentUserProfileId());
            return Ok(await sender.Send(command, cancellationToken).ConfigureAwait(false));
        }

        /// <summary>The tick. Idempotent — send the desired state.</summary>
        [HttpPut("{id:int}/entries/{entryId:int}/checked")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        public async Task<ActionResult<NotebookDto>> SetEntryCheckedAsync(
            int id, int entryId, [FromBody] SetNotebookEntryCheckedRequest request, CancellationToken cancellationToken = default)
        {
            var command = new SetNotebookEntryCheckedCommand(id, entryId, request.IsChecked, User.GetCurrentUserProfileId());
            return Ok(await sender.Send(command, cancellationToken).ConfigureAwait(false));
        }
    }
}
