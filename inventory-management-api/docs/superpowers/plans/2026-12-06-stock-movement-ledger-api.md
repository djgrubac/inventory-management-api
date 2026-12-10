# Stock Movement Ledger (API) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task by task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Every stock change is written as a permanent `StockMovement` row through one ledger service, with:
- transfers as a third order type
- adjustments that need a reason
- an item-card endpoint with running balances
- products showing their real total stock

**Architecture:**
- A new `IStockLedger` (Application interface, Infrastructure implementation) is the only code that writes `Stocks`.
- Handlers do their work inside `ledger.CommitAsync(stage)`, which saves once. On a sequence-number collision it clears tracked state and runs the stage again, once.
- Each product+warehouse's movements are numbered (`Sequence`) with a unique index. That number is the concurrency guard.
- Existing history is rebuilt in the migration with PostgreSQL SQL.

**Tech Stack:** .NET 10, EF Core 10 + Npgsql (PostgreSQL), MediatR, FluentValidation, NUnit + FluentAssertions + Moq, and SQLite in-memory for integration tests.

**Spec:** `docs/superpowers/specs/2026-12-06-stock-movement-ledger-design.md`. Read it first. The portal (`inventory-management-web`) gets its own plan once this one is done.

## Global Constraints

- **Enums:** `StockMovementType { OpeningBalance = 1, Receipt = 2, Dispatch = 3, TransferOut = 4, TransferIn = 5, Adjustment = 6 }`, `AdjustmentReason { StockCount = 1, Damaged = 2, Lost = 3, Found = 4, Other = 5 }` and `OrderType.Transfer = 3`.
- **Enum storage:** `StockMovement.Type` and `StockMovement.Reason` are stored as strings (`HasConversion<string>()`, like `UserWarehousePermission.Permission`). `OrderType` stays an int.
- **User-facing messages (exact text):**
  - `"Quantity unchanged."`
  - `"Counted quantity can't be negative."`
  - `"A note is required when the reason is Other."`
  - `"Insufficient stock for {productName}: {available} available, {required} required."`
  - `"This product has stock history and can't be deleted."`
  - `"A transfer needs a destination warehouse."`
  - `"A transfer's destination must be a different warehouse."`
  - `"Only transfers have a destination warehouse."`
  - `"You need write access to both warehouses of this transfer."`
  - `"Stock changed at the same time. Please try again."` (HTTP 409)
- **Adjustment note:** at most 500 characters, trimmed, and stored as null when it's empty.
- **Item card paging:** default page size 25, maximum 100. `From` is inclusive and `To` is exclusive (both `DateTimeOffset`). Rows are ordered by `(OccurredAt, Id)`.
- **Nothing outside `StockLedger` writes `Stocks`.** A stage passed to `CommitAsync` must never call a repository `AddAsync`/`UpdateAsync`/`SaveChanges`. It only changes tracked entities and calls `PostAsync`.
- **Migration SQL is PostgreSQL only.** Integration tests use SQLite with `EnsureCreated` and never run migrations.
- **Out of scope:**
  - Issue #33's unique `Stocks(WarehouseId, ProductId)` index.
  - `src/Web/wwwroot/api/specification.json`. It's stale and nothing regenerates it.
- **The portal will break until its plan lands.** The adjust payload changes, the product create/update payloads change, and `ProductDTO.StockQuantity` becomes nullable. That's expected.
- **Commands** (from the repo root):
  - build: `dotnet build`
  - tests: `dotnet test`
  - migration: `dotnet tool restore && dotnet ef migrations add <Name> --project src/Infrastructure --startup-project src/Web`
  - model check: `dotnet ef migrations has-pending-model-changes --project src/Infrastructure --startup-project src/Web`

## Review Focus

1. **Date-range edges.** A movement stamped exactly at `From` is included, and one exactly at `To` is excluded. The portal sends local midnights. *(Test in Task 7.)*
2. **A product with no movements**, either in the range or at all, returns 200 with an empty list and opening = closing, not 404. *(Test in Task 7.)*
3. **Adjusting a product the warehouse has never stocked.** Counted 0 → "Quantity unchanged." Counted 5 → creates the stock row with an adjustment of +5. *(Test in Task 4.)*
4. **A whitespace-only note with reason Other** is treated as missing. *(Test in Task 4.)*
5. **A double-clicked Complete** (two completes of the same order at the same time) applies stock once. The second request ends with "A Completed order cannot be changed." *(Test in Task 5.)*

---

### Task 1: Ledger schema

**Files:**
- Create: `src/Domain/Entities/StockMovement.cs`, `src/Domain/Enums/StockMovementType.cs`, `src/Domain/Enums/AdjustmentReason.cs`
- Modify: `src/Domain/Entities/Stock.cs`, `src/Infrastructure/Data/ApplicationDbContext.cs`
- Create: migration `AddStockLedger` (generated)
- Create: `tests/Application.IntegrationTests/Ledger/StockMovementSchemaTests.cs`
- Modify: `tests/Application.IntegrationTests/Testing/TestData.cs`

