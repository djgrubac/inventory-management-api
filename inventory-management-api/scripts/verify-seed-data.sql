-- =============================================================================
-- Checks the business rules over the whole database. Read-only.
--   psql -h localhost -p 5433 -U postgres -d inventory_management -f scripts/verify-seed-data.sql
-- Every "violations" row should be 0.
-- =============================================================================

\echo '=== Row counts'
SELECT 'Categories' AS "table", count(*) FROM "Categories"
UNION ALL SELECT 'Warehouses', count(*) FROM "Warehouses"
UNION ALL SELECT 'Products',   count(*) FROM "Products"
UNION ALL SELECT 'Stocks',     count(*) FROM "Stocks"
UNION ALL SELECT 'Orders',     count(*) FROM "Orders"
UNION ALL SELECT 'OrderItems', count(*) FROM "OrderItems";

\echo '=== Violations (all must be 0)'
WITH item_totals AS (
    SELECT "OrderId", sum("Price" * "Quantity") AS total, count(*) AS lines
      FROM "OrderItems" GROUP BY "OrderId"
),
-- per stock (product + warehouse): what its movements add up to
ledger AS (
    SELECT "ProductId", "WarehouseId", sum("Quantity") AS qty, count(*) AS n, max("Sequence") AS last_seq
      FROM "StockMovements" GROUP BY 1, 2
)
SELECT 'order total <> sum(items)' AS rule, count(*) AS violations
  FROM "Orders" o LEFT JOIN item_totals t ON t."OrderId" = o."Id"
 WHERE o."TotalPrice" <> COALESCE(t.total, 0)
UNION ALL
SELECT 'completed order without items', count(*)
  FROM "Orders" o LEFT JOIN item_totals t ON t."OrderId" = o."Id"
 WHERE o."Status" = 3 AND t."OrderId" IS NULL
UNION ALL
SELECT 'same product twice in one order', count(*)
  FROM (SELECT 1 FROM "OrderItems" GROUP BY "OrderId", "ProductId" HAVING count(*) > 1) x
UNION ALL
SELECT 'item quantity <= 0', count(*) FROM "OrderItems" WHERE "Quantity" <= 0
UNION ALL
SELECT 'unknown status / type', count(*) FROM "Orders" WHERE "Status" NOT IN (2, 3, 4) OR "Type" NOT IN (1, 2, 3)
UNION ALL
-- Transfers (type 3) and only transfers have a destination, and it differs from the source.
SELECT 'transfer destination rule', count(*) FROM "Orders"
 WHERE ("Type" = 3) <> ("DestinationWarehouseId" IS NOT NULL) OR "DestinationWarehouseId" = "WarehouseId"
UNION ALL
SELECT 'duplicate stock rows', count(*)
  FROM (SELECT 1 FROM "Stocks" GROUP BY "WarehouseId", "ProductId" HAVING count(*) > 1) x
UNION ALL
SELECT 'negative stock', count(*) FROM "Stocks" WHERE "Quantity" < 0
UNION ALL
-- seeded products have no opening balances, so their history may never dip below zero
SELECT 'stock below zero at some point (seeded products)', count(*)
  FROM "StockMovements" m JOIN "Products" p ON p."Id" = m."ProductId" AND p."Description" LIKE 'SKU %'
 WHERE m."BalanceAfter" < 0
UNION ALL
-- ---- stock ledger ----
SELECT 'stock <> sum(movements)', count(*)
  FROM "Stocks" s
  FULL JOIN ledger l ON l."ProductId" = s."ProductId" AND l."WarehouseId" = s."WarehouseId"
 WHERE COALESCE(s."Quantity", 0) <> COALESCE(l.qty, 0)
UNION ALL
SELECT 'last sequence <> movement count', count(*)
  FROM "Stocks" s
  LEFT JOIN ledger l ON l."ProductId" = s."ProductId" AND l."WarehouseId" = s."WarehouseId"
 WHERE s."LastMovementSequence" <> COALESCE(l.n, 0) OR s."LastMovementSequence" <> COALESCE(l.last_seq, 0)
UNION ALL
SELECT 'balance chain broken', count(*)
  FROM (SELECT "BalanceAfter", "Quantity",
               COALESCE(lag("BalanceAfter") OVER (PARTITION BY "ProductId", "WarehouseId" ORDER BY "Sequence"), 0) AS before
          FROM "StockMovements") m
 WHERE m."BalanceAfter" <> m.before + m."Quantity"
UNION ALL
SELECT 'last balance <> stock', count(*)
  FROM "Stocks" s
  JOIN "StockMovements" m ON m."ProductId" = s."ProductId" AND m."WarehouseId" = s."WarehouseId"
                         AND m."Sequence" = s."LastMovementSequence"
 WHERE m."BalanceAfter" <> s."Quantity"
UNION ALL
SELECT 'zero-quantity movement', count(*) FROM "StockMovements" WHERE "Quantity" = 0
UNION ALL
SELECT 'movement without stock row', count(*)
  FROM ledger l
  LEFT JOIN "Stocks" s ON s."ProductId" = l."ProductId" AND s."WarehouseId" = l."WarehouseId"
 WHERE s."Id" IS NULL
UNION ALL
-- incoming / outgoing lines move one stock, transfer lines move two (out of the source, into the destination)
SELECT 'completed order line without its movements', count(*)
  FROM "OrderItems" i
  JOIN "Orders" o ON o."Id" = i."OrderId" AND o."Status" = 3
  LEFT JOIN (SELECT "OrderId", "ProductId", count(*) AS n
               FROM "StockMovements" WHERE "OrderId" IS NOT NULL GROUP BY 1, 2) m
         ON m."OrderId" = i."OrderId" AND m."ProductId" = i."ProductId"
 WHERE COALESCE(m.n, 0) <> CASE o."Type" WHEN 3 THEN 2 ELSE 1 END
UNION ALL
SELECT 'movement on an order that is not completed', count(*)
  FROM "StockMovements" m JOIN "Orders" o ON o."Id" = m."OrderId"
 WHERE o."Status" <> 3;

\echo '=== Orders per year, type and status (Type 1=Incoming 2=Outgoing, Status 2=Pending 3=Completed 4=Cancelled)'
SELECT extract(year FROM "Created")::int AS year, "Type", "Status", count(*) AS orders,
       round(sum("TotalPrice")) AS value
  FROM "Orders" GROUP BY 1, 2, 3 ORDER BY 1, 2, 3;

\echo '=== Warehouses'
SELECT w."Id", w."Name", s.products_in_stock, s.units, o.orders
  FROM "Warehouses" w
  LEFT JOIN (SELECT "WarehouseId", count(*) FILTER (WHERE "Quantity" > 0) AS products_in_stock,
                    sum("Quantity") AS units
               FROM "Stocks" GROUP BY 1) s ON s."WarehouseId" = w."Id"
  LEFT JOIN (SELECT "WarehouseId", count(*) AS orders FROM "Orders" GROUP BY 1) o ON o."WarehouseId" = w."Id"
 ORDER BY w."Id";
