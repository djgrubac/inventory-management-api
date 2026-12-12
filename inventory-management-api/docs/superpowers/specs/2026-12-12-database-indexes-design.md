# Database indexes for lookups and list queries (#33)

## Why

Postgres only had foreign-key indexes plus three unique ones (`Roles.Name`, `Users.Auth0UserId`, `UserWarehousePermissions(UserId, WarehouseId)`). Every lookup by `Uid` and every sorted list page read the whole table. The goal is for lookups and list pages to read from indexes as data grows, measured on the `large` seed, with no change in API behavior.

The issue was written before the stock ledger and transfers (#36). Three things follow from that:

- **The orders warehouse filter couldn't use an index.** It matched `o.Warehouse.Uid == x || o.DestinationWarehouse.Uid == x`, an OR across two joined tables, so Postgres read every order regardless of indexes.
- **The ledger also retries on a clash with the new unique Stocks index,** not only on the movement-sequence index. Today EF inserts movements before stock rows, so two first-ever postings for the same pair clash on the sequence index first and already retry. The extra check is a guard in case that insert order changes, or another writer (such as the seed script) creates a stock row mid-commit.
- **Small tables can't show index scans.** Users, Warehouses, Categories and Roles are tiny, and Postgres reads small tables in full anyway, so the `EXPLAIN` check only covers the big tables.

## Approaches for the orders warehouse filter

1. **Indexes only.** Rejected: the OR across two joins still forces a full scan.
2. **Look the warehouse up by Uid, then filter on `WarehouseId = id OR DestinationWarehouseId = id`.** **Picked.** Postgres can combine the two FK indexes (BitmapOr) or walk the sort index newest-first.
3. **Two sorted reads**, a UNION of "own orders" and "transfers in". Only worth it if approach 2 is slow on the large seed.

## Indexes

| Table | Index | Serves |
|---|---|---|
| every `BaseEntity` | unique `Uid` | `GetByUidAsync`; joins on `Warehouse.Uid` / `Product.Uid` / `Category.Uid` |
| Stocks | unique `(WarehouseId, ProductId)`, replacing `IX_Stocks_WarehouseId` | `StockLedger`, `StockRepository.GetAsync`, stocks by warehouse; one row per pair |
| Orders | `(Created DESC, Id DESC)` | orders list sort, unfiltered and filtered |
| Users | `(Created DESC, Id DESC)` | users list sort |

## Calls made (the builder's, open to correction)

- **Orders gets `(Created DESC, Id DESC)` rather than `(WarehouseId, Created DESC, Id DESC)`.** Nothing filters on `WarehouseId` alone: both the warehouse filter and staff access also match `DestinationWarehouseId`. The FK indexes on both columns stay, for the OR.
- **`Uid` is unique on every `BaseEntity`,** including StockMovements and OrderItems, so the rule has no exceptions.
- **No `pg_trgm` index for user search yet.**
- **Duplicate guard:** the migration refuses to run if duplicate Stocks rows exist, using the same check as `AddStockLedger`.

## Not in scope

- An index for the item card filtered by warehouse, `(ProductId, WarehouseId, OccurredAt)`.
- The `COUNT(*)` cost of the unfiltered orders list.
- The unpaged `GET /api/orders/warehouse/{warehouseUid}`. Its cost is loading every order with its lines, which indexes don't change, and nothing calls it, so #37 removes it instead.
