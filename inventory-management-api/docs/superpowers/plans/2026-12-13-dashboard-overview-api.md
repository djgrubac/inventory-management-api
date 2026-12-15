# Dashboard Overview (API) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Give the web dashboard per-warehouse stock totals and a newest-first movement feed across all products, without adding a controller.

**Architecture:** One new MediatR query (`GetStockSummaryQuery`) behind a new `GET /api/stocks/summary` action on the existing `StocksController`. The existing `GetStockMovementsQuery` gains an optional product and a sort order; with a product it behaves exactly as today (item card).

**Tech Stack:** .NET, MediatR, EF Core (Npgsql in prod, SQLite in integration tests), FluentValidation, NUnit + FluentAssertions 6.12 + Moq.

**Spec:** `docs/superpowers/specs/2026-12-13-dashboard-overview-design.md`. The web half is `inventory-management-web/docs/superpowers/plans/2026-12-13-dashboard-overview-portal.md` and lands after this.

## Global Constraints

- **Branch:** `feature/dashboard-overview`, cut from `develop` (already created; the spec is its first commit).
- **No new controllers.** New action goes on `src/Web/Controllers/StocksController.cs`.
- **Namespaces** follow the existing Stock queries: `Microsoft.Extensions.DependencyInjection.WarehouseStock.Queries.<Folder>`.
- **Access:** Administrators see everything; others only `_access.ReadableWarehouseIds()` (see `GetStocksQueryHandler`).
- **Value** = Σ `Stock.Quantity × (Product.Price ?? 0)` — current sale price; no cost field exists.
- **Page size** for movements stays 1–100, default 25.
- **Run tests:** `dotnet test tests/Application.IntegrationTests` and `dotnet test tests/Application.UnitTests`.
- **Migration:** `dotnet tool restore && dotnet ef migrations add <Name> --project src/Infrastructure --startup-project src/Web`.
- **Commits:** end each message with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.

## Review Focus

