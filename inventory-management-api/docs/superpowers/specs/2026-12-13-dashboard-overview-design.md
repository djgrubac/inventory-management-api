# Dashboard home page overview, first slice (web#3)

## Why

djgrubac/inventory-management-web#3 asks for a home page that shows what matters at a glance:

- items below minimum (needs min/max levels)
- open orders grouped as incoming / outgoing
- latest documents and stock movements
- stock value and quantity per warehouse
- a warehouse filter
- every widget links to the full list behind it

The issue says to build incrementally: widgets for data that exists first, the rest as their features land.

Today the web Dashboard shows four counts and the five newest orders, built from `pageSize=1` requests whose `totalCount` is the count. There is no warehouse filter and the cards don't link anywhere.

What the current API can and cannot answer:

| Widget | Status | Source |
|---|---|---|
| Items below minimum | Blocked by api#23 (min/max) | Placeholder stays: `GET /api/products?maxStockQuantity=10&pageSize=1` |
| Open orders in / out / transfer | Exists | `GET /api/orders?type=&status=Pending&warehouseUid=&pageSize=1` → `totalCount` |
| Latest documents | Blocked by api#26 (document chain) | Stand-in: `GET /api/orders?warehouseUid=&pageSize=5` |
| Latest stock movements | **Needs API change** | `GET /api/stocks/movements` requires a product and lists oldest first |
| Stock quantity / value per warehouse | **Needs new endpoint** | `GET /api/stocks` is paged (max 100) with no totals |
| Warehouse filter | Exists | `GET /api/warehouses`, `warehouseUid` on orders and stocks |

## Decisions

- **Scope:** everything current data supports, plus the API work it needs. Min/max and documents wait for #23 / #26.
- **No new controllers.** A single `GET /api/dashboard` endpoint was considered and rejected for that reason.
- **Movements feed extends the existing endpoint** rather than adding a new action.
- **Stock value = quantity × current `Product.Price`.** No cost or valuation field exists; the web labels it "at current price".
- **Low-stock count stays "≤ 10, all warehouses"** and ignores the warehouse filter (products have no warehouse filter). #23 replaces it.

## Approaches

1. **One `/api/dashboard` endpoint returning every widget's data.** Rejected: needs a new controller; it also grows with every widget.
2. **Reuse existing endpoints; add one action and extend one.** **Picked.** Each widget loads on its own; the stock summary is reusable by the stock report (api#22).
3. For the movements feed: a new `/api/stocks/movements/recent` action vs. extending `/api/stocks/movements`. **Extending picked** by the user.

## API

### `GET /api/stocks/summary?warehouseUid={guid?}` (new action on `StocksController`)

Returns one row per readable warehouse, or only the filtered warehouse:

```json
[ { "warehouse": { "uid": "…", "name": "…" }, "quantity": 1234, "value": 56789.50 } ]
```

- `quantity` = Σ `Stock.Quantity`; `value` = Σ `Stock.Quantity × Product.Price`.
- Aggregated in SQL (group by warehouse), not in memory.
- Readable-warehouse scoping as in `GetStocksQueryHandler`; a `warehouseUid` the caller can't read is handled the same way `GET /api/stocks` handles it.
- Warehouses with no stock rows appear with 0 / 0, ordered by name.

### `GET /api/stocks/movements` (extended)

- `productUid` becomes optional. **With a product, behaviour is unchanged** (the item card).
- New `sort`: `oldest` (default, today's behaviour) or `newest` (`OccurredAt` desc, `Id` desc).
- Without a product: scope is every product in the readable warehouses (or the filtered one). `openingBalance`, `closingBalance`, `productUid`, `productName` and each row's `runningBalance` are `null`. A sum across products means nothing, and skipping it avoids the per-row correlated subquery.
- Each row gains `product: { uid, name }` so the feed can show and link the product.
- Check the `StockMovements` indexes; add one on `OccurredAt` if the newest-first query would scan.
- The dashboard calls `?sort=newest&pageSize=10&warehouseUid=`.

### Tests

Integration tests (`tests/Application.IntegrationTests`):

- summary: per-warehouse sums, value math, warehouse filter, access scoping, empty warehouse
- movements: without product (all products, scoped, nulls), `sort=newest`, warehouse filter, page size; existing item-card tests stay green unchanged

## Web

- `InventoryDataContext`: `fetchStockSummary(warehouseUid?)`; the movements fetch takes optional `productUid` and `sort`; movement types allow the new nulls and `product`.
- `Dashboard`: warehouse filter with "All warehouses", kept in the URL as `?warehouse=`. Each widget loads its own data and links on:
  - Total products → `/products`; Low stock (≤ 10, all warehouses) → `/products?lowStock=1`
  - Open orders (incoming / outgoing / transfer) → `/orders?type=…&status=2&warehouse=…`
  - Stock per warehouse (quantity, value at current price) → row to `/stock?warehouse=…`
  - Recent orders (stand-in for documents) → rows to `/orders/:uid`, "View all" to `/orders?warehouse=…`
  - Latest movements → rows to the item card for that product and warehouse; no "View all" (no global movements page)
- Deep links on list pages:
  - Orders: read/write `?status=`; "All warehouses" instead of falling back to the first warehouse
  - Stock: warehouse, category and product filters in the URL
  - Products: search, category and `lowStock=1` (→ `maxStockQuantity=10`) in the URL

## Non-goals

Min/max (#23), documents (#26), a global movements page, cost-based valuation, the portal redesign (web#4), a web test runner, new controllers.
