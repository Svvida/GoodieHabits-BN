# Notebooks module — build plan

> **Status: planning (2026-10-03). Nothing is built yet.** This is the phase-by-phase build checklist plus
> the decisions taken up front and *why*. When the module ships, fold the durable parts into
> `docs/notebooks-module.md` (the reference) + `ARCHITECTURE.md` §15 and delete this file — exactly what was
> done with `FINANCE_MODULE_PLAN.md` and `docs/workouts-module-plan.md`.

A new feature domain keyed on **`UserProfileId`** (not the auth `Account`), following every convention in
[`ARCHITECTURE.md`](../ARCHITECTURE.md). The [finance module](./finance-module.md) is the reference
implementation of the recipe end to end and the [workouts module](./workouts-module.md) is the most recent;
where a decision below mirrors one of theirs, the reason is cited rather than re-argued.

---

## 1. Scope

| Domain | What it owns |
|---|---|
| **`Notebooks`** | User-defined structured content: checklists, prose notes, and field-style item catalogs. A notebook is a titled container; its content is an ordered, optionally nested tree of entries, each with a typed body the client renders. |

**What it is for**, in the owner's words: a notebook that records *how to wash a bedsheet* (an item catalog
with fields, rendered as cards); a plain *list of things to buy* (a checklist with nesting); a *quick note
shown as a phone widget*; and general notes. One module, one storage shape, four renderers.

**What it is deliberately not:** a recurrence engine. "Wash the bedsheets every two weeks" is a `Quest` —
`QuestSchedule` + `QuestPeriodCalculator` already model it correctly. A notebook holds the *reference
information*; a quest holds the *cadence*. Duplicating recurrence here would give the product two calendars
that drift apart, which is the exact failure ARCHITECTURE §6 describes from the old quest model.
**Link, don't duplicate** — same posture as "Finance stays independent of Quests".

### Owner decisions locked at kickoff (2026-10-03)

| Question | Decision |
|---|---|
| Document database (Mongo/Cosmos) for the flexible content? | **No.** Relational spine + a JSON body column in the SQL Server database already in use. See §2. |
| How closed is the set of kinds? | **Typed kinds + a `Freeform` escape hatch.** Enum kinds with validated polymorphic bodies (the `ShopItemPayload` pattern), plus one kind whose body the server only size- and well-formedness-checks, so the FE can prototype a renderer with zero backend work. A kind graduates to typed-and-validated once it proves out. |
| Which kinds ship in v1? | **`Checklist`, `Note`, `Catalog`.** `Journal` is a reserved enum slot, unused — the `FinanceTransactionTypeEnum.Transfer` convention. |
| Offline sync | **Sync columns day one, delta feed later.** `DeletedAt`, `RowVersion` and `ClientId` land in the first migration and go unused until phase 5. Tombstones are the one thing that genuinely cannot be retrofitted. |
| Cross-module integrations | **Design for two, build in phase 6:** `Quest` ↔ `Notebook` link, and shopping entry → `FinanceTransaction` draft. Attachments and sharing are deferred (§7). |

---

## 2. Decisions (locked before writing code)

### Storage: relational spine + JSON body, no second database

The content is schemaless; the *queries over it* are not. Those are two different requirements and only the
first one wants a document store.

**This repository already ships the pattern.** `Domain/ValueObjects/ShopItemPayload.cs` is a
`[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]` hierarchy with six derived types, persisted into
`nvarchar(max)` by a `HasConversion` in `ShopItemConfiguration.cs:62` and discriminated client-side by the
`type` key. `ActiveUserEffectConfiguration.cs:36` does the same with `ActiveEffectValues`. The notebook module
is that pattern promoted from one payload field to a first-class feature.

**Why a second store was rejected** — the cost lands on the three things this architecture is built around:

- **`IUnitOfWork` atomicity.** The golden rule is one `SaveChangesAsync` per unit of work. There is no
  distributed transaction across SQL Server and a document store, so the moment a handler ticks an entry
  *and* drafts a `FinanceTransaction` (phase 6), or awards XP, it becomes a two-phase write with no rollback.
  Both planned integrations would have to be designed around that.
