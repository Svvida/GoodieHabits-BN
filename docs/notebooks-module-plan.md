# Notebooks module — build plan

> **Status: phase 1 done (2026-11-28), branch `notebooks-module` — domain, persistence, entity-guard tests,
> migration `AddNotebooksModule` (applied to production 2026-11-28). Next: phase 2 — start at §8.** This is the phase-by-phase build
> checklist plus the decisions taken up front and *why*. When the module ships, fold the durable parts into
> `docs/notebooks-module.md` (the reference) + `ARCHITECTURE.md` §15 and delete this file — exactly what was
> done with `FINANCE_MODULE_PLAN.md` and `docs/workouts-module-plan.md`.
>
> **Revised 2026-11-28.** The first draft (2026-10-03) designed for multi-device offline sync: tombstones,
> `rowversion` cursors, client-generated ids, a delta feed, a `Freeform` kind. The owner's sizing — **two
> users, one phone each, goal: replace Google Keep** — makes almost all of that cost without benefit, and
> none of it is the kind of decision that can't be added later (§2, "What was cut and why it's safe"). This
> version is the good-enough design for the actual product.

A new feature domain keyed on **`UserProfileId`** (not the auth `Account`), following every convention in
[`ARCHITECTURE.md`](../ARCHITECTURE.md). The [finance module](./finance-module.md) is the reference
implementation of the recipe end to end and the [workouts module](./workouts-module.md) is the most recent;
where a decision below mirrors one of theirs, the reason is cited rather than re-argued.

---

## 1. Scope

**The product bar:** the app can replace Google Keep — notes and lists managed in the app, plus a phone
widget — for two users. Everything below is measured against that and nothing else.

| Domain | What it owns |
|---|---|
| **`Notebooks`** | Titled containers of ordered entries: prose notes, checklists, and field-style item catalogs. Pin, archive, colour, manual order, search. |

The three use cases, in the owner's words: a *list of things to buy* (checklist, with indented sub-items);
a *quick note shown as a phone widget*; and *how to wash a bedsheet* (an item catalog with fields —
*Temperature / 30 °C*, *Cycle / delicate* — rendered as cards). One module, one storage shape, three renderers.

**What it is deliberately not:** a recurrence engine. "Wash the bedsheets every two weeks" is a `Quest`. A
notebook holds the *reference information*; a quest holds the *cadence*. **Link, don't duplicate** — same
posture as "Finance stays independent of Quests". (The link itself is deferred, §7.)

---

## 2. Decisions

### Storage: relational rows + a JSON body column, in the existing SQL Server

No document database. The content is schemaless, the queries over it are not, and the repository already
ships the pattern: `ShopItemPayload` is a `[JsonPolymorphic]` hierarchy persisted into `nvarchar(max)` by a
`HasConversion` (`ShopItemConfiguration`). A second store would break `IUnitOfWork` atomicity, leave user data
no FK protects in the wipeout path, and add a second cold-start handshake on a shared IIS host — for one
user's few hundred entries. Because the body sits behind a `HasConversion`, moving it later is mechanical.

### The schema boundary — one rule

> **If the server filters, sorts, searches or links to it → it is a relational column.**
> **If only the client renders it → it is JSON in the body.**

This is why `Title`, `IsChecked`, `Position`, `Indent` and `SearchText` are columns and quantities, notes and
catalog fields live in the body.

### Entries are rows, not a JSON array on the notebook

Ticking one item is a one-row update, the widget can show "the first unchecked items" without the whole
document, and an entry has a stable id the widget can tick. **A prose note is a notebook with one `RichText`
entry** — uniform storage, one set of endpoints.

### Nesting is an indent, not a tree

Google Keep's model: a checklist is a **flat ordered list**, and an item can be indented one level under the
item above it. So `NotebookEntry` has `Indent` (0 or 1) instead of a self-referencing `ParentEntryId`.