**Interfaces:**
- Produces:
  - `StockMovement : BaseEntity` with:
    - `int ProductId`, `Product Product`
    - `int WarehouseId`, `Warehouse Warehouse`
    - `int Sequence`, `int Quantity`, `StockMovementType Type`, `int BalanceAfter`
    - `DateTimeOffset OccurredAt`, `string? CreatedBy`
    - `int? OrderId`, `Order? Order`
    - `AdjustmentReason? Reason`, `string? Note`
  - `Stock.LastMovementSequence` (int, default 0)
  - `ApplicationDbContext.StockMovements` (`DbSet<StockMovement>`)
  - `TestData.Movement(Product product, Warehouse warehouse, int sequence, int quantity, StockMovementType type, int balanceAfter, DateTimeOffset occurredAt, Order? order = null, string? createdBy = null)`

- [ ] **Step 1: Write the failing test** `StockMovementSchemaTests.SavingTwoMovementsWithTheSameSequenceForOneStock_Fails`. It seeds a product and a warehouse, saves a movement with sequence 1, then saves a second one with sequence 1 for the same pair:

```csharp
var act = () => SeedAsync(TestData.Movement(_hammer, _main, 1, 5, StockMovementType.Receipt, 10, TestData.BaseTime));
await act.Should().ThrowAsync<DbUpdateException>();
```

Add a second test, `SameSequenceInAnotherWarehouse_IsAllowed`, which saves sequence 1 for the same product in another warehouse and expects no throw.