- **Ownership integrity and wipeout.** `WipeoutDataCommandHandler` already carries a comment about
  `DeleteBehavior.NoAction` and multiple cascade paths — deletion is *already* the fiddly part here. A second
  store means user data that no FK protects and no `SaveChangesAsync` cleans up, i.e. a manual, forgettable
  step in the one operation that must never be forgotten.
- **The hosting.** Production is shared MSSQL (`databaseasp.net`) behind a shared IIS app pool that dies after
  15 idle minutes — which is why there is no scheduler (ARCHITECTURE §6). Every cold start would then also pay
  a second connection handshake, for two backup/restore stories and two credential sets, at single-user data
  volumes.

**And the capability bought is one this workload does not need.** A document database earns its keep for
schemaless *querying at scale* — aggregation pipelines over heterogeneous documents, sharding, unpredictable
per-document indexes. The actual workload is one user's notebooks: tens of containers, hundreds of entries,
single-digit KB each. SQL Server is a poor fit for schemaless querying and a perfectly good fit for schemaless
storage; only the latter is required.

**The escape path stays open.** Because the body is an opaque JSON blob behind a `HasConversion`, moving it to
a document store later is mechanical. Starting split-store is the decision that cannot be undone.

**When this decision should be revisited:** cross-notebook full-text search becomes the headline feature *and*
SQL Server full-text indexing can't carry it; or bodies grow past a few hundred KB; or the product goes
multi-tenant at real scale. Until then the first reach for search is a promoted `SearchText` column (§7).

### The schema boundary — one rule

> **If the server filters, sorts, counts, paginates, reminds on, or links to it → it is a relational column.**
> **If only the client renders it → it is JSON in the body.**

Nothing in between, and no "we'll query the JSON later". This rule is what keeps a deliberately flexible
module from becoming an inner platform, and it is the reason the model below promotes `IsChecked`, `DueOn`,
`Title` and `Position` out of the body while leaving quantities, prices and field lists inside it.

### Entries are rows, not a JSON array on the notebook

The single most consequential call, and not a close one. A body-per-notebook blob means:

- ticking one shopping item rewrites the whole document, so two devices editing the same list silently lose
  each other's changes — last-write-wins at document granularity is data loss, not a conflict policy;
- the widget cannot ask for "the next five unchecked items" without downloading everything;
- there is no per-entry version to detect a conflict against, no per-entry `DueOn` to query, and no stable
  identity for an entry across an offline edit.

So: `Notebook` is the container row, `NotebookEntry` is an item row with a relational spine and a JSON body.
**A prose note is a notebook with one `RichText` entry** — uniform storage, one sync protocol, one set of
endpoints, no branching between "document-shaped" and "list-shaped" notebooks.

### Nesting is capped

`NotebookEntry.ParentEntryId` self-references, **at most two levels** (a `Section` entry may hold leaf
entries; a leaf may not hold anything). `FinanceCategory`'s "exactly two levels" is the precedent. Unbounded
trees buy a recursive-CTE query problem and a cycle-detection problem for a product need that is, concretely,
"group shopping items by aisle".

⚠️ SQL Server forbids `ON DELETE CASCADE` on a self-reference, so `ParentEntryId` is **`NoAction`** and the
delete handler removes children explicitly. Same shape as the finance FKs.

### Position *is* order

