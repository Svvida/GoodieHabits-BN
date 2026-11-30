/**
 * GoodieHabits — Notebooks API schema (for the mobile/front-end team).
 *
 * Hand-written from the backend DTOs/requests (Application/Notebooks/*, Domain/ValueObjects/NotebookEntryBody.cs).
 * Generated contract: docs/swagger.json. Reference: docs/notebooks-module.md. FE guide (PL): docs/notatki-frontend.md.
 *
 * Serialization conventions (match the backend's System.Text.Json setup):
 *  - Enums serialize as STRINGS ("Checklist", "RichText") via JsonStringEnumConverter.
 *  - `DateTime` serializes as an ISO-8601 UTC timestamp ("...Z"). There are no calendar dates in this module.
 *  - C# `decimal` -> number; nullable -> `T | null`. Responses always include null-valued keys.
 *  - Every incoming string is TRIMMED by the server (both ends) — note text included.
 *  - Every endpoint is authenticated; the user comes from the JWT and is never sent in a body.
 *
 * ⚠️ Three rules run through the whole module:
 *  - ARRAY INDEX IS ORDER. No payload carries a position — not for entries, not for notebooks.
 *  - `PUT /notebooks/{id}/entries` is FULL REPLACEMENT: entries left out are deleted, entries without an
 *    `id` are created. Always send the whole list, with the ids (and `isChecked`) the server gave you.
 *  - An entry body is discriminated by `type`, which must agree with the entry's `kind`.
 */

// ══════════════════════════════ Enums ══════════════════════════════

/**
 * What a notebook is — picks the renderer and which entry kinds it accepts. IMMUTABLE after create.
 *
 *   Note      -> RichText, Section                 (prose; typically one RichText entry)
 *   Checklist -> ChecklistItem, RichText, Section   (shopping list)
 *   Catalog   -> CatalogItem, RichText, Section     (items with label/value fields, rendered as cards)
 */
export type NotebookKind = 'Note' | 'Checklist' | 'Catalog';

/**
 * The shape of one entry.
 *
 *   RichText      -> body: RichTextBody (REQUIRED). Title optional.
 *   ChecklistItem -> body: ChecklistItemBody | null. Title required. The only checkable kind.
 *   CatalogItem   -> body: CatalogItemBody | null. Title required.
 *   Section       -> no body (a body is a 400). Title required. A heading for the entries after it.
 *
 * Only ChecklistItem and CatalogItem can be indented.
 */
export type NotebookEntryKind = 'RichText' | 'ChecklistItem' | 'CatalogItem' | 'Section';

// ═══════════════════════════ Entry bodies ══════════════════════════

/**
 * The text of a note. PLAIN TEXT in v1: show it as typed, no markdown rendering (the field keeps its name).
 * The server stores it verbatim (within 20 000 chars) and does not sanitize it, so if rendering is ever added,
 * raw HTML must be off and links limited to http(s)/mailto.
 */
export interface RichTextBody {
  type: 'RichText';
  /** ≤ 20 000 chars. An empty string is a legal empty note; a sent null is stored as "". */
  markdown: string;
}

/** Optional extras on a checklist item ("2 kg", "the organic one"). */
export interface ChecklistItemBody {
  type: 'ChecklistItem';
  /** 0 – 1 000 000. */
  quantity: number | null;
  /** ≤ 20 chars. */
  unit: string | null;
  /** ≤ 500 chars. */
  note: string | null;
}

export interface CatalogField {
  /** Required, ≤ 60 chars. Free text — there are no declared templates (yet). */
  label: string;
  /** ≤ 500 chars. May be empty: a field the user hasn't filled in. A sent null is stored as "". */
  value: string;
}

/** An item described by label/value pairs — "Temperatura / 30 °C". Field order is the array order. */
export interface CatalogItemBody {
  type: 'CatalogItem';
  /** ≤ 30 fields. */
  fields: CatalogField[];
  /** ≤ 500 chars. */
  note: string | null;
}

/** Discriminated on `type`. In responses, every key is present (nulls included). */
export type NotebookEntryBody = RichTextBody | ChecklistItemBody | CatalogItemBody;