- [ ] **Step 2: Run** `dotnet test tests/Application.IntegrationTests --filter StockMovementSchemaTests`. Expected: a compile failure (`StockMovement` doesn't exist yet).

- [ ] **Step 3: Add the entity, enums and `Stock.LastMovementSequence`.** Configure them inline in `ApplicationDbContext.OnModelCreating`, next to the existing `Stock` block:
  - table `"StockMovements"`
  - `Type` and `Reason` stored as strings
  - `Note` max length 500
  - unique index on `(ProductId, WarehouseId, Sequence)`, plus an index on `(ProductId, OccurredAt)`
  - foreign keys to `Product`, `Warehouse` and `Order` with `DeleteBehavior.Restrict`. Add the comment "Movements are history: they're never deleted, so nothing they point to can be deleted either."

- [ ] **Step 4: Run the tests again.** Expected: both pass.

- [ ] **Step 5: Generate the migration** `AddStockLedger` and run the model check. Expected: "No changes have been made to the model since the last migration."

- [ ] **Step 6: Run** `dotnet test`. Expected: everything passes.

- [ ] **Step 7: Commit**: `git commit -m "Add StockMovement entity and ledger schema"`.

---

### Task 2: Rebuild history in the migration, plus the seed and verify scripts

**Files:**
- Modify: the `AddStockLedger` migration's `Up()` (append the SQL after the generated schema code)
- Modify: `scripts/seed-dummy-data.sql`, `scripts/verify-seed-data.sql`

**Interfaces:**
- Consumes: the `StockMovements` table and `Stocks.LastMovementSequence` from Task 1.

- [ ] **Step 1: Add `verify-seed-data.sql` rules.** These go in the "Violations" union, and each counts rows that break the rule:
  - `'stock <> sum(movements)'`: `Stocks` full-joined to `SUM("Quantity")` per (ProductId, WarehouseId).
  - `'last sequence <> movement count'`: `"LastMovementSequence"` differs from either the count or the max `"Sequence"` of that pair's movements (0 when there are none).
  - `'balance chain broken'`: `"BalanceAfter" <> COALESCE(lag("BalanceAfter") OVER (PARTITION BY "ProductId","WarehouseId" ORDER BY "Sequence"), 0) + "Quantity"`.
  - `'last balance <> stock'`: the movement whose `"Sequence" = s."LastMovementSequence"` has a `"BalanceAfter"` other than `s."Quantity"`.
  - `'zero-quantity movement'` and `'movement without stock row'`.
  - `'completed order line without its movements'`: per completed line, the number of movements with that `OrderId` and `ProductId` must be 2 for `"Type" = 3` and 1 otherwise.
  - `'movement on an order that is not completed'`.

  Also change these existing rules:
  - Widen `'unknown status / type'` to `"Type" NOT IN (1, 2, 3)`.
  - Replace `'stock below zero at some point (seeded products)'` with a count of seeded-product movements where `"BalanceAfter" < 0`.
  - Delete `'stock <> completed in - out (seeded products)'`, then delete the `moves` and `balance` CTEs if nothing else uses them. Adjustments and transfers make that rule wrong, and the ledger rules replace it.

- [ ] **Step 2: Append the rebuild SQL** to `Up()` with `migrationBuilder.Sql(...)`. This is the algorithm, with exact ordering and types:

```sql
DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM "Stocks" GROUP BY "ProductId", "WarehouseId" HAVING count(*) > 1) THEN
    RAISE EXCEPTION 'Duplicate Stocks rows for the same product and warehouse; merge them before running this migration.';
  END IF;
END $$;

WITH lines AS (
    SELECT i."ProductId", o."WarehouseId", o."Id" AS order_id, i."Id" AS line_id,
           o."LastModified" AS occurred_at, o."LastModifiedBy"::citext AS created_by,
           CASE o."Type" WHEN 1 THEN 'Receipt' ELSE 'Dispatch' END AS type,
           CASE o."Type" WHEN 1 THEN i."Quantity" ELSE -i."Quantity" END AS qty
      FROM "OrderItems" i JOIN "Orders" o ON o."Id" = i."OrderId"
     WHERE o."Status" = 3 AND o."Type" IN (1, 2) AND i."Quantity" > 0
), per_stock AS (
    SELECT "ProductId", "WarehouseId", min(occurred_at) AS first_at, sum(qty) AS total FROM lines GROUP BY 1, 2
), opening AS (
    SELECT s."ProductId", s."WarehouseId", NULL::int AS order_id, NULL::int AS line_id,
           COALESCE(p.first_at - interval '1 second', s."Created") AS occurred_at, NULL::citext AS created_by,
           'OpeningBalance' AS type, s."Quantity" - COALESCE(p.total, 0) AS qty
      FROM "Stocks" s LEFT JOIN per_stock p ON p."ProductId" = s."ProductId" AND p."WarehouseId" = s."WarehouseId"
), all_moves AS (
    SELECT * FROM lines UNION ALL SELECT * FROM opening WHERE qty <> 0
)
INSERT INTO "StockMovements" ("Uid","ProductId","WarehouseId","Sequence","Quantity","Type","BalanceAfter","OccurredAt","CreatedBy","OrderId")
SELECT gen_random_uuid(), "ProductId", "WarehouseId", row_number() OVER w, qty, type,
       sum(qty) OVER (w ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW), occurred_at, created_by, order_id
  FROM all_moves
WINDOW w AS (PARTITION BY "ProductId", "WarehouseId" ORDER BY occurred_at, (type <> 'OpeningBalance'), order_id, line_id)
 ORDER BY occurred_at, (type <> 'OpeningBalance'), order_id, line_id;   -- Ids follow time, which the item card's (OccurredAt, Id) order relies on

UPDATE "Stocks" s SET "LastMovementSequence" = m.last_seq
  FROM (SELECT "ProductId", "WarehouseId", max("Sequence") AS last_seq FROM "StockMovements" GROUP BY 1, 2) m
 WHERE m."ProductId" = s."ProductId" AND m."WarehouseId" = s."WarehouseId";
```

- [ ] **Step 3: Add section "9b. Stock ledger" to `seed-dummy-data.sql`,** before `COMMIT`:
  - **Guard:** a `DO` block that raises `'Seeded stock rows already have movements; seed into a database without them.'` if any `StockMovements` row matches a `seed_stock` (wh_id, product_id) pair.
  - **Movements:** insert one movement per line of every completed seeded order (`seed_line_all` ⋈ `seed_order_all` ⋈ `seed_order_map`, `status = 3`), mapped as follows:
    - `Type`: `'Receipt'` for type 1, `'Dispatch'` for type 2
    - `Quantity` = ±qty
    - `OccurredAt` = `o.modified`
    - `CreatedBy` = `o.by_user`
    - `OrderId` = `m.id`
    - `Sequence` and `BalanceAfter` come from a window partitioned by (product, warehouse) and ordered by `o.modified, o.type, m.id`. That's the order the old verify replay used: deliveries first on ties.
  - **Sequence:** set `Stocks."LastMovementSequence"` for the seeded pairs.
  - **Header comment:** note that seeded stock is fully explained by orders, so seeded data has no opening balances.

- [ ] **Step 4: Verify on a scratch database that already has pre-ledger data.** Set `ConnectionStrings__DefaultConnection` to `Database=inventory_management_ledger_check` (same host, port 5433 and credentials as your local DB) so your real local database isn't touched. Then run:

```bash
dotnet ef database update AddUsersRolesAndWarehousePermissions --project src/Infrastructure --startup-project src/Web
git show develop:scripts/seed-dummy-data.sql > "$TMPDIR/seed-old.sql" && psql -h localhost -p 5433 -U postgres -d inventory_management_ledger_check -v size=small -f "$TMPDIR/seed-old.sql"
psql -h localhost -p 5433 -U postgres -d inventory_management_ledger_check -c 'UPDATE "Stocks" SET "Quantity" = "Quantity" + 3 WHERE "Id" IN (SELECT "Id" FROM "Stocks" ORDER BY "Id" LIMIT 5)'
dotnet ef database update --project src/Infrastructure --startup-project src/Web
psql -h localhost -p 5433 -U postgres -d inventory_management_ledger_check -f scripts/verify-seed-data.sql
psql -h localhost -p 5433 -U postgres -d inventory_management_ledger_check -c 'SELECT "Type", count(*) FROM "StockMovements" GROUP BY 1'
```

  Expected: every violation is 0, and there are exactly 5 `OpeningBalance` rows. Those come from the 5 rows bumped by +3, which simulate past adjustments that were never recorded.

- [ ] **Step 5: Verify the fresh path.** Run `dotnet ef database drop --force` (with the same scratch connection string), then `database update`, then the **new** seed (`-v size=small`), then verify. Expected: every violation is 0 and there are no `OpeningBalance` rows. Drop the scratch database at the end.

- [ ] **Step 6: Commit**: `git commit -m "Rebuild stock history from completed orders; ledger checks in seed and verify scripts"`.

---

### Task 3: The stock ledger service

**Files:**
- Create: `src/Application/Common/Interfaces/IStockLedger.cs`, `src/Application/Common/Models/StockPosting.cs`, `src/Application/Common/Exceptions/ConflictException.cs`
- Create: `src/Infrastructure/Data/StockLedger.cs`
- Modify: `src/Infrastructure/DependencyInjection.cs` (register `IStockLedger` → `StockLedger`, scoped), `src/Web/Infrastructure/CustomExceptionHandler.cs` (`ConflictException` → 409 `ProblemDetails`, with `Title = "Conflict"`, `Detail = ex.Message`, `Type = "https://tools.ietf.org/html/rfc7231#section-6.5.8"`)
- Create: `tests/Application.IntegrationTests/Testing/FixedTimeProvider.cs`, `tests/Application.IntegrationTests/Testing/TestUser.cs`, `tests/Application.IntegrationTests/Ledger/StockLedgerTests.cs`, `tests/Application.UnitTests/LedgerMock.cs`

**Interfaces:**
- Produces:

```csharp
public record StockPosting(int ProductId, int WarehouseId, int Quantity, StockMovementType Type,
                           int? OrderId = null, AdjustmentReason? Reason = null, string? Note = null);

public interface IStockLedger
{
    // Current balance, including postings already staged in this unit of work; 0 when there's no Stocks row.
    Task<int> GetBalanceAsync(int productId, int warehouseId, CancellationToken cancellationToken);
    // Stages one movement and the matching Stocks change. Saves nothing.
    Task PostAsync(StockPosting posting, CancellationToken cancellationToken);
    // Runs stage, then saves once. On a sequence collision: clears tracked state, runs stage once more, then throws ConflictException.
    Task CommitAsync(Func<CancellationToken, Task> stage, CancellationToken cancellationToken);
}
```

  - `ConflictException(string message) : Exception`
  - `FixedTimeProvider(DateTimeOffset now) : TimeProvider`
  - `TestUser(string? id) : IUser`
  - `LedgerMock.Create(List<StockPosting> posted, Func<int, int, int>? balance = null) : Mock<IStockLedger>`. Its `CommitAsync` invokes the stage, `PostAsync` appends to `posted`, and `GetBalanceAsync` returns `balance(productId, warehouseId)` (0 by default).

- [ ] **Step 1: Write the failing tests** in `StockLedgerTests`. They use the real `StockLedger` over `CreateContext()`, with `FixedTimeProvider(TestData.BaseTime)` and `TestUser("auth0|tester")`:
  - `Post_ToStockWithoutRow_CreatesStockAndFirstMovement`: Receipt +5 gives `Stocks.Quantity == 5`, `LastMovementSequence == 1`, and a movement with `Sequence 1, BalanceAfter 5, OccurredAt BaseTime, CreatedBy "auth0|tester"`.
  - `TwoPostingsOnOneStockInOneCommit_GetConsecutiveSequences`: +5 then −2 gives sequences 1 and 2, balances 5 and 3, and a stock of 3.
  - `Post_BelowZero_ThrowsAndSavesNothing`: a stock of 2 (seeded with one Receipt movement and `LastMovementSequence 1`) and Dispatch −5 throw `ValidationException` with the message `"Insufficient stock for Hammer: 2 available, 5 required."`. A fresh context still shows 2 and one movement.
  - `GetBalance_SeesPostingsStagedEarlierInTheSameCommit`
  - `Post_Zero_ThrowsArgumentException`
  - `Commit_WhenAnotherCommitTakesTheSameSequence_RetriesAndSucceeds`: during the first run of the stage, after it has posted, a **second** context+ledger commits a +1 to the same stock. The outer commit then succeeds, and the stock ends at 1 + 5 with sequences 1 and 2 (outer posting second).
  - `Commit_WhenTheCollisionRepeats_ThrowsConflictException`: the competing commit happens on every run of the stage.

- [ ] **Step 2: Run** `dotnet test tests/Application.IntegrationTests --filter StockLedgerTests`. Expected: a compile failure.

- [ ] **Step 3: Implement `StockLedger(ApplicationDbContext context, IUser user, TimeProvider time)`.**
  - Find the stock from `context.Stocks.Local` first, then from the database (tracked). Create it if it's missing.
  - The new balance must be ≥ 0. Look up the product name only when that check fails.
  - Bump `LastMovementSequence` and add the movement.
  - **Collision test:** `ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_StockMovements_ProductId_WarehouseId_Sequence" }` or `SqliteException { SqliteExtendedErrorCode: 2067 }` whose message contains `"StockMovements.Sequence"`. Infrastructure already references both Npgsql and Microsoft.Data.Sqlite.

- [ ] **Step 4: Run the tests again.** Expected: all pass.

- [ ] **Step 5: Add the 409 mapping** to `CustomExceptionHandler`, then run `dotnet build && dotnet test`. Expected: everything passes.

- [ ] **Step 6: Commit**: `git commit -m "Add IStockLedger: one transactional path for stock changes"`.

---

### Task 4: Adjust with counted total and reason

**Files:**
- Modify: `src/Application/Stock/Commands/AdjustStockCommand.cs`, `AdjustStockCommandHandler.cs`
- Create: `src/Application/Stock/Commands/AdjustStockCommandValidator.cs`
- Modify: `src/Web/Controllers/StocksController.cs` (Swagger summary: "Adjust stock to a counted quantity", and add a 400 response)
- Rewrite: `tests/Application.UnitTests/Stock/Commands/AdjustStockCommandHandlerTests.cs`
- Create: `tests/Application.UnitTests/Stock/Commands/AdjustStockCommandValidatorTests.cs`

**Interfaces:**
- Consumes: `IStockLedger`, `StockPosting` and `LedgerMock` from Task 3.
- Produces: `record AdjustStockCommand(Guid WarehouseUid, Guid ProductUid, int CountedQuantity, AdjustmentReason Reason, string? Note) : IRequest`. The handler's constructor becomes `(IBaseRepository<Warehouse>, IBaseRepository<Product>, IStockLedger, ICurrentUserAccess)`.

- [ ] **Step 1: Write the failing validator tests:**
  - a negative `CountedQuantity` fails with `"Counted quantity can't be negative."`
  - `Reason = Other` with a null, `""` or `"   "` note fails with `"A note is required when the reason is Other."`
  - a 501-character note fails
  - `Reason = (AdjustmentReason)99` fails
  - `Damaged` with no note passes

- [ ] **Step 2: Write the failing handler tests**, using `LedgerMock` with `balance = (_, _) => 50`:
  - `Counted47_PostsAdjustmentOfMinus3WithReasonAndTrimmedNote`. The posting is `new StockPosting(product.Id, warehouse.Id, -3, StockMovementType.Adjustment, null, AdjustmentReason.Damaged, "dropped")` (the note was sent as `"  dropped "`).
  - `CountedEqualsBalance_ThrowsQuantityUnchanged`, with no posting.
  - `NeverStockedWarehouse_Counted0_ThrowsQuantityUnchanged` and `NeverStockedWarehouse_Counted5_PostsPlus5`, both with balance 0 *(Review Focus 3)*.
  - `ReadOnlyWarehouse_ThrowsForbidden`
  - `UnknownWarehouse_ThrowsNotFound`
  - `UnknownProduct_ThrowsNotFound`

- [ ] **Step 3: Run** `dotnet test tests/Application.UnitTests --filter AdjustStock`. Expected: failures.

- [ ] **Step 4: Implement it.** The whole handler body runs inside `ledger.CommitAsync`:
  1. Load the warehouse, then `EnsureCanWrite`, then load the product.
  2. `delta = CountedQuantity − GetBalanceAsync`.
  3. If `delta == 0`, throw `ValidationException(nameof(CountedQuantity), "Quantity unchanged.")`.
  4. Otherwise `PostAsync`.

  Trim the note, and store an empty note as null.

- [ ] **Step 5: Run the tests again.** Expected: pass.

- [ ] **Step 6: Commit**: `git commit -m "Adjust stock to a counted quantity with a required reason"`.

---

### Task 5: Order completion through the ledger, and removing the other stock writers

**Files:**
- Modify: `src/Application/Order/Commands/ChangeStatus/ChangeOrderStatusCommandHandler.cs`
- Modify: `src/Application/Common/Interfaces/IStockRepository.cs`, `src/Infrastructure/Data/StockRepository.cs` (remove `AddAsync`/`UpdateAsync`)
- Delete: `src/Application/Stock/StockService.cs`, `src/Application/Common/Interfaces/IStockServise.cs`, `src/Application/Order/OrderService.cs`, `src/Application/Common/Interfaces/IOrderService.cs` (none of them are registered in DI)
- Rewrite: `tests/Application.UnitTests/Order/Commands/ChangeOrderStatusCommandHandlerTests.cs`
- Create: `tests/Application.IntegrationTests/Ledger/CompleteOrderTests.cs`, `tests/Application.IntegrationTests/Testing/InterleavingLedger.cs`
- Modify: `tests/Application.IntegrationTests/Repositories/StockRepositoryTests.cs` (drop the tests for the removed methods)

**Interfaces:**
- Consumes: `IStockLedger` from Task 3.
- Produces:
  - the constructor `ChangeOrderStatusCommandHandler(IOrderRepository, IStockLedger, ICurrentUserAccess)`. The status is saved by `CommitAsync`, never by `IOrderRepository.UpdateAsync`.
  - the test helper `InterleavingLedger(IStockLedger inner, Func<Task> competitor) : IStockLedger`. It delegates everything to `inner`, but on the **first** run of a `CommitAsync` stage it awaits `competitor()` after the stage. It's used to simulate a second request that commits in between.

- [ ] **Step 1: Write the failing unit tests**, with `LedgerMock`:
  - `CompleteIncoming_PostsReceiptPerLine`: postings `(p1, wh, +5, Receipt, order.Id)` and `(p2, wh, +3, Receipt, order.Id)`, status Completed.
  - `CompleteOutgoing_PostsDispatchPerLine` (negative quantities)
  - `Cancel_PostsNothing`
  - `TerminalOrder_ThrowsValidation`
  - `EmptyOrder_ThrowsValidation`
  - `OrderNotFound_ThrowsNotFound`
  - `ReadOnlyWarehouse_ThrowsForbidden`

- [ ] **Step 2: Write the failing integration tests** in `CompleteOrderTests`. They use real `OrderRepository` + `StockLedger` + the handler on one context:
  - `CompleteOutgoing_SecondLineShort_SavesNothing`: stocks stay as they were, no movements are added, and the order stays Pending.
  - `CompleteIncomingThenOutgoing_StocksEqualSumOfMovements`
  - `CompletingTheSameOrderTwiceConcurrently_AppliesStockOnce` *(Review Focus 5)*. Use `InterleavingLedger`: its competitor completes the same order through a second context, handler and `StockLedger`. The outer call must throw `ValidationException` with the message `"A Completed order cannot be changed."`, and the stock must reflect one completion.

- [ ] **Step 3: Run** `dotnet test --filter "ChangeOrderStatus|CompleteOrderTests"`. Expected: failures.

- [ ] **Step 4: Implement it.**
  - The handler body runs inside `CommitAsync`: load, access check, terminal/empty checks, then one `PostAsync` per line (Receipt +qty for incoming, Dispatch −qty for outgoing), then set `order.Status`.
  - Delete the old availability loop. The ledger now enforces availability, and the single save makes it all-or-nothing.
  - Remove `AddAsync`/`UpdateAsync` from `IStockRepository`, delete the four dead files, and fix whatever breaks in the build.

- [ ] **Step 5: Run** `dotnet build && dotnet test`. Expected: everything passes, and `grep -rn "Stocks.Update\|Stocks.Add\|\.Quantity +=\|\.Quantity -=" src` shows nothing outside `StockLedger.cs`.

- [ ] **Step 6: Commit**: `git commit -m "Complete orders through the stock ledger in one save"`.

---

### Task 6: Transfer orders

**Files:**
- Modify: `src/Domain/Enums/OrderType.cs` (`Transfer = 3`), `src/Domain/Entities/Order.cs` (`int? DestinationWarehouseId`, `Warehouse? DestinationWarehouse`), `ApplicationDbContext.cs` (foreign key Restrict)
- Create: migration `AddOrderDestinationWarehouse`
- Create: `src/Application/Common/Security/OrderAccessExtensions.cs`
- Modify:
  - `Order/Commands/Create/*` (command, validator, handler)
  - `Order/Commands/AddItem/AddOrderItemCommandHandler.cs`, `RemoveItem/RemoveOrderItemCommandHandler.cs`, `ChangeStatus/ChangeOrderStatusCommandHandler.cs`
  - `Order/Queries/**` (all four handlers)
  - `src/Infrastructure/Data/OrderRepository.cs` (include `DestinationWarehouse`, and `GetByWarehouseUidAsync` matches either warehouse)
  - `src/Application/Common/Models/OrderDTO.cs` (`WarehouseDTO? DestinationWarehouse`)
  - `scripts/verify-seed-data.sql` (rule `'transfer destination rule'`: `("Type" = 3) <> ("DestinationWarehouseId" IS NOT NULL) OR "DestinationWarehouseId" = "WarehouseId"`)
- Tests: `tests/Application.UnitTests/Common/OrderAccessExtensionsTests.cs` (new), plus additions to `OrderValidatorTests`, `OrderCreateCommandHandlerTests`, `AddOrderItemCommandHandlerTests`, `RemoveOrderItemCommandHandlerTests`, `ChangeOrderStatusCommandHandlerTests`, `tests/Application.IntegrationTests/Queries/GetOrdersQueryHandlerTests.cs` and `Ledger/CompleteOrderTests.cs`. Add a `destination` parameter to `TestData.Order`.

**Interfaces:**
- Produces, in `OrderAccessExtensions`:
  - `bool CanReadOrder(this ICurrentUserAccess, Order order)`: can read the source **or** the destination.
  - `void EnsureCanReadOrder(this ICurrentUserAccess, Order order)`: throws `NotFoundException(order.Uid.ToString(), "Order")`.
  - `void EnsureCanWriteOrder(this ICurrentUserAccess, Order order)`: read check first, then write on the source **and**, for transfers, the destination. A transfer refusal throws `ForbiddenAccessException("You need write access to both warehouses of this transfer.")`. Other orders keep `"You have read-only access to this warehouse."`
  - `IQueryable<Order> WhereReadable(this IQueryable<Order>, ICurrentUserAccess)`: administrators see everything, everyone else sees orders where either warehouse id is readable.
- Produces: `OrderCreateCommand(OrderType type, Guid warehouseUid, Guid? destinationWarehouseUid = null)`.

- [ ] **Step 1: Write the failing tests:**
  - **Validator:**
    - a transfer without a destination → `"A transfer needs a destination warehouse."`
    - destination == source → `"A transfer's destination must be a different warehouse."`
    - Incoming with a destination → `"Only transfers have a destination warehouse."`
  - **Create handler:** a transfer with Write on the source only → Forbidden with the transfer message. An unknown destination → NotFound. With Write on both, the saved order has `DestinationWarehouseId` set.
  - **Add/Remove/ChangeStatus:** a transfer with Read only on the destination → Forbidden.
  - **ChangeStatus unit test** `CompleteTransfer_PostsOutAndInPerLine`: postings `(p1, src, −4, TransferOut, id)` and `(p1, dst, +4, TransferIn, id)`, per line, in that order.
  - **`OrderAccessExtensionsTests`:** `CanReadOrder` with only the destination readable is true. `WhereReadable` keeps such an order.
  - **`GetOrdersQueryHandlerTests`:**
    - Filtering by `WarehouseUid = destination` returns the transfer.
    - A Staff user with Read on the destination only sees it, with `Warehouse.Name` of the source filled in.
    - A user who can read neither doesn't see it.
    - `GetOrderByUid` returns null for that user.
  - **`CompleteOrderTests.CompleteTransfer_MovesStockBetweenWarehouses`:** the source goes 10→6, the destination row is created at 4, there are two movements linked to the order, and an insufficient-source transfer saves nothing.

- [ ] **Step 2: Run the new tests.** Expected: failures.

- [ ] **Step 3: Implement it.**
  - Swap every `_access.EnsureCanWrite(order.WarehouseId, …)` / `CanRead(order.WarehouseId)` in the order handlers for the order extensions.
  - `GetOrdersQueryHandler` uses `WhereReadable`, and its `WarehouseUid` filter matches `Warehouse.Uid` or `DestinationWarehouse.Uid`.
  - Completing a transfer posts TransferOut at the source, then TransferIn at the destination, for each line.
  - Generate the migration `AddOrderDestinationWarehouse`, then run the model check.

- [ ] **Step 4: Run** `dotnet build && dotnet test`. Expected: everything passes, and the model check reports no changes.

- [ ] **Step 5: Commit**: `git commit -m "Add transfer orders between warehouses"`.

---

### Task 7: Item card endpoint

**Files:**
- Create: `src/Application/Common/Interfaces/IStockMovementRepository.cs`, `src/Infrastructure/Data/StockMovementRepository.cs` (register it scoped)
- Create: `src/Application/Stock/Queries/GetMovements/GetStockMovementsQuery.cs`, `GetStockMovementsQueryHandler.cs`, `GetStockMovementsQueryValidator.cs`, `GetStockMovementsResult.cs`, and `src/Application/Common/Models/StockMovementDTO.cs`
- Modify: `src/Web/Controllers/StocksController.cs` (`[HttpGet("movements")]`, which returns `GetStockMovementsResult`)
- Create: `tests/Application.IntegrationTests/Queries/GetStockMovementsQueryHandlerTests.cs`

**Interfaces:**
- Produces:
  - `IStockMovementRepository`: `IQueryable<StockMovement> Query()` (no tracking) and `Task<bool> AnyForProductAsync(int productId, CancellationToken ct = default)`.
  - `GetStockMovementsQuery : IRequest<GetStockMovementsResult>` with `Guid ProductUid`, `Guid? WarehouseUid`, `DateTimeOffset? From`, `DateTimeOffset? To`, `StockMovementType? Type`, `int PageNumber = 1`, `int PageSize = 25`.
  - `GetStockMovementsResult` with `Guid ProductUid`, `string ProductName`, `int OpeningBalance`, `int ClosingBalance`, `List<StockMovementDTO> Movements`, `int PageNumber`, `int PageSize`, `int TotalCount`, `int TotalPages`.
  - `StockMovementDTO` with `Guid Uid`, `DateTimeOffset OccurredAt`, `WarehouseDTO Warehouse` (Uid and Name only), `StockMovementType Type`, `int Quantity`, `int RunningBalance`, `AdjustmentReason? Reason`, `string? Note`, `Guid? OrderUid`, `WarehouseDTO? OtherWarehouse`, `string? User`.
  - The route is `GET /api/stocks/movements?productUid=…&warehouseUid=…&from=…&to=…&type=…&pageNumber=…&pageSize=…`.

- [ ] **Step 1: Write the failing tests.** Seed movements directly with `TestData.Movement` across warehouses Alpha and Beta, at known times. Then:
  - `SingleWarehouse_RunningBalanceEqualsBalanceAfter`
  - `AllWarehouses_RunningBalanceSumsReadableWarehousesInTimeOrder`
  - `DateRange_OpeningIsSumBeforeFrom_ClosingIsSumBeforeTo`
  - `MovementExactlyAtFrom_IsIncluded_ExactlyAtTo_IsExcluded` *(Review Focus 1)*
  - `NoMovements_Returns200ShapeWithEmptyListAndOpeningEqualsClosing` *(Review Focus 2)*
  - `TypeFilter_HidesOtherRowsButRunningBalanceStillCountsThem`
  - `StaffWithoutBeta_AllWarehouses_SeesOnlyAlpha`
  - `UnreadableWarehouse_ThrowsNotFound`
  - `UnknownProduct_ThrowsNotFound`
  - `TransferRows_ShowOtherWarehouse_EvenWhenUnreadable`
  - `User_ShowsAppUserName_FallsBackToEmail_ThenRawCreatedBy`
  - `Paging_25PerPage_RunningBalanceContinuesAcrossPages`
  - **Validator:** `PageSize 101` fails, and `To <= From` fails.

- [ ] **Step 2: Run** `dotnet test tests/Application.IntegrationTests --filter GetStockMovements`. Expected: a compile failure.

- [ ] **Step 3: Implement the handler.**
  - **Scope:** movements of that product, either in the requested warehouse (after `EnsureCanRead`) or, for non-administrators, in `ReadableWarehouseIds()`.
  - **Balances:**
    - `OpeningBalance` = scope sum where `OccurredAt < From` (0 when there's no `From`).
    - `ClosingBalance` = scope sum where `OccurredAt < To` (or the whole scope when there's no `To`).
  - **Rows:** scope filtered by `[From, To)` and `Type`, ordered by `OccurredAt`, then `Id`.
  - **Running balance** is computed in the projection, as a correlated sum over the **unfiltered** scope:

```csharp
RunningBalance = scope.Where(x => x.OccurredAt < m.OccurredAt || (x.OccurredAt == m.OccurredAt && x.Id <= m.Id)).Sum(x => x.Quantity)
```

  - **OtherWarehouse:** `Order.DestinationWarehouse` for TransferOut and `Order.Warehouse` for TransferIn.
  - **Paging:** with `PaginatedList.CreateAsync`.
  - **User names:** after paging, look up `IAppUserRepository.Query()` for the page's distinct `CreatedBy` values (`Auth0UserId`), and show `Name ?? Email ?? CreatedBy`.

- [ ] **Step 4: Run the tests again.** Expected: all pass.

- [ ] **Step 5: Commit**: `git commit -m "Add item card endpoint: stock movements with running balance"`.

---

### Task 8: Real product totals, dropping `StockQuantity`, and the delete rule

**Files:**
- Modify: `src/Domain/Entities/Product.cs` (remove `StockQuantity`), and create migration `DropProductStockQuantity`
- Modify:
  - `src/Application/Common/Models/ProductDTO.cs` (`int? StockQuantity`, with the comment "Total over the caller's readable warehouses; null where not computed")
  - `ProductDTO.Projection` and the nested projections in `StockDTO`, `OrderDTO` and `OrderItemDTO` (`StockQuantity = null`)
- Modify: `Product/Commands/Create/*` and `Product/Commands/Update/*` (remove `StockQuantity` from the commands, constructors and handlers), and `Product/Queries/GetCollection/GetProductsQueryHandler.cs` and `GetSingle/GetProductByUidQueryHandler.cs` (inject `IStockRepository` + `ICurrentUserAccess`)
- Modify: `IStockRepository`/`StockRepository` (add `GetTotalsByProductAsync`, remove `AnyOnHandForProductAsync`)
- Modify: `Product/Commands/Delete/ProductDeleteCommandHandler.cs`, and the `ProductsController.Delete` Swagger description, which becomes `"Delete a product. Refused with 400 if the product appears on an order or has stock history."`
- Delete: `src/Application/Product/ProductService.cs`, `src/Application/Common/Interfaces/IProductService.cs` (both dead)
- Tests: the product unit tests, `TestData.Product` (drop `StockQuantity`), `ProductRepositoryTests`/`StockRepositoryTests` as the build requires, and new cases below

**Interfaces:**
- Consumes: `IStockMovementRepository.AnyForProductAsync` from Task 7.
- Produces: `Task<IReadOnlyDictionary<int, int>> GetTotalsByProductAsync(IReadOnlyCollection<int>? warehouseIds, int? productId = null, CancellationToken ct = default)` on `IStockRepository`. Here `warehouseIds` null means all warehouses.

- [ ] **Step 1: Write the failing tests:**
  - `ProductDeleteCommandHandlerTests.ProductWithStockHistory_ThrowsWithStockHistoryMessage`
  - `ProductOnOrders_KeepsTheExistingOrdersMessage`
  - `NoOrdersNoHistory_Deletes`
  - An integration test `GetProducts_StockQuantityIsTotalOverReadableWarehouses`: Hammer has 4 in Alpha and 6 in Beta. An administrator sees 10, Staff with Alpha only sees 4, and a product with no stock shows 0.
  - Repository test `GetTotalsByProductAsync_FiltersByWarehouseIds`.

- [ ] **Step 2: Run them.** Expected: failures.

- [ ] **Step 3: Implement it.**
  - **Delete order:** keep the order-items check, then `AnyForProductAsync` → `ValidationException(nameof(request.Uid), "This product has stock history and can't be deleted.")`. Remove the on-hand check, which is unreachable now.
  - **Product totals:** the product queries fill `StockQuantity` from `GetTotalsByProductAsync(access.IsAdministrator ? null : access.ReadableWarehouseIds(), …)`, with 0 when a product is missing from the dictionary.
  - Generate the migration and run the model check.

- [ ] **Step 4: Run** `dotnet build && dotnet test`. Expected: everything passes, and `grep -rn "StockQuantity" src --include=*.cs` lists only the DTO property and its assignments.

- [ ] **Step 5: Commit**: `git commit -m "Show real product stock totals; block deleting products with stock history"`.

---

### Task 9: End-to-end check on PostgreSQL

**Files:** none (verification only)

- [ ] **Step 1:** Run `dotnet build && dotnet test` and the model check. Expected: everything passes, and "No changes have been made to the model since the last migration."

- [ ] **Step 2: Repeat Task 2's two database checks** (the pre-ledger seeded database with +3 bumps, and the fresh database with the new seed) against `inventory_management_ledger_check`, now with all three migrations. Expected: every violation is 0. Also check `SELECT count(*) FROM "Orders" WHERE "Type" = 3` → 0, and that the `Products` table no longer has a `StockQuantity` column (`\d "Products"`).

- [ ] **Step 3: Run the API against the scratch database** (`dotnet run --project src/Web`) and confirm it starts and `/health` returns Healthy. Full portal end-to-end checks happen in the portal plan.

- [ ] **Step 4: Drop the scratch database.**
