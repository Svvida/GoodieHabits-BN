# Notebooks — reference

A feature domain for **notes, checklists and item catalogs**, built to one product bar: **the app can replace
Google Keep — notes and lists plus a phone widget — for two users, one phone each.** Keyed on
**`UserProfile`** (not the auth `Account`) and following every convention in [`ARCHITECTURE.md`](../ARCHITECTURE.md).

- **[`ARCHITECTURE.md` §15](../ARCHITECTURE.md#15-notebooks-module)** — the one-page overview.
- **This file** — the durable detail: model rules, locked decisions *and why*, API surface, hazards.
- **`docs/notebooks-api-schema.ts`** — the live FE contract (hand-written TS).
  **`docs/swagger.json`** — generated. **`docs/notatki-frontend.md`** — the FE team's guide (Polish).
- Supersedes `docs/notebooks-module-plan.md` (the phase-by-phase build checklist), deleted 2026-11-28. Recover
  it from git history for the build log, or for the first draft's sync design and why it was cut.

## Status (2026-11-30)

**Done and green**: 107 notebooks tests inside **878** total. **Not deployed** (the migration is applied to the
production database, the API isn't published). All four phases are complete: domain +
persistence, the API, search, and docs. Built on branch `notebooks-module`, which merges into `finance-module`
after the FE handoff, with the owner's OK.

**Verified live against production** (a local run of the branch, not a deploy), beyond what InMemory can prove:
- every endpoint, the 400/404 paths and search behaviour, with the `claude` test account;
- wipeout and account deletion with data in *every* module (finance, workouts, supplements, notebooks), on
  throwaway accounts. `DeleteModuleDataAsync`'s FK order holds on SQL Server.

**Changed after the FE review (2026-11-30)**, not re-run against production: optional titles, `checkedCount` and
the unchecked-first preview (SQL checked with `ToQueryString`), documented status codes. Null handling was
checked over HTTP with no database behind it.

## Scope — and what it is not

Three use cases, in the owner's words: a **shopping list** (checklist with indented sub-items), a **quick note
shown as a phone widget**, and **how to wash a bedsheet** (a catalog of items with label/value fields —
*Temperatura / 30 °C* — rendered as cards). One module, one storage shape, three renderers.

**Not a recurrence engine.** "Wash the bedsheets every two weeks" is a `Quest`. A notebook holds the
*reference information*, a quest holds the *cadence*. **Link, don't duplicate**: same posture as "Finance stays
independent of Quests". The link itself is deferred.

**Sized for two users.** The first draft (2026-10-03) designed for multi-device offline sync: tombstones,
`rowversion` cursors, client ids, a delta feed. The owner's sizing made all of that cost without benefit, and
every piece can be added later without a breaking change (see "Cut, and safe to add back").

## Where the code lives

| Layer | Path |
|---|---|
| Entities | `Domain/Models/{Notebook,NotebookEntry}.cs` (+ `UserProfile.Notebooks`) |
| Enums | `Domain/Enums/{NotebookKind,NotebookEntryKind}Enum.cs` |
| Value objects | `Domain/ValueObjects/{NotebookEntryBody,NotebookEntryDraft,NotebookLimits,NotebookKindRules,NotebookSummary}.cs` |
| Repository contract | `Domain/Interfaces/Repositories/INotebookRepository.cs` (on `IUnitOfWork` as `Notebooks`) |
| EF configuration | `Infrastructure/Persistence/Configuration/{Notebook,NotebookEntry}Configuration.cs` |
| Repository | `Infrastructure/Persistence/Repositories/NotebookRepository.cs` |
| Slice | `Application/Notebooks/{Commands,Queries,Dtos,Common,Mappings}/` |
| JSON contract helper | `Application/Common/Json/PolymorphicJsonModifiers.cs` (wired in `Api/Program.cs`) |
| Controller | `Api/Controllers/NotebooksController.cs` |
| Swagger polymorphism | `Api/Helpers/SwaggerJsonPolymorphism.cs` (wired in `Api/Program.cs`) |
| Tests | `Application.Tests/Notebooks/` |

## Data model

**`Notebook`** *(aggregate root)* — `UserProfileId`, `Title` (100, **may be empty**, never null), `Kind`, `ColorHex?` (`#RRGGBB`, stored
upper-case), `IsPinned`, `IsArchived`, `Position` (0-based). Owns its entries. Index `(UserProfileId, Position)`.
Duplicate titles are legal.

**`NotebookEntry`** — `NotebookId`, `Position`, `Indent` (0/1), `Kind`, `Title?` (200), `IsChecked`,
`CheckedAt?` (UTC), `Body?` (JSON, `nvarchar(max)`), `SearchText` (`nvarchar(max)`). Index `(NotebookId, Position)`.

**Bodies** (`NotebookEntryBody`, `[JsonPolymorphic]` on `type`, the `ShopItemPayload` pattern):

| Entry kind | Body | Notes |
|---|---|---|
| `RichText` | `RichTextBody { markdown }` | **required**; ≤ 20 000 chars; an empty string is a legal empty note |
| `ChecklistItem` | `ChecklistItemBody { quantity?, unit?, note? }` | optional — a plain item has none |
| `CatalogItem` | `CatalogItemBody { fields[{label, value}], note? }` | optional; ≤ 30 fields, label 60 (required), value 500 (may be empty) |
| `Section` | — | title only; a body is a 400 |

An optional body that normalizes to nothing (all fields empty) is stored as **null**, never as `{}`.

**Kind pairing** — one table, `NotebookKindRules`, read by both the entity and the validators:

| Notebook | Entries allowed |
|---|---|
| `Note` | `RichText`, `Section` |
| `Checklist` | `ChecklistItem`, `RichText`, `Section` |
| `Catalog` | `CatalogItem`, `RichText`, `Section` |

**Limits** (`NotebookLimits`, the `WorkoutLimits` pattern): 200 notebooks per user (→ **409**), 500 entries per
notebook, the field lengths above, quantity 0–1 000 000, item note 500, unit 20. They exist to protect the
quota-capped shared database from a notes app's natural failure mode (pasted base64 images); they are generous
for any real note.

## Decisions (locked)

### Storage

- **Relational rows + a JSON body column, in the existing SQL Server. No document database.** The content is
  schemaless, but the queries over it are not. A second store would break `IUnitOfWork` atomicity, put user
  data outside FK protection in the wipeout path, and add a second cold-start on a shared IIS host, all for a
  few hundred entries. The body sits behind a `HasConversion`, so moving it later is mechanical.
- **The schema boundary — one rule:** *if the server filters, sorts, searches or links to it, it is a column;
  if only the client renders it, it is JSON in the body.* That is why `Title`, `IsChecked`, `Position`,
  `Indent` and `SearchText` are columns, while quantities, notes and catalog fields are JSON.
- **Entries are rows, not a JSON array on the notebook.** A tick is a one-row update, the preview reads only
  the first few rows, and each entry has a stable id the widget can tick. **A prose note is a notebook with one
  `RichText` entry**: uniform storage, one set of endpoints.
- **Nesting is an indent, not a tree** (Keep's model). `Indent` is 0 or 1. An indented entry must follow an
  *item* (checklist/catalog item, itself indented or not), and the first entry can't be indented. No
  self-reference, no cascade restriction, no tree payload.
- **Position *is* order.** `Position` is a column but **no payload carries it**: the array index is the order
  (the routines lesson). Deleting leaves a gap in stored positions, which is invisible. The next create or
  reorder renumbers.
- **Plain text in v1** (2026-11-30): the client shows `RichTextBody.markdown` as typed. Formatting added little
  (lists, headings and label/value pairs are already structure) and cost the FE a renderer, an edit/preview mode
  and link filtering. The field keeps its name. If rendering returns, add a `format` field so existing notes stay
  plain. ⚠️ The server stores text verbatim, so a renderer would be the safety guarantee: raw HTML off, links
  limited to `http(s)`/`mailto`.
- **The title is optional**, because most quick notes have none. Create accepts it omitted; `PUT /{id}` requires
  the key but allows `""`, so a client can't wipe a title by leaving it out.
- **Deletes are hard, concurrency is last-write-wins**, like the rest of the app. Both FKs **cascade**
  (`UserProfile → Notebook → NotebookEntry`, a single path), so unlike finance/workouts there is no `NoAction`
  reshaping.

### Writes

- **All entry mutation goes through the aggregate** (`ReplaceEntries`, `AppendEntry`, `SetEntryChecked`), so
  kind pairing, indent rules and the cap are enforced in one place. Handlers pass `nowUtc` from the injected
  `IClock`.
- **Editing is one full-replacement `PUT .../entries`.** An entry **with an `id`** is updated in place (its id
  is stable, which the widget and the tick rely on). An entry **without** one is created. Existing entries
  **absent from the payload are deleted**. One endpoint covers add, edit, delete, indent and reorder, which is
  what a Keep-style editor produces. All-or-nothing: every draft is validated before anything changes. An `id`
  that isn't an entry of this notebook is a **404**, never silently created. ⚠️ An empty array clears the
  notebook. An entry's kind may change in place and keeps its id.
- **Two granular endpoints exist because their callers are not the editor**: the **idempotent tick**
  (`PUT .../checked`, carries intent; re-checking keeps the first `CheckedAt`) and **append** (`POST .../entries`,
  quick add from the widget).
- **Create puts the new notebook at the top** (Keep behaviour). It takes position 0, and every other notebook of
  the user, *archived included*, moves down one in the same `SaveChangesAsync`. Past 200 notebooks it is a
  **409**. `POST` may carry initial `entries` (quick capture in one call), and `kind` defaults to `Note`.
- **Reorder (`PUT /order`) is full replacement of the ordering** and must name **exactly** the user's notebooks,
  archived ones included, with no duplicates. Otherwise it's a **400**. A partial list would collide with the
  unlisted positions, and a stale one means the client is ordering something it hasn't seen. Pinned-first is a
  *display* rule applied on read, so pinned notebooks are ordered like any other.
- **Archiving keeps `IsPinned` and the position.** There's no Keep-style "archive unpins" coupling in the
  server; the client can do that if it wants.
- **Every write returns the whole `NotebookDto`** (entries in order), the tick and append included, so the
  client repaints from one response. `PUT /order` and `DELETE` return **204**. Order has no single notebook to
  return, and the client already holds the order it sent.
- **Offline is the client's job.** The tick and the full-replacement `PUT` are idempotent, so they're safe to
  replay. `POST` (create, append) is not: a retry after a lost response can duplicate. That's accepted (rare,
  visible, one tap to delete). If it ever bites, an optional `ClientId` is an additive column.

### Reads & search

- **The list returns previews** (Keep grid): metadata, `entryCount`, `uncheckedCount`, `checkedCount` and **up to
  5 entries, unchecked first**, each group by position. Position order alone left a list with its ticked items on
  top previewing as finished. RichText is cut to **300** chars, never splitting a surrogate pair. `NotebookPreview` holds both numbers. The same shape feeds a "pinned notes" widget, so there is **no
  dedicated widget endpoint**; a single-notebook widget uses `GET /{id}`. Sorted pinned first, then position.
- **The preview is one SQL statement.** Counts are correlated subqueries, and the preview is
  `ROW_NUMBER() OVER (PARTITION BY NotebookId ORDER BY IsChecked, Position) <= 5`, so only five bodies per card are read.
  This was checked with `ToQueryString`, not just InMemory.
- **Search: a maintained `SearchText` column**, never the JSON. A `LIKE` over the body would match key names
  (`"markdown"`, `"note"`) and discriminators. The entity recomputes `SearchText` (title + the body's human
  text) on every change.
- **`?search=` splits on whitespace; every distinct word must occur** in the title *or* in any entry's
  `SearchText`, so "pościel 30" finds the wash catalog. Same cards, previews and ordering as the grid. With
  `search` set and `archived` omitted, **results span the archive** (Keep behaviour); an explicit `archived=`
  still filters. Without `search`, an omitted `archived` is the main grid. Validator: ≤ 100 chars, ≤ 10 words
  (each word is one more `EXISTS`).
- **SQL Server collation decides matching** (verified live): case-insensitive including Polish letters, and `%`
  and `_` are literal because EF escapes the parameter. ⚠️ It is **accent-sensitive**: "maka" doesn't find
  "mąka" (`…CI_AS`). Left as is for v1, since phone keyboards type the diacritics. Fixing it later is additive.
  Either fold the text into `SearchText` (lower-case and strip diacritics with an explicit `ł→l` map, since NFD
  doesn't cover `ł`; titles would need the same, e.g. a `SearchTitle` column), or apply
  `EF.Functions.Collate(..., "…CI_AI")` in the query. The latter doesn't run on InMemory, so it would need a
  provider branch.

### Wire format

- **Request bodies use the domain `NotebookEntryBody` hierarchy directly**, discriminated by `"type"`
  (`RichText` / `ChecklistItem` / `CatalogItem`). The entry's `kind` is authoritative, and a body whose `type`
  disagrees is a 400.
- **`AllowOutOfOrderMetadataProperties = true`** (`Api/Program.cs`), so `"type"` may appear anywhere in the
  object. FE key order must not decide whether a request parses.
- **A missing or unknown `"type"` is a 400**, at `$.entries[i].body`. Without
  `PolymorphicJsonModifiers.RequireDiscriminatorOnAbstractTypes`, STJ falls back to constructing the abstract
  base and throws `NotSupportedException`, which ASP.NET's input formatter doesn't catch, so it became a 500.
  The modifier applies to every abstract `[JsonPolymorphic]` type.
- ⚠️ **`TrimmingJsonConverter` trims every incoming string**, so markdown loses leading whitespace too (an
  indented first line, a leading code block). The entity itself only `TrimEnd`s markdown. Accepted for v1; if
  it matters, exempt `RichTextBody.Markdown` with a property-level `[JsonConverter]`.
- **Explicit nulls:** `markdown` and a catalog field's `value` are stored as `""`; a null `label` is a 400.
- **Swagger nullability** is fixed per property (`NonNullableStringsSchemaFilter`) for the notebook strings that
  are never null. `SupportNonNullableReferenceTypes` would rewrite every module's contract.
- **Swagger renders STJ polymorphism, not C# inheritance** (`SwaggerJsonPolymorphism`). A type gets `oneOf` only
  when it carries `[JsonDerivedType]`, and a discriminator only when each subtype has exactly one value. This
  also corrected the public-profile endpoint's documented response. A global `UseOneOfForPolymorphism()` alone
  wrongly turned `WorkoutSessionDto : WorkoutSessionSummaryDto` into a union.

### Cut, and safe to add back

| Cut from the first draft | Why it can be added later |
|---|---|
| `DeletedAt` tombstones + delta feed | A newly-syncing client bootstraps with a full `GET`; a deletion log added then is enough |
| `RowVersion` + 409 conflicts | Additive column + `IsRowVersion()`; needed only with a second writer (sharing) |
| `ClientId` idempotent creates | Additive nullable column + filtered unique index |
| `Freeform` kind, `SchemaVersion` | The owner writes both sides; bodies evolve additively (STJ defaults missing properties) |
| Self-referencing tree | Replaced by `Indent` |
| Denormalized `UserProfileId` on entries, `ISJSON` check, dedicated widget endpoint | Each was for a feature or a writer that doesn't exist |

**No calculators, no gamification.** There is no business math; the invariants are entity guards throwing
`AppException` subclasses. XP/badges for notes would be noise, so there's no hook.

## API surface

All `[Authorize]`, identity via `User.GetCurrentUserProfileId()`. Another user's notebook (or an entry of another
notebook) is a **404**, never 403. Enums are strings; `checkedAt` is a UTC instant.

| Route | Verbs |
|---|---|
| `api/notebooks` | `GET ?archived=&search=` (cards with previews) · `POST` (optionally with `entries`) |
| `api/notebooks/{id}` | `GET` · `PUT` (title + colour, full replacement: an omitted `colorHex` resets it) · `DELETE` → 204 |
| `api/notebooks/{id}/pinned` · `/archived` | `PATCH { isPinned }` / `{ isArchived }` |
| `api/notebooks/order` | `PUT { notebookIds }` → 204 |
| `api/notebooks/{id}/entries` | `PUT { entries }` (full replacement) · `POST` (append one; no `id`) |
| `api/notebooks/{id}/entries/{entryId}/checked` | `PUT { isChecked }` (idempotent) |

Validators (one per command that has fields to check, plus `GetNotebooksQueryValidator`) reuse `NotebookLimits`
and `NotebookKindRules` for per-field 400s; the entity guards stay the authority. Create's validator also checks
kind pairing (it knows the kind); for replace/append the aggregate does it. Commands are built directly in the
controller, with no request→command Mapster profiles, which keeps the polymorphic bodies away from Mapster on
the way in. On the way out, `NotebookEntryBody → NotebookEntryBody` is `MapWith(src => src)`: records are
immutable, and Mapster can't construct the abstract base.

## Persistence

| Migration | What it does |
|---|---|
| `20261128124738_AddNotebooksModule` | `Notebooks` + `NotebookEntries`, both cascades, the two position indexes |

Applied to production on 2026-11-28 (the owner backed up first). Phases 2–4 needed no further migration.

- **Account deletion** is covered by the cascade. **Wipeout keeps the profile**, so notebooks are deleted
  explicitly as the last stage of `IUserProfileRepository.DeleteModuleDataAsync`; entries cascade from them.
  Verified live with data in every module.
- **No `HasData`.** If system notebook templates are ever seeded, reseed that table's identity to 100 000 in
  its first migration and never seed at or above it (the `FinanceCategories` / `Exercises` lesson).
- ⚠️ **A new `IEntityTypeConfiguration` must be registered in `AppDbContext.OnModelCreating`.** There's no
  assembly scan, and an unregistered configuration fails silently and voids everything in it.
- Environment: `dotnet` on `PATH` is runtime-only; use `C:\Users\Swida\.dotnet\dotnet.exe` with `DOTNET_ROOT`
  set. EF design-time commands need `-- production`.
- Regenerating `docs/swagger.json`: run the Api with `ASPNETCORE_ENVIRONMENT=Production` (it reaches the real
  database; startup runs the hosted `StartupTask`s), then `GET http://localhost:5168/swagger/v1/swagger.json`.
  The repo stores `docs/swagger.json` with **LF**.

## Tests

107 tests in `Application.Tests/Notebooks/`:

- **Pure:** `Models/NotebookTests` covers every entity guard (kind pairing, indent rules, caps, body/kind
  agreement, all-or-nothing replacement, idempotent tick).
- **Persistence:** the body converter round-trips every body type; full replacement persists as update + insert
  + delete.
- **Handlers:** create-at-top shifting (archived included, other users untouched), the cap, ownership 404 on
  every write, reorder exactness, replace keeping ids, append, tick idempotency, previews and truncation, and
  search (title vs entries, every-word, archive scoping, no JSON-key matches).
- **Validators** get their own tests, since handlers are invoked directly and `ValidationBehavior` never runs.
- **JSON contract:** out-of-order `"type"`, missing/unknown `"type"` → `JsonException` (→ 400), the discriminator
  on output, and no repeated `"kind"` in bodies. The options mirror `Api/Program.cs`, because the test project
  doesn't reference Api.

⚠️ **Where InMemory lies here:** its `Contains` is ordinal (case-sensitive) where SQL Server's collation isn't,
so the search tests match case exactly and case/accent behaviour is a property verified live. And it doesn't
enforce FKs, which is why the delete order needed the live run.

⚠️ **`[JsonIgnore]` on an abstract property is not inherited by its overrides.** STJ reads attributes on the
override. Each body's `Kind` override carries its own `[JsonIgnore]`; without it, bodies served and stored a
redundant `"kind"`. The contract test guards it.

## Deferred — not built

- **Sharing a notebook with the other user** (household shopping list). Probably the highest-value next step,
  and it brings back what was cut: two writers mean `RowVersion` + per-entry conflict handling. Its own plan;
  `Friendship` is the natural gate.
- **Reminders** (`RemindOn`, Keep-style). Needs push from a host with no scheduler, so it would piggyback on
  the daily maintenance pass.
- **Note ↔ checklist conversion** ("show checkboxes"): a pure domain operation over entries.
- **Labels** (the `QuestLabel` shape), if pin + colour + search stop being enough.
- **Attachments**: e.g. a photo of the wash-care label via `Infrastructure/Photos/` Cloudinary, stored as URLs in
  the body, never bytes.
- **`Quest` ↔ `Notebook` link**, and **shopping item → `FinanceTransaction` draft** (would add `UnitPrice` to
  `ChecklistItemBody`, additive JSON).
- **User-defined catalog templates** (declared fields, so the second item is a form). Highest inner-platform
  risk; `CatalogItemBody.Fields` is shaped to stay additive.
- **Export** to markdown / JSON, and **accent-insensitive search** (see above).

## Front-end & contracts

Front-end work lives in the FE repo (`GoodieHabbi-FN`). The backend contracts `docs/notebooks-api-schema.ts`
(hand-written, live), `docs/swagger.json` (generated) and `docs/notatki-frontend.md` (the FE guide, Polish) are
current as of 2026-11-30. **They live only here**: the FE repo reads them from `../GoodieHabits-BN/docs/` rather
than keeping copies. The reply to the FE's review is `docs/notatki-odpowiedz-be.md`.