/**
 * Bodies as SENT. `type` is required and may appear anywhere in the object; optional fields may be omitted.
 * A missing or unknown `type` is a 400 (model-binding error at `$.entries[i].body`).
 * An optional body that ends up empty (no quantity/unit/note; no fields/note) is stored — and returned — as null.
 */
export type NotebookEntryBodyInput =
  | { type: 'RichText'; markdown: string }
  | { type: 'ChecklistItem'; quantity?: number | null; unit?: string | null; note?: string | null }
  | { type: 'CatalogItem'; fields?: CatalogField[]; note?: string | null };

// ═════════════════════════════ Responses ═══════════════════════════

export interface NotebookEntryDto {
  /** Stable across edits — the tick endpoint and the widget address an entry by it. */
  id: number;
  kind: NotebookEntryKind;
  /** null only for a RichText entry without a title. ≤ 200 chars. */
  title: string | null;
  /** 1 = sits under the item above it (Keep-style sub-item). */
  indent: 0 | 1;
  /** Only ever true for a ChecklistItem. */
  isChecked: boolean;
  /**
   * UTC instant of the tick that checked it; null while unchecked. The same rule for the tick endpoint and a
   * full save: unchecked -> checked stamps now, checked -> checked keeps the first one, unchecking clears it.
   */
  checkedAt: string | null;
  /** null for a Section, a plain checklist item, or a catalog item without fields. */
  body: NotebookEntryBody | null;
}

/** What GET /{id} and EVERY notebook write returns (except DELETE and PUT /order, which are 204). */
export interface NotebookDto {
  id: number;
  /** ≤ 100 chars, trimmed. "" for an untitled notebook, never null. */
  title: string;
  kind: NotebookKind;
  /** "#RRGGBB", always upper-case; null = default colour. */
  colorHex: string | null;
  isPinned: boolean;
  isArchived: boolean;
  /** In order — the array index is the position. */
  entries: NotebookEntryDto[];
}

/** One card of the grid (GET /notebooks), also the widget feed. */
export interface NotebookSummaryDto {
  id: number;
  title: string;
  kind: NotebookKind;
  colorHex: string | null;
  isPinned: boolean;
  isArchived: boolean;
  /** All entries, sections and text included. */
  entryCount: number;
  /** Unchecked ChecklistItems; 0 for Note and Catalog notebooks. */
  uncheckedCount: number;
  /** Checked ChecklistItems; 0 for Note and Catalog notebooks. */
  checkedCount: number;
  /**
   * Up to 5 entries: UNCHECKED FIRST, then checked, each group by position. So for a checklist this is not
   * the notebook's order. RichText is cut to 300 chars. Open the notebook for the rest.
   */
  preview: NotebookEntryDto[];
}

// ═════════════════════════════ Requests ════════════════════════════

/**
 * GET /api/notebooks
 *
 *   (nothing)            -> the main grid (non-archived), pinned first, then manual order
 *   archived=true        -> the archive
 *   search=...           -> every whitespace-separated word must occur in the title or in any entry
 *                           (titles, notes, markdown, catalog labels/values). Case-insensitive,
 *                           ACCENT-SENSITIVE ("maka" ≠ "mąka"). With search and no `archived`,
 *                           results span the archive too — group by `isArchived`.
 *   search=...&archived= -> search scoped to one side.
 *
 * search: ≤ 100 chars, ≤ 10 words (else 400).
 */
export interface GetNotebooksParams {
  archived?: boolean;
  search?: string;
}

/**
 * One entry as sent. With `id`: update that entry in place (its kind may change; the id stays).
 * Without: create one. There is no position — the index in the array is the order.
 *
 * Rules (400 otherwise):
 *  - `kind` must be allowed by the notebook's kind (see NotebookKind).
 *  - `title` is required unless kind = RichText; ≤ 200 chars.
 *  - `indent: 1` only on ChecklistItem/CatalogItem, never on the first entry, and only directly after
 *    another item (indented or not) — not after a Section or RichText.
 *  - `isChecked: true` only on ChecklistItem.
 *  - `body.type` must equal `kind`; RichText requires a body, Section forbids one.
 *  - an `id` that is not an entry of THIS notebook -> 404; the same id twice -> 400.
 */