1. **Decimal sums on SQLite.** `Sum` over `decimal` must translate on both SQLite (tests) and Npgsql. If SQLite refuses, fix the query, not the test (Task 1's value test pins it).
2. **Products without a price** count as 0 value, not an exception or a dropped row (Task 1: `NullPrice_CountsAsZeroValue`).
3. **A warehouse with no stock rows** still appears, with 0 / 0 (Task 1's first test).
4. **The item card must not change.** Every existing `GetStockMovementsQueryHandlerTests` expectation keeps its values; only `(int?)` casts may be added where nullable types force it (Task 2).
5. **No per-row running-balance subquery without a product.** The cross-product feed must not emit the correlated `SUM` (Task 2 projects `RunningBalance = null` in a separate projection).

---

### Task 1: `GET /api/stocks/summary`

**Files:**
- Create: `src/Application/Common/Models/WarehouseStockSummaryDTO.cs`
- Create: `src/Application/Stock/Queries/GetSummary/GetStockSummaryQuery.cs`
- Create: `src/Application/Stock/Queries/GetSummary/GetStockSummaryQueryHandler.cs`
- Modify: `src/Web/Controllers/StocksController.cs`
- Test: `tests/Application.IntegrationTests/Queries/GetStockSummaryQueryHandlerTests.cs`

**Interfaces:**
- Produces:
  - `public class WarehouseStockSummaryDTO { required WarehouseDTO Warehouse; required int Quantity; required decimal Value; }` — `Warehouse` carries `Uid` and `Name` only.
  - `public class GetStockSummaryQuery : IRequest<List<WarehouseStockSummaryDTO>> { public Guid? WarehouseUid { get; set; } }`
  - `GetStockSummaryQueryHandler(IBaseRepository<Entities.Warehouse> warehouseRepository, IStockRepository stockRepository, ICurrentUserAccess access)`
  - `GET /api/stocks/summary?warehouseUid=` → `200 List<WarehouseStockSummaryDTO>` (JSON: `[{ warehouse: { uid, name }, quantity, value }]`)

- [ ] **Step 1: Write the failing tests**

Seed (own `[SetUp]`): products Hammer 10m, Saw 25m, Rake 15m, NoPrice (`Price = null`); warehouses Alpha, Beta, Gamma (no stock). Stocks: Alpha Hammer 1, Alpha Saw 3, Alpha Rake 2; Beta Hammer 4, Beta Rake 6. Helper `Rows(result) => result.Select(r => (r.Warehouse.Name, r.Quantity, r.Value))`.

```csharp
[Test] public async Task NoFilter_OneRowPerReadableWarehouse_OrderedByName()
    => Rows(await Handle(new GetStockSummaryQuery())).Should().Equal(
        ("Alpha", 6, 115m), ("Beta", 10, 130m), ("Gamma", 0, 0m));

[Test] public async Task WarehouseFilter_ReturnsOnlyThatWarehouse()
    => Rows(await Handle(new GetStockSummaryQuery { WarehouseUid = _beta.Uid })).Should().Equal(("Beta", 10, 130m));

[Test] public async Task StaffSeesOnlyReadableWarehouses()
    // TestAccess.Staff(5, (_beta.Id, WarehousePermission.Read)) -> [("Beta", 10, 130m)]

[Test] public async Task UnreadableOrUnknownWarehouse_ReturnsEmpty()
    // staff with Alpha read + WarehouseUid = _beta.Uid -> empty; admin + Guid.NewGuid() -> empty

[Test] public async Task NullPrice_CountsAsZeroValue()
    // add Stock(NoPrice, Gamma, 7) -> Gamma row is ("Gamma", 7, 0m)

[Test] public async Task ProjectsWarehouseUid()
    // Alpha row: Warehouse.Uid == _alpha.Uid
```

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test tests/Application.IntegrationTests --filter GetStockSummaryQueryHandlerTests`
Expected: build fails — `GetStockSummaryQuery` not defined.

- [ ] **Step 3: Implement the DTO, query and handler**

Readable warehouses come from `GetAllAsync()` filtered by `_access.CanRead(w.Id)` (as `GetWarehousesQueryHandler` does; the list is small), then by `WarehouseUid` if given. Totals come from one SQL query: `_stockRepository.Query().Where(s => ids.Contains(s.WarehouseId)).GroupBy(s => s.WarehouseId).Select(g => new { g.Key, Quantity = g.Sum(s => s.Quantity), Value = g.Sum(s => s.Quantity * (s.Product.Price ?? 0m)) })`. Join in memory; missing warehouses get 0 / 0; order by `Name`.

- [ ] **Step 4: Add the controller action**

`[HttpGet("summary")]` on `StocksController`, `ActionResult<List<WarehouseStockSummaryDTO>>`, with a `SwaggerOperation` summary "Stock quantity and value per warehouse" and a description saying value uses the current product price.

- [ ] **Step 5: Run to verify they pass**

Run: `dotnet test tests/Application.IntegrationTests --filter GetStockSummaryQueryHandlerTests`
Expected: 6 passed.

- [ ] **Step 6: Commit**

```bash
git add src/Application/Common/Models/WarehouseStockSummaryDTO.cs src/Application/Stock/Queries/GetSummary src/Web/Controllers/StocksController.cs tests/Application.IntegrationTests/Queries/GetStockSummaryQueryHandlerTests.cs
git commit -m "Add stock quantity and value per warehouse"
```

---

### Task 2: Movements across all products, newest first

**Files:**
- Create: `src/Application/Stock/Queries/GetMovements/StockMovementSort.cs`
- Modify: `src/Application/Stock/Queries/GetMovements/GetStockMovementsQuery.cs`, `GetStockMovementsQueryValidator.cs`, `GetStockMovementsQueryHandler.cs`, `GetStockMovementsResult.cs`
- Modify: `src/Application/Common/Models/StockMovementDTO.cs`
- Modify: `src/Web/Controllers/StocksController.cs` (SwaggerOperation text only)
- Test: `tests/Application.UnitTests/Stock/GetStockMovementsQueryValidatorTests.cs`, `tests/Application.IntegrationTests/Queries/GetStockMovementsQueryHandlerTests.cs`

**Interfaces:**
- Produces:
  - `public enum StockMovementSort { Oldest = 1, Newest = 2 }` (binds from `?sort=newest`, case-insensitive)
  - `GetStockMovementsQuery`: `Guid? ProductUid`; `StockMovementSort Sort { get; set; } = StockMovementSort.Oldest`
  - `GetStockMovementsResult`: `Guid? ProductUid`, `string? ProductName`, `int? OpeningBalance`, `int? ClosingBalance` (all null without a product)
  - `StockMovementDTO`: `int? RunningBalance` (null without a product); new `required ProductDTO Product` with `Uid` and `Name` only
  - JSON row gains `product: { uid, name }`

- [ ] **Step 1: Write the failing tests**

Validator (`GetStockMovementsQueryValidatorTests`): replace `EmptyProductUid_HasError` with

```csharp
[Test] public void NoProductUid_IsValid()
    => new GetStockMovementsQueryValidator().TestValidate(new GetStockMovementsQuery()).ShouldNotHaveAnyValidationErrors();

[Test] public void UnknownSort_HasError()
    => new GetStockMovementsQueryValidator().TestValidate(new GetStockMovementsQuery { Sort = (StockMovementSort)9 })
        .ShouldHaveValidationErrorFor(q => q.Sort);
```

Handler (`GetStockMovementsQueryHandlerTests`): new tests add a second product, Saw, with one movement `Movement(_saw, _beta, 1, 3, Receipt, 3, At(6))`.

```csharp
[Test] public async Task WithoutProduct_ReturnsEveryProduct_NewestFirst_WithNullBalances()
{
    // seed Saw as above; query { Sort = Newest }
    result.Movements.Select(m => (m.Product.Name, m.OccurredAt)).Should().Equal(
        ("Saw", At(6)), ("Hammer", At(5)), ("Hammer", At(4)), ("Hammer", At(3)), ("Hammer", At(2)), ("Hammer", At(1)));
    result.Movements.Should().OnlyContain(m => m.RunningBalance == null);
    (result.ProductUid, result.ProductName, result.OpeningBalance, result.ClosingBalance).Should().Be(((Guid?)null, (string?)null, (int?)null, (int?)null));
    result.TotalCount.Should().Be(6);
}

[Test] public async Task WithoutProduct_WarehouseFilter_ReturnsOnlyThatWarehouse()
    // { WarehouseUid = _alpha.Uid, Sort = Newest } -> all rows Alpha, OccurredAt At(5), At(3), At(1)

[Test] public async Task WithoutProduct_StaffSeesOnlyReadableWarehouses()
    // Staff(5, (_alpha.Id, Read)), no filter -> no "Beta" rows, TotalCount 3

[Test] public async Task WithoutProduct_PageSizeLimitsRows()
    // { Sort = Newest, PageSize = 2 } -> 2 rows (At(6), At(5)), TotalCount 6

[Test] public async Task WithProduct_Newest_KeepsRunningBalances()
    // { ProductUid = _hammer.Uid, Sort = Newest } ->
    // (OccurredAt, RunningBalance): (At(5),10),(At(4),11),(At(3),13),(At(2),17),(At(1),10); balances (0,10)

[Test] public async Task Rows_CarryTheirProduct()
    // { ProductUid = _hammer.Uid } -> every row Product.Uid == _hammer.Uid and Product.Name == "Hammer"
```

- [ ] **Step 2: Run to verify they fail**

Run: `dotnet test tests/Application.UnitTests --filter GetStockMovementsQueryValidatorTests` and `dotnet test tests/Application.IntegrationTests --filter GetStockMovementsQueryHandlerTests`
Expected: build fails — `StockMovementSort` and `Product` not defined.

- [ ] **Step 3: Implement**

- Validator: drop the `ProductUid` rule; add `RuleFor(x => x.Sort).IsInEnum()`.
- Handler: look up the product only when `ProductUid` is set (unknown product still → `NotFoundException`). Without a product the scope is every movement, narrowed by the same warehouse/access branch as today. Balances are computed only with a product. Order by `(OccurredAt, Id)` ascending or descending per `Sort`. Use **two projections**: with a product, today's (plus `Product`); without, the same fields with `RunningBalance = null` and no subquery. `NameUsersAsync` runs for both.
- Existing assertions that compare balance tuples to int literals may need `(int?)` casts to compile or match under FluentAssertions; change no expected values.
- Controller: update the `SwaggerOperation` description to mention the optional product, `sort`, and that balances are null without a product.

- [ ] **Step 4: Run to verify they pass**

Run both commands from Step 2.
Expected: all pass, including every pre-existing movements test.

- [ ] **Step 5: Commit**

```bash
git add src/Application/Stock/Queries/GetMovements src/Application/Common/Models/StockMovementDTO.cs src/Web/Controllers/StocksController.cs tests/Application.UnitTests/Stock/GetStockMovementsQueryValidatorTests.cs tests/Application.IntegrationTests/Queries/GetStockMovementsQueryHandlerTests.cs
git commit -m "List stock movements across products, newest first"
```

---

### Task 3: Index for the newest-first feed

**Files:**
- Modify: `src/Infrastructure/Data/ApplicationDbContext.cs` (the `StockMovement` entity block)
- Create: migration `AddStockMovementOccurredAtIndex` under `src/Infrastructure/Migrations/`

**Interfaces:**
- Consumes: the newest-first, cross-product query from Task 2.

- [ ] **Step 1: Add the index**

`entity.HasIndex(m => new { m.OccurredAt, m.Id }).IsDescending();` with the comment `// The dashboard reads the newest movements across every product (GetStockMovementsQueryHandler).` — mirrors the orders index.

- [ ] **Step 2: Add the migration**

Run: `dotnet tool restore && dotnet ef migrations add AddStockMovementOccurredAtIndex --project src/Infrastructure --startup-project src/Web`
Expected: a migration whose `Up` creates `IX_StockMovements_OccurredAt_Id` descending and `Down` drops it; nothing else.

- [ ] **Step 3: Run all tests**

Run: `dotnet build && dotnet test`
Expected: build succeeds, all tests pass.

- [ ] **Step 4: Commit**

```bash
git add src/Infrastructure/Data/ApplicationDbContext.cs src/Infrastructure/Migrations
git commit -m "Index stock movements by time for the dashboard feed"
```