This removes the self-reference and its cascade restriction, the tree-shaped payload, and per-parent ordering;
reorder and full replacement are one flat array. "Sub-items" are simply the indented entries following an
unindented one. Rules: the first entry cannot be indented, and only checklist/catalog items can be.

### Position *is* order

`Position` (0-based) is a column, but **API payloads carry no position field — array index is the order**
(the routines lesson: "the routine exercise array carries no `order` field"). Reordering is full replacement.

### Editing a notebook's content is one full-replacement `PUT`

`PUT /notebooks/{id}/entries` takes the whole flat list. Entries **with an `id`** are updated in place
(their ids stay stable — the widget and the tick endpoint rely on that); entries **without one** are created;
existing entries **absent from the payload are deleted**. That one endpoint covers add, edit, delete, indent
and reorder, which is exactly what a Keep-style editor produces (debounced save of the whole list).

Two granular endpoints remain because their callers are not the editor: the **idempotent tick**
(`PUT .../entries/{entryId}/checked`, carries intent — the supplement-checklist precedent) and **append**
(`POST .../entries`, quick add from the widget).

⚠️ An empty array clears the notebook — the client always sends the whole list (same caveat as
`PUT /sessions/{id}/log`). An `id` that isn't an entry of this notebook is a 404, never silently created.

### Kinds

`NotebookKindEnum` { `Note`, `Checklist`, `Catalog` } — a notebook's kind picks its renderer and is
**immutable after create**. `NotebookEntryKindEnum` { `RichText`, `ChecklistItem`, `CatalogItem`, `Section` }.

Allowed pairs, in one table in the domain (`NotebookKindRules`), not restated per validator:

| Notebook | Entries allowed |
|---|---|
| `Note` | `RichText`, `Section` |
| `Checklist` | `ChecklistItem`, `RichText`, `Section` |
| `Catalog` | `CatalogItem`, `RichText`, `Section` |

`RichText` and `Section` are allowed everywhere so a list can carry a prose note or a heading. New kinds are
appended to the enums later; no slot needs reserving.

### Rich text is markdown, never HTML

Stored content is forever, so the format is chosen once: markdown — exportable, diffable, rendered by any
mobile markdown library. ⚠️ **The guarantee lives in the client renderer**: raw HTML disabled, links limited
to `http(s)`/`mailto`. The server does not try to validate a "markdown subset" (inline HTML is legal markdown,
so it couldn't do so honestly); it just stores text within the size cap.

### Deletes are hard, concurrency is last-write-wins

Like the rest of the app. With one device per user there is nobody to conflict with, so there is no
`RowVersion`, no tombstone and no conflict policy. `Notebook → UserProfile` and `NotebookEntry → Notebook`
both **cascade** — a single cascade path, so unlike finance/workouts there is no `NoAction` reshaping.

### Offline is the client's job

The app may cache the last `GET` responses for display and queue writes while offline. The API makes the
replay safe where it matters: the tick and the full-replacement `PUT` are idempotent. `POST` (create notebook,
append entry) is not — a retry after a lost response can duplicate an item. Accepted: it's rare, visible and
one tap to delete; if it ever bites, an optional client-generated `ClientId` is an additive column.

### What was cut and why it's safe

| Cut from the first draft | Why it can be added later if needed |
|---|---|
| `DeletedAt` tombstones + delta feed | A newly-syncing client bootstraps with a full `GET`; tombstones only need to cover deletes *after* the feed exists. A deletion-log table added then is enough. |
| `RowVersion` + 409 conflicts | Additive column + `IsRowVersion()`; only needed with a second writer (sharing, §7). |
| `ClientId` idempotent creates | Additive nullable column + filtered unique index. |
| `Freeform` kind, `SchemaVersion` | The owner writes both sides; a new kind is a small backend change. Body shapes evolve additively — System.Text.Json defaults missing properties. |
| Reserved `Journal` slot, badge trigger + event | Enum values append; nothing to reserve. |
| Denormalized `UserProfileId` on entries | Existed for the delta feed. Ownership goes through the notebook. |
| Self-referencing tree | Replaced by `Indent` (above). |
| `ISJSON` check constraint | The server is the only writer and always serializes. |
| Dedicated widget endpoint | The list already returns previews (§4) and a single-notebook widget uses `GET /{id}`; both are small under the caps. |

### Time

No calendar dates in v1 (reminders are deferred, §7). `CheckedAt` and the `EntityBase` audit timestamps are
UTC instants.

### Size caps are enforced, not hoped for

A notes app is where pasted base64 images go to kill a quota-capped shared database.
`Domain/ValueObjects/NotebookLimits.cs` (the `WorkoutLimits` pattern) holds the bounds shared by the entity
guards and the validators: **200 notebooks per user, 500 entries per notebook, 20 000 chars of markdown per
entry, 30 fields per catalog item**, plus the per-field lengths in §3. Attachments, when they arrive, are
Cloudinary URLs — never bytes in a column.

### Search: a maintained `SearchText` column

Keep's search is core to the product. Searching the JSON body with `LIKE` would match key names (`"note"`,
`"value"`), so each entry keeps a **`SearchText`** column — title plus the body's human text (markdown,
item note, catalog labels/values), recomputed by the entity whenever title or body changes. Search is a
`LIKE '%term%'` over notebook titles and `SearchText`; at this data volume no full-text index is needed.

