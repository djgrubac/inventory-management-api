# Server-Paged Products (API) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** `GET /api/products` returns one page of products. It takes search, category and stock-total filters, and works out stock totals only for that page.

**Architecture:** Follows `GetStocksQuery` and `GetUsersQuery`:
- a query class with paging properties, bound `[FromQuery]`
- a FluentValidation validator
- a handler that composes one EF query and pages it with `PaginatedList<T>.CreateAsync`

The stock total is a correlated subquery over `IStockRepository.Query()`, so the filter and the projection share it. Products get an `IProductRepository` with `Query()`, mirroring `IStockRepository`.

**Tech Stack:** .NET 8, EF Core (Postgres; SQLite in integration tests), MediatR, FluentValidation, NUnit + FluentAssertions + Moq.

**Spec:** `docs/superpowers/specs/2026-12-13-server-paged-products-design.md`

## Global Constraints

- **Branch:** `feature/server-paged-products`, cut from `develop`. The spec is already committed on it.
- **Query parameters:** `search`, `categoryUid`, `maxStockQuantity`, `pageNumber` (default 1, at least 1) and `pageSize` (default 10, from 1 to 100).
- **Response:** `{ products, pageNumber, pageSize, totalPages, totalCount }`. `ProductDTO` is unchanged.
- **Search:** case-insensitive, on name or description, trimmed. Use `ToLower().Contains` on both sides, as in `GetUsersQueryHandler`.
- **Order:** by `Name`, then `Id`.
- **`stockQuantity`:** the sum over the warehouses the caller can read (all of them for Administrators). It is 0 when the product has no stock rows.
- **`maxStockQuantity`:** keeps products whose total, worked out the same way, is ≤ the value.
- **Migrations:** none. CI fails on pending model changes, and this plan changes no entity.
- **Commits:** end each message with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.

## Review Focus

1. **A product with no stock rows** must show `stockQuantity` 0 and match `maxStockQuantity=0`. A SQL `SUM` over no rows is NULL. Covered by "Saw" in Task 2's tests.
2. **A product whose `Description` is null** must not break a search, and can still match on name. "Saw" is seeded with a null description in Task 2.
3. **A search with spaces around it** (`" hammer "`) still matches. Covered in Task 2's search test.
4. **A page number past the last page** returns an empty list with the right `totalCount`. The web steps back a page on this after a delete. Covered in Task 2's paging test.
5. **Staff totals and the `maxStockQuantity` filter** count only readable warehouses, so a staff member doesn't see a product as "low" because of stock they can't see. Covered in Task 2's max-stock test.

---

### Task 1: Query contract and validator

**Files:**
- Modify: `src/Application/Product/Queries/GetCollection/GetProductsQuery.cs`
- Create: `src/Application/Product/Queries/GetCollection/GetProductsResult.cs`
- Create: `src/Application/Product/Queries/GetCollection/GetProductsQueryValidator.cs`
- Test: `tests/Application.UnitTests/Product/Queries/GetProductsQueryValidatorTests.cs`

**Interfaces:**
- Produces, all in namespace `Microsoft.Extensions.DependencyInjection.Product.Queries.GetCollection`:
  - `GetProductsQuery : IRequest<GetProductsResult>` with these properties: `int PageNumber = 1`, `int PageSize = 10`, `string? Search`, `Guid? CategoryUid`, `int? MaxStockQuantity`.
  - `GetProductsResult` with `List<ProductDTO> Products = new()`, `int PageNumber`, `int PageSize`, `int TotalPages`, `int TotalCount`.
  - `GetProductsQueryValidator : AbstractValidator<GetProductsQuery>`

- [ ] **Step 1: Write the failing tests** in the style of `tests/Application.UnitTests/Stock/GetStockMovementsQueryValidatorTests.cs`.