`Position` (0-based int) is a column, but **API payloads carry no `order`/`position` field — array index is
the order**. A separate order value the server has to reconcile against array order is a contradiction waiting
to happen; this is the lesson written down in the routines slice ("the routine exercise array carries no
`order` field"). Reordering is therefore a **full replacement** of the ordering for one parent, in one
`SaveChangesAsync`.

### Rich text is markdown, never HTML

Stored content is forever, so the format is chosen once. Markdown: simple, exportable, diffable, trivially
rendered by a mobile markdown library, and it needs no editor project. The structured use case (bedsheet care)
is *fields*, not rich text, so a Notion-style block editor would be paying for flexibility in the wrong place.

⚠️ **HTML is never accepted or stored.** A user-supplied body the client renders as HTML is stored XSS. The
client renders a known markdown subset; the server rejects anything else at validation time.

### Sync: three columns now, the feed in phase 5

Shipping v1 online-only is fine. Shipping it without these three columns is not:

1. **`DeletedAt` (soft delete + tombstone).** Without it a client that was offline can never learn a row was
   deleted and will resurrect it forever. **This cannot be retrofitted** — rows hard-deleted before the column
   existed are gaps nothing can reconcile. A purge pass removes tombstones older than a retention window.
2. **`RowVersion`.** The delta feed must not page on `UpdatedAt` — ties and clock skew drop rows silently.
   SQL Server `rowversion` is database-global and monotonic, so `WHERE RowVersion > @cursor ORDER BY
   RowVersion` is a correct cursor. Precedent: `QuestOccurrenceConfiguration.cs:74` already uses
   `.IsRowVersion()`.
3. **`ClientId` (Guid, client-generated) with `UNIQUE (NotebookId, ClientId)`.** A retried offline create then
   cannot duplicate. This is the `UNIQUE (ScheduleSlotId, TakenOn)` lesson applied up front: structurally
   impossible beats handler-checked.

Conflict policy, once the feed exists: entry writes carry the expected `RowVersion` → **409** on mismatch
rather than a silent clobber. A checkbox tick is exempt — it is an idempotent `PUT` carrying intent
(`{entryId, checked}`), last-write-wins by design, exactly like the supplement checklist.

⚠️ **Do not add a global `HasQueryFilter(e => e.DeletedAt == null)`.** It would make the delta feed unable to
see its own tombstones, and the bug surfaces as "deletes never sync" months later. Soft-delete filtering lives
in the repository methods, which the feed deliberately bypasses.

### Time

`DueOn` is a **`DateOnly`** (SQL `date`) — a calendar fact, for the same reason as
`FinanceTransaction.OccurredOn`, `WorkoutSession.PerformedOn` and quest occurrence periods (ARCHITECTURE §6):
it must not move when the user travels and `UserProfile.TimeZone` changes. `CheckedAt`, `DeletedAt` and the
audit timestamps stay UTC instants. "Today" always comes from `UserProfile.LocalDateOn`.

### Size caps are enforced, not hoped for

A notebook module is exactly where base64-pasted images go to kill a quota-capped shared database.
`Domain/ValueObjects/NotebookLimits.cs` (mirroring `WorkoutLimits`) holds the bounds, shared by the entity
guards and the validators: **32 KB per entry body, 512 KB per notebook, 500 entries per notebook, 200
notebooks per user, depth 2.** Attachments, when they arrive (§7), are Cloudinary URLs in the body — never
bytes in the column.

### Bodies are validated server-side

Polymorphic deserialization yields typed objects, so FluentValidation works on them normally. Skipping this
fills the table with shapes nothing validates and the renderer crashes on, which no migration can fix.
`Freeform` is the one exception and its contract is explicit: well-formed JSON within the size cap, nothing
more — a `CHECK (ISJSON(Body) = 1)` constraint plus the length guard.

### Gamification: hook now, rewards later

`BadgeTriggerEnum.NotebookEntryChecked` and the domain event exist from phase 1; **no `IBadgeAwardingStrategy`
consumes them.** Adding XP/coins later then needs no migration — precisely what
`WorkoutSessionCompletedEvent` did for workouts.

---

## 3. Data model

**`Notebook`** *(aggregate root)* — `Id`, `UserProfileId`, `Title` (100), `Kind` (`NotebookKindEnum`),
`Description?` (500), `Icon?` (50, Ionicons outline name — the finance category convention), `ColorHex?` (7),
`IsPinned`, `ArchivedAt?` (UTC), `Position` (0-based), `DeletedAt?` (UTC), `RowVersion`.
Owns `ICollection<NotebookEntry>`.
Index `(UserProfileId, Position)`; index `(UserProfileId, RowVersion)` for the feed.

**Duplicate titles are legal and unchecked.** Two notebooks called "Shopping" is an ordinary thing a person
does; there is no uniqueness rule to enforce and therefore no 409 path.

**`NotebookEntry`** — `Id`, `NotebookId`, `UserProfileId` (**denormalized**), `ParentEntryId?`,
`Position` (0-based), `Kind` (`NotebookEntryKindEnum`), `SchemaVersion` (int, default 1),
`Title?` (200), `IsChecked?` (`bool?` — null means "not a checkable kind"), `CheckedAt?` (UTC),
`DueOn?` (`DateOnly`), `Body?` (`nvarchar(max)`, JSON), `ClientId` (`Guid`), `DeletedAt?` (UTC), `RowVersion`.
Unique `(NotebookId, ClientId)`. Index `(NotebookId, ParentEntryId, Position)`.
Index `(UserProfileId, RowVersion)` for the feed. `CHECK (Body IS NULL OR ISJSON(Body) = 1)`.

`UserProfileId` is denormalized onto the entry for the same reason `SupplementIntake` carries it: the delta
feed and every ownership check are then single-table, with no join. ⚠️ Its FK must be **`NoAction`** —
`Notebook → UserProfile` already cascades, so a second cascading path to the same principal is the error SQL
Server refuses and the finance tables were reshaped to avoid.

`SchemaVersion` is what makes a body shape evolvable without a migration: a reader that sees a version it
doesn't know renders the entry read-only rather than crashing, and an upgrade is a pure function applied on
read.

### Bodies (`Domain/ValueObjects/NotebookEntryBody.cs`)

`[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]` over an abstract base, one `[JsonDerivedType]` per
kind — structurally identical to `ShopItemPayload`.

- **`ChecklistItemBody`** — `Quantity?` (decimal), `Unit?` (20), `UnitPrice?` (decimal), `Note?` (500).
  `UnitPrice` is what phase 6's finance draft reads.
- **`RichTextBody`** — `Markdown` (string, capped).
- **`CatalogItemBody`** — `Fields` (`List<CatalogField>`, each `{ Label (60), Value (500), ValueKind? }`),
  `Note?` (500). The bedsheet case: *Temperature / 30 °C*, *Cycle / delicate*, *Bleach / no*.
- **`SectionBody`** — nothing; a `Section` is title-only and exists to group children.
- **`FreeformBody`** — `Data` (`JsonElement`). Opaque, size-checked, never interpreted by the server.

### Enums to add

`NotebookKindEnum` { `Checklist`, `Note`, `Catalog`, `Freeform`, **`Journal`** (reserved, unused) },
`NotebookEntryKindEnum` { `ChecklistItem`, `RichText`, `CatalogItem`, `Section`, `Freeform` };
plus `NotebookEntryChecked` on `BadgeTriggerEnum`.

**The kind pair is validated as a pair.** A `Checklist` notebook accepts `ChecklistItem` and `Section`; a
`Note` accepts `RichText`; a `Catalog` accepts `CatalogItem` and `Section`; `Freeform` accepts anything. The
table lives in one place in the domain, not restated in each validator — the call the workouts module made for
set-metric validation.

### Calculators

**None.** There is no business math in this module — a deliberate note, because every other recent module
added one and their absence here is a signal, not an omission. The invariants (depth, kind pairing, size caps,
checkable-vs-not) are entity guards throwing `AppException` subclasses.

### Value objects

`NotebookLimits` (bounds shared by entity guards and validators — the `WorkoutLimits` pattern).

### Repositories on `IUnitOfWork`

`INotebookRepository`, `INotebookEntryRepository`.

---

## 4. API surface (draft)

All `[Authorize]`, identity via `User.GetCurrentUserProfileId()`. Enums serialize as strings; `DateOnly` is
`"YYYY-MM-DD"`. **Every mutating endpoint returns the whole notebook** so the client repaints from one
response — the contract the sessions and checklist slices settled on.

| Route | Verbs |
|---|---|
| `api/notebooks` | `GET` (filters `kind` / `includeArchived` / `pinned`) · `POST` · `GET /{id}` (with entries) · `PUT /{id}` (metadata) · `PATCH /{id}/pinned` · `PATCH /{id}/archived` · `DELETE /{id}` |
| `api/notebooks/order` | `PUT` (full replacement of notebook ordering) |
| `api/notebooks/{id}/entries` | `POST` · `PATCH /{entryId}` (partial: title / body / dueOn / parent) · `DELETE /{entryId}` |
| `api/notebooks/{id}/entries/{entryId}/checked` | `PUT` (idempotent, carries intent) |
| `api/notebooks/{id}/entries/order` | `PUT` (full replacement for one parent) |
| `api/notebooks/{id}/content` | `PUT` (full replacement of the whole entry tree — bulk edit and offline sync) |
| `api/notebooks/widget` | `GET` (pinned notebooks, trimmed payload) |
| `api/notebooks/changes` | `GET ?since={cursor}` (phase 5; includes tombstones) |

**`PUT /{id}/content` is full replacement**, so retrying an identical payload after a flaky connection leaves
the same tree rather than a doubled one — the `PUT /sessions/{id}/log` precedent, and the same caveat: an empty
array clears the notebook, so always send the whole tree. Entries are matched on `ClientId`, which is what
makes the retry idempotent rather than merely repeatable.

**`GET /notebooks/widget`** is the one endpoint shaped by a non-screen consumer: pinned notebooks only, each
trimmed to its title plus the first N unchecked entries, sized to be cheap enough for a background refresh on
a phone. It exists as its own route rather than a `?widget=true` flag because its payload shape is genuinely
different, and because a widget's caching rules should not be coupled to the list screen's.

---

## 5. Phases

Each phase ends green (`dotnet test Application.Tests`) and is independently shippable.

**Phase 0 — contract.** This document, plus a first `docs/notebooks-api-schema.ts` skeleton so the FE work can
start against the shape before the endpoints exist.

**Phase 1 — Domain + persistence.** Both entities, both enums, the body hierarchy, `NotebookLimits`, the
repository interfaces, EF configurations, `AppDbContext` `DbSet`s, `UnitOfWork` wiring, the badge trigger slot
and domain event, the migration, and pure unit tests for every entity guard (depth, kind pairing, size caps,
check semantics). **All three sync columns ship here**, unused.

**Phase 2 — Notebooks CRUD.** The container slice end to end: list with filters, create, read-with-entries,
metadata update, pin, archive, delete (cascading to entries), reorder. Thin controller. Ownership is
404-on-another-user's-row throughout.

**Phase 3 — Entries and the three kinds.** `ChecklistItem` + `Section` (with nesting and reorder), `RichText`,
`CatalogItem`, `Freeform`'s size-only path; the idempotent `checked` toggle; `PUT /content` full replacement;
per-kind body validators. This is the phase that makes all three v1 use cases real.

**Phase 4 — Widget and quick capture.** `GET /notebooks/widget`, and the pinned-inbox path: one notebook the
client can append to in a single call with the smallest possible payload. The fastest route from "thought of
it" to "it's in the system" is the retention argument for this whole module.

**Phase 5 — Sync.** `GET /notebooks/changes?since=`, tombstone emission, the retention purge, `RowVersion`
preconditions on entry writes → 409, and the documented conflict policy. Nothing here needs a migration,
because phase 1 paid for it.

**Phase 6 — Integrations.** `Quest` ↔ `Notebook` link (a quest references a checklist; its `QuestTarget`
amount can be fed by unchecked entries) and shopping entry → `FinanceTransaction` draft from
`ChecklistItemBody.UnitPrice`. Both are additive; the FK from `Quest` is nullable and `SetNull`.

**Phase 7 — Docs & handoff.** `docs/notebooks-module.md` (reference, replacing this file),
`ARCHITECTURE.md` §15, final `docs/notebooks-api-schema.ts`, regenerated `docs/swagger.json`, and the Polish
FE instruction document in the style of `docs/trening-frontend.md`.

---

## 6. Persistence hazards — read before writing the first migration

- ⚠️ **`NotebookEntry` has two FKs to principals that cascade from `UserProfile`.** `UserProfileId` must be
  `NoAction` (the `Notebook → UserProfile` path already cascades), or SQL Server rejects the migration. Same
  reshaping the finance tables needed.
- ⚠️ **`ParentEntryId` is a self-reference, so it cannot cascade** — `NoAction`, with the delete handler
  removing children explicitly.
- ⚠️ **No global soft-delete query filter** (see §2) — it would blind the phase-5 feed to its own tombstones.
- ⚠️ **`WipeoutDataCommandHandler` must be extended** in phase 1, in the same breath as the migration. Because
  of the `NoAction` FK above, entries have to be removed explicitly like the finance rows are.
- **A new `IEntityTypeConfiguration` must actually be registered in `AppDbContext`** — an unregistered
  configuration **fails silently and voids everything in it**.
- **No `HasData` in v1**, so the `FinanceCategories` / `Exercises` IDENTITY mine does not apply. If system
  notebook *templates* are ever seeded (§7), reseed that table's identity to 100 000 in its first migration
  and never seed at or above it.
- **The InMemory provider does not enforce the `ISJSON` check constraint, the unique `(NotebookId, ClientId)`
  index, or `rowversion` semantics.** Value converters do work there, so body round-tripping is testable; the
  constraints that make bad states impossible are not. Phase 5's cursor logic deserves a test against a
  relational provider, which is the case ARCHITECTURE §10 keeps making.
- `dotnet` on `PATH` is runtime-only; use `C:\Users\Swida\.dotnet\dotnet.exe`.
- EF design-time commands need `-- production` (`-- development` points at a dead local instance):
  ```
  dotnet ef migrations add <Name>  --project Infrastructure --startup-project Api -- production
  dotnet ef database update        --project Infrastructure --startup-project Api -- production
  ```

---

## 7. Deferred — designed for, not built

- **User-defined templates (schema-as-data)** — "Laundry item" as a user-created type with declared fields, so
  the second entry onward is a form rather than freehand. This is the honest end state of the bedsheet idea,
  and the highest inner-platform risk in the module: it turns the user into a schema author and the server
  into an interpreter. `SchemaVersion` and the `CatalogItemBody` field list are shaped so it stays additive.
- **Shared notebooks via `Friendship`** — a household shopping list is the highest-value idea on this list, and
  it turns sync from multi-device into **multi-writer**, which is a materially harder problem. Gate it behind
  phase 5 and treat it as its own plan.
- **Attachments** — a photo of the actual wash-care label, via the existing `Infrastructure/Photos/`
  Cloudinary service. URLs in the body; the no-bytes-in-the-column rule in §2 already covers it.
- **`Journal` kind** — dated entries plus analytics in the shape of the existing finance/quest analytics
  slices. The enum slot is reserved from phase 1.
- **Cross-module search** — one place that searches notebooks, quests and transactions. The first reach is a
  promoted `SearchText` column (persisted computed or handler-maintained) plus a SQL Server full-text index;
  querying the JSON is the thing §2's rule forbids.
- **Export** to markdown / JSON — cheap, and a real trust signal for anything that holds a person's notes.
- **XP / coins / badges for notebook activity** — the trigger and event exist from phase 1; only the
  `IBadgeAwardingStrategy` is missing.
- **Collaborative real-time editing** — SignalR is already wired, but this needs a conflict model stronger than
  last-write-wins (CRDT or OT) and should not be attempted as an extension of phase 5.