### No calculators, no gamification

There is no business math here — the invariants (kind pairing, indent rules, caps) are entity guards throwing
`AppException` subclasses. XP/badges for notes would be noise; deferred without a hook.

---

## 3. Data model

**`Notebook`** *(aggregate root, `EntityBase`)* — `Id`, `UserProfileId`, `Title` (100), `Kind`,
`ColorHex?` (7, `#RRGGBB`), `IsPinned`, `IsArchived`, `Position` (0-based). Owns `ICollection<NotebookEntry>`.
Index `(UserProfileId, Position)`. Duplicate titles are legal and unchecked.

**`NotebookEntry`** *(`EntityBase`)* — `Id`, `NotebookId`, `Position`, `Indent` (0/1), `Kind`, `Title?` (200),
`IsChecked` (`bool`, only ever true for `ChecklistItem`), `CheckedAt?` (UTC), `Body?` (`nvarchar(max)`, JSON),
`SearchText` (`nvarchar(max)`). Index `(NotebookId, Position)`.

All entry mutation goes through the `Notebook` aggregate (`ReplaceEntries`, `AppendEntry`, `SetEntryChecked`),
so the kind pairing, indent rules and caps are enforced in one place.

### Bodies (`Domain/ValueObjects/NotebookEntryBody.cs`)

`[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]`, structurally identical to `ShopItemPayload`. The
`Kind` column is authoritative; the entity rejects a body whose type doesn't match its kind.

- **`RichTextBody`** — `Markdown` (≤ 20 000).
- **`ChecklistItemBody`** — `Quantity?` (decimal), `Unit?` (20), `Note?` (500). Optional: a plain item has no body.
- **`CatalogItemBody`** — `Fields` (≤ 30 × `{ Label (60), Value (500) }`), `Note?` (500).
- **`Section`** — no body; title only.

### Repositories on `IUnitOfWork`

`INotebookRepository` only — entries are reached through their aggregate.

---

## 4. API surface

All `[Authorize]`, identity via `User.GetCurrentUserProfileId()`, another user's notebook is a 404. Enums
serialize as strings. **Every mutating endpoint returns the whole notebook** so the client repaints from one
response.