```csharp
[Test] public void ValidQuery_HasNoErrors()
// new GetProductsQuery { PageSize = 100, MaxStockQuantity = 0, Search = "x", CategoryUid = Guid.NewGuid() } → ShouldNotHaveAnyValidationErrors()
// new GetProductsQuery().PageNumber.Should().Be(1); new GetProductsQuery().PageSize.Should().Be(10);

[TestCase(0)][TestCase(101)] public void PageSizeOutOfRange_HasError(int pageSize)   // ShouldHaveValidationErrorFor(q => q.PageSize)
[Test] public void PageNumberZero_HasError()                                          // ShouldHaveValidationErrorFor(q => q.PageNumber)
[Test] public void NegativeMaxStockQuantity_HasError()                                // MaxStockQuantity = -1 → error for q => q.MaxStockQuantity
```

- [ ] **Step 2: Run the tests and check they fail**

Run: `dotnet test tests/Application.UnitTests --filter "FullyQualifiedName~GetProductsQueryValidatorTests"`
Expected: compile errors, because `GetProductsQueryValidator`, `PageSize` and the other new members don't exist yet.

- [ ] **Step 3: Implement the query, result and validator** as listed under Interfaces.
  - Validator rules: `PageNumber >= 1`; `PageSize` between 1 and 100 inclusive; `MaxStockQuantity >= 0` when it has a value.
  - Changing the query's return type breaks the handler and its callers until Task 2. Add a temporary `NotImplementedException` body in `GetProductsQueryHandler.Handle` so the solution compiles. Delete `GetProducts_MapsEntitiesToDtos` and `GetProducts_StaffTotalsCountOnlyReadableWarehouses` from `tests/Application.UnitTests/Product/Queries/ProductQueryHandlerTests.cs`; integration tests replace them in Task 2. Leave the `GetProductByUid_*` tests and the shared setup as they are. In `tests/Application.IntegrationTests/Queries/GetProductsQueryHandlerTests.cs`, delete `GetProducts_StockQuantityIsTotalOverReadableWarehouses` and its `GetProducts` helper, so that project still compiles; Task 2 rewrites them.

- [ ] **Step 4: Run the tests and check they pass**

Run: `dotnet test tests/Application.UnitTests --filter "FullyQualifiedName~GetProductsQueryValidatorTests"`
Expected: PASS, 5 tests.

- [ ] **Step 5: Commit**

```bash
git add src/Application/Product/Queries/GetCollection tests/Application.UnitTests/Product/Queries tests/Application.IntegrationTests/Queries/GetProductsQueryHandlerTests.cs
git commit -m "Add paging and filters to the products query contract"
```

### Task 2: Paged handler, repository query and endpoint

**Files:**
- Create: `src/Application/Common/Interfaces/IProductRepository.cs`
- Modify: `src/Infrastructure/Data/ProductRepository.cs`
- Modify: `src/Infrastructure/DependencyInjection.cs`
- Modify: `src/Application/Product/Queries/GetCollection/GetProductsQueryHandler.cs`
- Modify: `src/Web/Controllers/ProductsController.cs`
- Test: `tests/Application.IntegrationTests/Queries/GetProductsQueryHandlerTests.cs` (rewrite the `GetProducts_*` test and its helper; keep `GetProductByUid_StockQuantityIsTotalOverReadableWarehouses`)

**Interfaces:**
- Consumes: Task 1's `GetProductsQuery`, `GetProductsResult` and validator.
- Produces:
  - `IProductRepository : IBaseRepository<Entities.Product>` with `IQueryable<Entities.Product> Query()`, in namespace `Inventory_Management.Application.Common.Interfaces`.
  - `ProductRepository : IProductRepository`. `Query()` returns `_context.Products.AsNoTracking()`.
  - The constructor `GetProductsQueryHandler(IProductRepository productRepository, IStockRepository stockRepository, ICurrentUserAccess access)`.
  - `GET /api/products` → `ActionResult<GetProductsResult>`, taking `[FromQuery] GetProductsQuery query`.

- [ ] **Step 1: Write the failing integration tests.**
  - Seed out of display order, so the sort is proven:
    - `saw = Product(tools, "Saw")` with `Description = null`, then `hammer = Product(tools, "Hammer")`, then `rake = Product(garden, "Rake")` with `Description = "Steel tines"`
    - stocks: hammer@alpha 4, hammer@beta 6, rake@alpha 12
  - Add a helper `Handle(GetProductsQuery query, TestAccess access)`. It builds the handler from `new ProductRepository(context)`, `new StockRepository(context)` and the access, on one `CreateContext()`.