export interface NotebookEntryInput {
  id?: number;
  kind: NotebookEntryKind;
  title?: string | null;
  body?: NotebookEntryBodyInput | null;
  /** ⚠️ Defaults to false — in a full replacement, omitting it UN-TICKS the item. */
  isChecked?: boolean;
  indent?: 0 | 1;
}

/** POST /api/notebooks — the new notebook goes to the TOP of the grid. 409 past 200 notebooks. */
export interface CreateNotebookRequest {
  /** Optional, ≤ 100 chars. Omitted, null or "" = untitled. */
  title?: string | null;
  /** Defaults to 'Note'. Fixed for the notebook's life. */
  kind?: NotebookKind;
  /** "#RRGGBB" (any case). */
  colorHex?: string | null;
  /** Optional quick capture — same rules as a full replacement; no ids. ≤ 500. */
  entries?: NotebookEntryInput[];
}

/**
 * PUT /api/notebooks/{id} — FULL replacement of the notebook's own fields.
 * ⚠️ An omitted or null `colorHex` RESETS the colour. Entries are untouched (they have their own endpoint).
 */
export interface UpdateNotebookRequest {
  /** Required, may be "" (untitled). Omitted or null is a 400. */
  title: string;
  colorHex?: string | null;
}

/** PATCH /api/notebooks/{id}/pinned — idempotent. */
export interface SetNotebookPinnedRequest {
  isPinned: boolean;
}

/** PATCH /api/notebooks/{id}/archived — idempotent. Keeps isPinned and the position. */
export interface SetNotebookArchivedRequest {
  isArchived: boolean;
}

/**
 * PUT /api/notebooks/order -> 204.
 * EVERY one of the user's notebook ids — ARCHIVED INCLUDED — in the new order, no duplicates.
 * Anything else (missing, extra, someone else's, stale) -> 400: reload both lists and retry.
 * Pinned notebooks are ordered like any other; pinned-first is applied on read.
 */
export interface ReorderNotebooksRequest {
  notebookIds: number[];
}

/**
 * PUT /api/notebooks/{id}/entries — the editor's save. FULL REPLACEMENT, idempotent, all-or-nothing.
 * Entries left out are DELETED; an empty array clears the notebook. ≤ 500 entries.
 * Adopt the ids from the response before the next save, or new entries get created again.
 */
export interface ReplaceNotebookEntriesRequest {
  entries: NotebookEntryInput[];
}

/** POST /api/notebooks/{id}/entries — one entry at the END (quick add). NOT idempotent. No `id`. */
export type AppendNotebookEntryRequest = Omit<NotebookEntryInput, 'id'>;

/** PUT /api/notebooks/{id}/entries/{entryId}/checked — the tick. Idempotent; returns the whole notebook. */
export interface SetNotebookEntryCheckedRequest {
  isChecked: boolean;
}

// ══════════════════════════════ Errors ═════════════════════════════

/**
 * 400s come in THREE shapes depending on which layer rejected the request — handle all three:
 *
 *  1. Malformed JSON / missing or unknown body `type` (ASP.NET model binding):
 *     { type, title, status: 400, errors: { "$.entries[0].body": ["The \"type\" property is required here (...)"] }, traceId }
 *
 *  2. Field validation (FluentValidation):
 *     { title: "One or more validation errors occurred.", statusCode: 400,
 *       errors: { "Entries": ["The first entry cannot be indented."], "Entries[0].Indent": ["..."] } }
 *
 *  3. Domain rules, 404 and 409 (AppException):
 *     { message: "A Catalog notebook cannot contain ChecklistItem entries.", statusCode: 400, timestamp }
 */
export interface ModelBindingProblem {
  type: string;
  title: string;
  status: 400;
  errors: Record<string, string[]>;
  traceId: string;
}

export interface ValidationProblem {
  title: string;
  statusCode: 400;
  errors: Record<string, string[]>;
}

export interface AppError {
  message: string;
  statusCode: 400 | 404 | 409;
  timestamp: string;
}

export type NotebooksApiError = ModelBindingProblem | ValidationProblem | AppError;