| Route | Verbs |
|---|---|
| `api/notebooks` | `GET ?archived=&search=` (list with previews, pinned first) · `POST` (optionally with initial entries — quick capture in one call) |
| `api/notebooks/{id}` | `GET` · `PUT` (title, colour) · `DELETE` |
| `api/notebooks/{id}/pinned` · `/archived` | `PATCH` |
| `api/notebooks/order` | `PUT` (full replacement of notebook ordering) |
| `api/notebooks/{id}/entries` | `PUT` (full replacement, §2) · `POST` (append one) |
| `api/notebooks/{id}/entries/{entryId}/checked` | `PUT` (idempotent) |

**The list returns previews**, Keep-grid style: per notebook, its metadata, entry and unchecked counts, and the
first few entries (markdown truncated). That same shape feeds a "my pinned notes" widget, so no dedicated
widget endpoint.

---

## 5. Phases

Each phase ends green (`dotnet test Application.Tests`) and is independently shippable.

**Phase 1 — Domain + persistence.** Entities, enums, bodies, `NotebookKindRules`, `NotebookLimits`, the
repository, EF configurations (registered in `AppDbContext`!), `UnitOfWork` wiring, wipeout/delete-account
coverage, the migration, and unit tests for every entity guard.

**Phase 2 — The API.** Every endpoint in §4 except search: CRUD, pin/archive, order, full replacement, append,
tick, list previews. Thin controller, validators, Mapster profile, handler tests. This is the phase that makes
all three use cases real.

**Phase 3 — Search.** `?search=` over titles and `SearchText`.

**Phase 4 — Docs & handoff.** `docs/notebooks-module.md` (replacing this file), `ARCHITECTURE.md` §15,
`docs/notebooks-api-schema.ts`, regenerated `docs/swagger.json`, and the Polish FE instruction document in the
style of `docs/trening-frontend.md` (renderer rules: markdown without HTML, checked items sorted to the bottom
client-side, widget refresh).

---

## 6. Persistence notes

- **A new `IEntityTypeConfiguration` must be registered in `AppDbContext`** — an unregistered configuration
  fails silently and voids everything in it.
- Both FKs cascade (single path), so `DeleteAccount` is covered by the database. **Wipeout does not delete
  the profile**, so notebooks are removed explicitly in `IUserProfileRepository.DeleteModuleDataAsync`.
- No `HasData`. If system notebook templates are ever seeded, reseed that table's identity to 100 000 in its
  first migration and never seed at or above it (the `FinanceCategories` / `Exercises` lesson).
- InMemory round-trips the body converter, so body persistence is testable in handler tests.
- `dotnet` on `PATH` is runtime-only; use `C:\Users\Swida\.dotnet\dotnet.exe`.
- EF design-time commands need `-- production` (`-- development` points at a dead local instance):
  ```
  dotnet ef migrations add <Name>  --project Infrastructure --startup-project Api -- production
  dotnet ef database update        --project Infrastructure --startup-project Api -- production
  ```

---

## 7. Deferred — not built

- **Sharing a notebook with the other user** (household shopping list) — probably the highest-value item here,
  and the one that brings back what was cut: two writers means `RowVersion` + per-entry conflict handling. Its
  own plan when wanted; `Friendship` is the natural gate.
- **Reminders** (`RemindOn` date, Keep-style) — needs push notifications from a host with no scheduler, so it
  would piggyback on the daily maintenance pass.
- **Note ↔ checklist conversion** ("show checkboxes") — a pure domain operation over entries; additive.
- **Labels** — the `QuestLabel` shape, if notebooks outgrow pin + colour + search.
- **Attachments** — a photo of the wash-care label via `Infrastructure/Photos/` Cloudinary; URLs in the body.
- **`Quest` ↔ `Notebook` link** and **shopping item → `FinanceTransaction` draft** (would add `UnitPrice` to
  `ChecklistItemBody` — additive JSON).
- **User-defined catalog templates** (declared fields, so the second item is a form) — highest inner-platform
  risk; `CatalogItemBody.Fields` is shaped so it stays additive.
- **Export** to markdown / JSON.

---