```csharp
[Test] Handle_NoFilters_SortsByNameWithTotalsOverAllWarehouses   // admin: names Hammer, Rake, Saw; StockQuantity 10, 12, 0; TotalCount 3, PageNumber 1, PageSize 10, TotalPages 1
[Test] Handle_Staff_TotalsCountOnlyReadableWarehouses            // Staff(5, (alpha, Read)): Hammer 4, Rake 12, Saw 0 (every product still listed)
[Test] Handle_Search_MatchesNameOrDescriptionIgnoringCase        // " ham " → [Hammer]; "STEEL" → [Rake] (description match); "tines" → [Rake]
[Test] Handle_CategoryFilter_ReturnsOnlyThatCategory             // CategoryUid = garden → [Rake], TotalCount 1
[Test] Handle_MaxStockQuantity_FiltersOnReadableTotals           // admin, Max 5 → [Saw]; Staff(5, (beta, Read)), Max 5 → [Rake, Saw] (Rake is 0 there); admin, Max 0 → [Saw]
[Test] Handle_Paging_ReturnsRequestedPage                        // PageSize 2, PageNumber 2 → [Saw], TotalCount 3, TotalPages 2; PageNumber 3 → [], TotalCount 3
```

- [ ] **Step 2: Run the tests and check they fail**

Run: `dotnet test tests/Application.IntegrationTests --filter "FullyQualifiedName~GetProductsQueryHandlerTests"`
Expected: the new tests fail, either with `NotImplementedException` from Task 1's stub or because `ProductRepository` doesn't implement `IProductRepository`. `GetProductByUid_StockQuantityIsTotalOverReadableWarehouses` still passes.

- [ ] **Step 3: Add `IProductRepository` and `ProductRepository.Query()`.** In DI, register `services.AddScoped<IProductRepository, ProductRepository>()`. Point `IBaseRepository<Entities.Product>` at that same instance with `services.AddScoped<IBaseRepository<Entities.Product>>(sp => sp.GetRequiredService<IProductRepository>())`, so commands keep working.

- [ ] **Step 4: Implement `GetProductsQueryHandler.Handle`.** Compose a single query; the stock total is a correlated subquery that both the filter and the projection use:

```csharp
var stocks = _stockRepository.Query();
if (!_access.IsAdministrator)
{
    var warehouseIds = _access.ReadableWarehouseIds();
    stocks = stocks.Where(s => warehouseIds.Contains(s.WarehouseId));
}

var rows = _productRepository.Query().Select(p => new
{
    Product = p,
    Total = stocks.Where(s => s.ProductId == p.Id).Sum(s => s.Quantity),
});
```

  - Then apply the filters:
    - `Search`, trimmed and lowered: `Product.Name.ToLower().Contains(search)`, or `Product.Description != null && Product.Description.ToLower().Contains(search)`.
    - `CategoryUid`: `Product.Category.Uid == CategoryUid`.
    - `MaxStockQuantity`: `Total <= MaxStockQuantity`.
  - Order by `Product.Name`, then `Product.Id`.
  - Project to `ProductDTO`, with `CategoryUid = r.Product.Category.Uid` and `StockQuantity = r.Total`.
  - Page it with `PaginatedList<ProductDTO>.CreateAsync` and fill in `GetProductsResult` as `GetStocksQueryHandler` does.

- [ ] **Step 5: Change `ProductsController.GetProducts`** to `public async Task<ActionResult<GetProductsResult>> GetProducts([FromQuery] GetProductsQuery query)` returning `Ok(await _mediator.Send(query))`.
  - Swagger summary: `"Get products"`. Description: `"A page of products, filtered by search, category and stock total."`
  - Add `[ProducesResponseType(StatusCodes.Status400BadRequest)]`.

- [ ] **Step 6: Run the whole suite**

Run: `dotnet test`
Expected: PASS. Build has no warnings (CI treats them as errors: `dotnet build -c Release` → 0 warnings).

- [ ] **Step 7: Commit**

```bash
git add src tests
git commit -m "Page and filter products on the server"
```
