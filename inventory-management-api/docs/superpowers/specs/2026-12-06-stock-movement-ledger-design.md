# Stock movement ledger (#21): design

Issue: https://github.com/djgrubac/inventory-management-api/issues/21
Repos: `inventory-management-api` (.NET) and `inventory-management-web` (React). There is one PR per repo, and the API PR lands first.

## Context and why

Today each product in each warehouse has one `Stocks` row, and that row is **overwritten in place**. It happens in two places:
- `ChangeOrderStatusCommandHandler.ApplyStockChanges` (`src/Application/Order/Commands/ChangeStatus/`) runs when an order is completed. Incoming orders add stock and outgoing orders subtract it.
- `AdjustStockCommandHandler` (`src/Application/Stock/Commands/`) sets an absolute `NewQuantity`, with no reason recorded.

Nothing records who changed stock, why, or what the quantity was before. Completing an order isn't atomic either: `StockRepository.UpdateAsync` calls `SaveChanges` once per line, so a failure partway through leaves some lines applied.

Issues #22 (reports), #23 (min/max), #24 (low-stock job) and #26 (document chain) all need stock history they can trust. The outcome we want:
- Every stock change becomes a permanent movement row.
- `Stocks` stays as the current balance and always equals the sum of its movements.
- Users can open an **item card** (an item's full history with a running balance).
- Stock can be **transferred** between warehouses.

## Goals
1. Every stock change writes one or more movement rows and updates `Stocks` in **the same database transaction**.
2. Movement types: **Opening balance, Receipt, Dispatch, Transfer out, Transfer in, Adjustment**.
3. Movements can't be edited or deleted. A mistake is fixed with a new adjustment.
4. Adjust: the user enters the **counted total** and picks a **required reason**, with an optional note. The ledger stores the difference.
5. **Transfer is a third order type** next to Incoming and Outgoing. It has a destination warehouse and several lines, and it follows Pending → Completed / Cancelled. Completing it writes the out and in movements for every line in one save.
6. Item card: an API endpoint and a portal page, filterable by warehouse and date range, with a running balance.
7. Existing data: history is **rebuilt from completed orders**, plus one opening-balance row per stock.
8. Products show the **real total stock** (worked out from `Stocks`). `Product.StockQuantity` is removed from the product forms.

## Non-goals
- "In transit" transfers (one person dispatches, someone else receives later) and transfer approvals (#25). The order type is a natural home for both later.
- Notes on orders. Orders have no note field today, and transfers don't add one.
- The document chain (#26), reports and exports (#22), min/max (#23) and the low-stock job (#24).
- Stock value or prices on movements.
- Reversing or reopening a completed order. Completed and cancelled orders stay final.
- Backdating a movement. Live movements are always stamped "now".
- Archiving products. A product with history simply can't be deleted.

## Anti-goals: failures even if everything else works
- `Stocks.Quantity` ≠ the sum of that stock's movements, for any product and warehouse.
- Any code path that changes `Stocks` without writing a movement.
- A partial save, such as half an order applied or one side of a transfer written.
- Two concurrent changes both passing the "enough stock?" check and driving stock negative.
- The item card revealing movements from warehouses the user can't read.

## Constraints
- **API:** .NET Clean Architecture template.
  - MediatR handlers sit in `src/Application/<Area>/Commands|Queries`.
  - Repositories call `SaveChanges` on every call.
  - The database is PostgreSQL (strings are `citext`).
  - Audit fields come from `AuditableEntityInterceptor`: `CreatedBy` is the Auth0 `sub`.
- **Permissions:** `ICurrentUserAccess` with `EnsureCanRead` / `EnsureCanWrite` / `ReadableWarehouseIds` (`src/Application/Common/Security/CurrentUserAccessExtensions.cs`). Administrators can access every warehouse. A warehouse you can't read behaves as if it doesn't exist (404).
- **Tests:**
  - Unit tests use NUnit and Moq (`tests/Application.UnitTests`).
  - Integration tests run on in-memory SQLite with `EnsureCreated` (`tests/Application.IntegrationTests/Testing/IntegrationTestBase.cs`), so **migration SQL is not exercised by tests**.
- **Portal:**
  - React 19 + MUI 9, with hand-written `fetch` calls collected in `src/context/InventoryDataContext.tsx` and types in `src/types/*.ts`.
  - No `@mui/x` (so no date pickers or DataGrid), and no test runner (CI runs lint and build only).
  - Permissions come from `src/context/CurrentUserContext.tsx` (`canWrite(warehouseUid)`).
- **Environment:** local only, with no production data. The migration can rebuild history freely.

## Approaches (decided: A)
- **A. One stock ledger service, which every stock change goes through (chosen).**
  - An `IStockLedger` (Application interface, Infrastructure implementation) checks availability, writes movement rows (each carrying the balance after it) and updates `Stocks`, all in one transaction.
  - Order completion (incoming, outgoing and transfer) and Adjust call it, and nothing else writes `Stocks`.
  - Picked because it's a single, explicit path that's easy to test, and it fixes the line-by-line saving.
- **B. Domain events.** Rejected: the reason, source order and transfer link would have to travel on events, and a new code path could forget to raise one, silently breaking the ledger. The event plumbing exists but nothing uses it.
- **C. Ledger only, with no stored balance.** Rejected: every stock list, the min/max check and the low-stock job would sum movements on each read (the large seed has about 1.3M order lines).

## Decided behaviour

### The movement record
Each movement holds:
- product
- warehouse
- **signed quantity** (never 0)
- type
- **balance after** (that product's balance in that warehouse after this movement)
- **occurred at** (timestamp)
- **user** (Auth0 `sub`, the same as other audit fields; the item card shows `AppUser.Name`, falling back to the email)

Optional parts:
- **reason:** adjustments only
- **note:** adjustments only
- **order link:** Receipt, Dispatch, Transfer out and Transfer in. Both rows of a transfer link to the transfer order, and the order's source and destination give each row its "other warehouse".

### When movements are written
- **Order completed:** one movement per order line, linked to the order.
  - Incoming → Receipt (+). Outgoing → Dispatch (−). Transfer → Transfer out (−) at the source **and** Transfer in (+) at the destination, for every line.
  - The existing rules stay: an empty order can't be completed, and outgoing and transfer orders check **every** line's availability at the source before changing anything.
  - The destination `Stocks` row is created if it's missing.
  - Stock changes, movements and the status change commit together or not at all.
  - Cancelling a pending order (any type) writes nothing.
- **Adjust:**
  - Input: warehouse, product, **counted total ≥ 0**, **reason** (Stock count, Damaged, Lost, Found, Other), optional note.
  - The difference is counted total − current balance (current balance is 0 if no `Stocks` row exists yet, which is still allowed, as today).
  - A difference of 0 is refused: "Quantity unchanged".
  - *Proposal: the note is required when the reason is Other.*
- **Transfer orders** (`OrderType.Transfer = 3`):
  - **Warehouses:** the order's existing warehouse is the **source**. A new, nullable **destination warehouse** is required for transfers, must differ from the source, and must be empty for incoming and outgoing orders.
  - **Lines:** add and remove items exactly as for other orders (pending only). *Proposal:* lines keep storing the product price as today, so the model doesn't change, but the portal hides prices and the total for transfers.
  - **Write access:** *Proposal:* any change to a transfer order (create, add or remove an item, complete, cancel) needs **Write on both** warehouses. One person completes the move, so they must be allowed to change both.
  - **Read access:** a transfer order can be seen by anyone who can read **either** warehouse. It appears in both warehouses' order lists, and for someone who can read only one side it still shows the other warehouse's name.
  - **Code affected:**
    - The order commands and queries under `src/Application/Order/` (create, add item, remove item, change status, get by uid, get items, get list, get by warehouse) currently check only `order.WarehouseId`. They need the both / either rules for transfers.
    - The order create command takes an optional destination warehouse.
    - `OrderDTO` exposes the destination warehouse.
- **Concurrency:** two simultaneous changes to the same stock must not both pass the availability check.
  - *Proposal:* each product-and-warehouse's movements carry a **sequence number** (1, 2, 3…), with a unique index on (product, warehouse, sequence). Two concurrent changes collide on the same number: one commits, and the other fails and is retried once (then returns a 409 if it still clashes).
  - The sequence number also fixes the movement order for balance-after, and keeps the door open to event sourcing later (see Parking lot).
- **Nothing else writes `Stocks`.**
  - `StockService` and `OrderService` (`src/Application/Stock/StockService.cs`, `src/Application/Order/OrderService.cs`) duplicate the stock-writing logic and **aren't registered in DI**, so delete them.
  - `ProductService` writes `StockQuantity` and is also unregistered, so delete it too.
  - `IStockRepository` keeps only read methods.

### Deleting a product with history (decided)
- **The rule:** a product that has any movement can't be deleted.
- **Why:** this matches the existing rule for products on orders. The movements table's product and warehouse foreign keys are **Restrict**, so history can never be removed along with a product.
- **Refused up front:** `ProductDeleteCommandHandler` checks before attempting the delete and refuses with a 400: "This product has stock history and can't be deleted." That way a database error never surfaces as a 500. The `ProductsController.Delete` Swagger description is updated to say so.
- **Portal:** the existing delete-error handling shows that message.
- **The `Stocks` → `Products` cascade:** after the migration, every stock row with a non-zero quantity has movements. So in practice a product with stock rows can't be deleted any more, but the cascade stays harmless.
- **Archiving products is a non-goal** for now.

### Item card (reading)
- **Endpoint:** a paged list of movements for **one product**, with optional filters for warehouse, date from/to and movement type.
- **Who sees what:**
  - The caller needs Read on the selected warehouse.
  - With "all warehouses", only readable warehouses' rows are included (admins see everything).
  - An unknown or unreadable warehouse returns 404, following the existing rule.
- **Order:** chronological, oldest first.
  - The response includes the **balance at the start of the range** and the **balance at the end of the range**, and each row carries its running balance.
  - With one warehouse, the running balance is the row's balance after.
  - With all warehouses, it's the balance at the start (summed over readable warehouses) plus a running sum within the range.
  - *Proposal: the portal defaults the range to the last 30 days.*
- **Each row shows:**
  - date and time
  - warehouse (when viewing all)
  - type
  - ± quantity
  - running balance
  - reason and note
  - source: a link to the order. For a transfer it also shows "→ / ← <other warehouse>", and that name is shown even if the user can't read the other warehouse.
  - user

### Portal (`inventory-management-web`)
- **New item card page.** Filters live in the URL, like `pages/Orders.tsx` does:
  - a warehouse select (readable warehouses + "All")
  - date from/to using plain `TextField type="date"` (*proposal: no new dependency*)
  - a type filter
  - paging through `usePagination` / `TablePaginationBar`

  The header shows the balance at the start and end of the range, and order links go to `/orders/:uid`.
- **Ways in:**
  - a Stock page row opens the card filtered to that warehouse
  - a Products page row opens it for all warehouses
- **Adjust dialog** (`components/organisms/StockAdjustDialog.tsx`):
  - fields: counted total, reason select, and a note
  - it shows the current quantity and the resulting difference live ("−3")
- **Transfer orders**, using the existing order screens:
  - **Types and labels:** `types/order.ts` gets `Transfer = 3`, and `lib/orderLabels.ts` gets its label and colour. This also covers the Dashboard's recent orders.
  - **`NewOrderDialog`:** choosing Transfer shows a **destination** select, listing writable warehouses other than the source.
  - **`pages/Orders.tsx`:** a **Transfer** tab next to All / Incoming / Outgoing. The selected warehouse's list includes transfers where it is either the source or the destination, with a From → To column or hint.
  - **`pages/OrderDetail.tsx`:** shows "From A → To B" and hides prices and the total for transfers. Edit, Complete and Cancel are shown only when the user can write to both warehouses.
- **Products:** the stock quantity input is removed from `ProductFormDialog`, and the list shows the total from the API.

### Product total
- **Computed:** `ProductDTO.StockQuantity` becomes the sum of `Stocks.Quantity`. *Proposal: only warehouses the caller can read count, so the total doesn't reveal stock the user can't see.*
- **Removed from commands:** `StockQuantity` comes out of the product create and update commands.
- **Column dropped:** the `Products.StockQuantity` column is removed in the migration (*proposal*).

### Migration and rebuilding history (PostgreSQL)
- **New table:** a movements table, with indexes that serve the item card: (product, warehouse, occurred at) and (warehouse, occurred at), plus the order link.
- **Orders:** a new nullable `DestinationWarehouseId` (foreign key Restrict, indexed). Order list queries filter on either warehouse.
- **Rebuild, done in the migration with SQL:**
  1. Write one Receipt or Dispatch per line of each **Completed** order. It's dated at the order's `LastModified` (completed orders are final, so that's when they were completed), and its user is the order's `LastModifiedBy`.
  2. Per `Stocks` row, opening balance = `Stocks.Quantity` − the sum of the movements just rebuilt. If it isn't 0, write one Opening balance row dated just before that stock's first movement, or at the stock's `Created` if it has none.
  3. Fill in balance-after for each product and warehouse in time order.
- **Known limitation, accepted:** history before the ledger existed can't be exact, because past adjustments were never recorded. The opening balance soaks up the difference, so it can be negative and rebuilt history can briefly dip below zero. After the migration, the rule that stock never goes negative applies.
- **Hard requirement after migration:** for every `Stocks` row, the sum of its movements equals `Quantity`, and the last balance-after equals `Quantity`.
- **Seed scripts:**
  - `scripts/seed-dummy-data.sql` writes `Orders` and `Stocks` directly. It must also write movements, so a fresh database seeded after the migration isn't missing history.
  - `scripts/verify-seed-data.sql` gains the ledger checks: sum = `Quantity`, the balance-after chain is unbroken, and nothing has a 0 quantity.

## Left to the builder
- Entity, column and enum names, and how enums are stored (follow `WarehousePermission`'s string conversion)
- how `IStockLedger` is shaped internally
- the transaction mechanism (explicit transaction vs. a single `SaveChanges`)
- the retry details for a sequence-number collision
- route names and DTO shapes (reuse `PaginatedList`)
- the SQL for running balances across all warehouses
- exact indexes
- how portal components are split (follow the `atoms/molecules/organisms` layout)
- how the Swagger/OpenAPI spec (`src/Web/wwwroot/api/specification.json`) gets regenerated

## Verification
- **Unit tests:**
  - Adjust: the difference is calculated correctly, an unchanged total is refused, the reason is required, the note is required for Other, and a negative total is refused.
  - Transfer orders:
    - Creating one is refused without a destination, with the same warehouse as source and destination, or with a destination on a non-transfer order.
    - Creating, editing, completing and cancelling all need Write on both warehouses.
    - Completing writes an out and an in row per line, and is all or nothing on insufficient stock at the source.
  - Completion: there's one movement per line, and it's all or nothing on insufficient stock.
  - Product delete: refused with the "stock history" message when the product has any movement.
- **Integration tests (SQLite):**
  - The ledger keeps `Stocks` equal to the sum of movements across incoming, outgoing and transfer completion, and adjustments.
  - Order lists and order detail: a transfer is visible from either warehouse, and hidden from users who can read neither.
  - Item card: the running balance, the balance at the start of a date range, the all-warehouses sum, and permission filtering (hidden warehouses, 404s).
- **Local Postgres:**
  - Run the migration on an already-seeded database, then `verify-seed-data.sql`.
  - Drop the database, migrate, seed and verify again.
- **End to end** (API + portal running locally), as Staff with Write on two warehouses:
  - complete an incoming and an outgoing order
  - adjust with a reason
  - create a transfer order with two products, then complete it
  - open the item card from the Stock and Products pages, and check the balances and links
  - repeat as a user with Read only on one warehouse: they can see the transfer, the Adjust and order edit buttons are hidden, and the API refuses those actions

## Parking lot
- **Event sourcing** was raised on 2026-12-06 and parked by the user, to be discussed later.
- **Current view:** event sourcing would be over-engineering for now. The ledger already records stock changes as permanent business facts.
- **If stock moves to event sourcing later:** each product-and-warehouse's numbered movements become one event stream, and `Stocks` becomes a table built from it.

- **Stock events** (for example `StockMovementRecorded`) were decided on 2026-12-06: **not in #21**.
  - Add them when the first listener arrives, likely immediate low-stock alerts in #23/#24. Since the ledger service is the only place stock changes, that's a change in one place.
  - When they're added, they must be published **after the save commits**. Today `DispatchDomainEventsInterceptor` publishes in `SavingChanges`, before the commit, so it would need changing.

## Next steps once this is approved
1. Save this as `docs/superpowers/specs/2026-12-06-stock-movement-ledger-design.md` in the API repo.
2. Write the step-by-step implementation plan (API first, then portal).