## 8. Handoff — where phase 2 starts

**Branching.** Work stays on `notebooks-module` (cut from `finance-module`). It is merged into
`finance-module` only **after the FE handoff (phase 4)** — the owner's call, 2026-11-28. Don't merge or push
without asking.

**What exists (phase 1).** `Domain/Models/Notebook.cs` (aggregate — `Create`, `Rename`, `SetColor`,
`SetPinned`, `SetArchived`, `SetPosition`, `ReplaceEntries`, `AppendEntry`, `SetEntryChecked`),
`Domain/Models/NotebookEntry.cs`, `Domain/ValueObjects/{NotebookEntryBody, NotebookEntryDraft, NotebookLimits,
NotebookKindRules}.cs`, `INotebookRepository` (`GetOwnedByIdAsync`, `CountByUserAsync`) on `IUnitOfWork` as
`Notebooks`, configs in `Infrastructure/Persistence/Configuration/Notebook*Configuration.cs`, tests in
`Application.Tests/Notebooks/`. `UserProfile.Notebooks` exists; wipeout deletes notebooks through
`IUserProfileRepository.DeleteModuleDataAsync`.

**Phase 2 recipe.** Mirror `Application/Workouts/Routines/` (Commands/Queries folders, one validator per
command, Mapster `IRegister` profile) and `Api/Controllers/WorkoutRoutinesController.cs` (thin controller).
Slice root: `Application/Notebooks/`. Controller: `NotebooksController` at `api/notebooks`.

**Decisions already taken for phase 2** — don't re-open them:
- The handler passes `nowUtc` from the injected `IClock` (`clock.GetCurrentInstant().ToDateTimeUtc()`) into
  `ReplaceEntries` / `AppendEntry` / `SetEntryChecked`.
- **Create:** reject with 409 (`ConflictException`) past `NotebookLimits.MaxNotebooksPerUser`. Put a new
  notebook **at the top** (Keep behaviour): it gets `Position = 0` and the handler shifts the user's others by
  +1, all in the same `SaveChangesAsync`. `POST` takes optional initial `entries` and applies them with
  `ReplaceEntries`.
- **Order** (`PUT /order`): the payload must list exactly the user's notebook ids (archived included), with
  no duplicates, else 400; index becomes `Position`.
- **List** (`GET`): `archived=false` by default; sorted pinned first, then `Position`. Each item carries
  metadata, `entryCount`, `uncheckedCount` and a preview of the first **5** entries, with RichText markdown
  cut to **300** chars. Add a repository method that loads exactly this; don't load every body.
- **Every mutation returns the whole notebook DTO** (entries in position order) — the tick and append
  included.
- **Request bodies:** the body DTO is the domain `NotebookEntryBody` hierarchy itself (it's already
  `[JsonPolymorphic]` with a `type` discriminator). ⚠️ System.Text.Json requires the `"type"` key **first** in
  the object unless `AllowOutOfOrderMetadataProperties = true`. Either set that on the API's options in
  `Api/Program.cs` (preferred — FE JSON key order shouldn't matter) or document the ordering in the FE schema.
- ⚠️ **`Api/Converters/TrimmingJsonConverter` trims every incoming string**, so markdown loses leading
  whitespace (an indented first line, a leading code block). Acceptable for v1; if it matters, exempt
  `RichTextBody.Markdown` with a property-level `[JsonConverter]`. The entity already only `TrimEnd`s markdown.
- Validators reuse `NotebookLimits` / `NotebookKindRules` for early 400s; the entity guards stay the
  authority.
- Ownership: `GetOwnedByIdAsync(id, userProfileId, …)` returning null → `NotFoundException` (404), never 403.

**Unverified:** `DeleteModuleDataAsync`'s delete order was reasoned from the FK configuration — InMemory
doesn't enforce FKs. Worth one real wipeout + account delete against production with the `claude` test
account (ask the owner for its password first) before relying on it.
