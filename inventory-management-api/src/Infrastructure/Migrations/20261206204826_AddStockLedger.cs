using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Inventory_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddStockLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "LastMovementSequence",
                table: "Stocks",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateTable(
                name: "StockMovements",
                columns: table => new
                {
                    Id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    ProductId = table.Column<int>(type: "integer", nullable: false),
                    WarehouseId = table.Column<int>(type: "integer", nullable: false),
                    Sequence = table.Column<int>(type: "integer", nullable: false),
                    Quantity = table.Column<int>(type: "integer", nullable: false),
                    Type = table.Column<string>(type: "text", nullable: false),
                    BalanceAfter = table.Column<int>(type: "integer", nullable: false),
                    OccurredAt = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "citext", nullable: true),
                    OrderId = table.Column<int>(type: "integer", nullable: true),
                    Reason = table.Column<string>(type: "text", nullable: true),
                    Note = table.Column<string>(type: "citext", nullable: true),
                    Uid = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StockMovements", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StockMovements_Orders_OrderId",
                        column: x => x.OrderId,
                        principalTable: "Orders",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockMovements_Products_ProductId",
                        column: x => x.ProductId,
                        principalTable: "Products",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_StockMovements_Warehouses_WarehouseId",
                        column: x => x.WarehouseId,
                        principalTable: "Warehouses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_OrderId",
                table: "StockMovements",
                column: "OrderId");

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_ProductId_OccurredAt",
                table: "StockMovements",
                columns: new[] { "ProductId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_ProductId_WarehouseId_Sequence",
                table: "StockMovements",
                columns: new[] { "ProductId", "WarehouseId", "Sequence" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_WarehouseId",
                table: "StockMovements",
                column: "WarehouseId");

            migrationBuilder.Sql(RebuildHistorySql);
        }

        // Rebuilds stock history from what the database already knows (PostgreSQL only):
        //   1. one Receipt / Dispatch per line of every completed order, dated when the order was
        //      completed (completed orders are final, so LastModified is the completion time);
        //   2. per stock row, whatever those don't explain (past adjustments were never recorded)
        //      becomes one OpeningBalance just before its first movement; it may be negative;
        //   3. Sequence and BalanceAfter in time order, then Stocks.LastMovementSequence.
        // Afterwards every stock's movements add up to its quantity.
        private const string RebuildHistorySql = """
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
            INSERT INTO "StockMovements" ("Uid", "ProductId", "WarehouseId", "Sequence", "Quantity", "Type",
                                          "BalanceAfter", "OccurredAt", "CreatedBy", "OrderId")
            SELECT gen_random_uuid(), "ProductId", "WarehouseId", row_number() OVER w, qty, type,
                   sum(qty) OVER (w ROWS BETWEEN UNBOUNDED PRECEDING AND CURRENT ROW), occurred_at, created_by, order_id
              FROM all_moves
            WINDOW w AS (PARTITION BY "ProductId", "WarehouseId" ORDER BY occurred_at, (type <> 'OpeningBalance'), order_id, line_id)
             -- Ids follow time, which the item card's (OccurredAt, Id) order relies on
             ORDER BY occurred_at, (type <> 'OpeningBalance'), order_id, line_id;

            UPDATE "Stocks" s SET "LastMovementSequence" = m.last_seq
              FROM (SELECT "ProductId", "WarehouseId", max("Sequence") AS last_seq FROM "StockMovements" GROUP BY 1, 2) m
             WHERE m."ProductId" = s."ProductId" AND m."WarehouseId" = s."WarehouseId";
            """;

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "StockMovements");

            migrationBuilder.DropColumn(
                name: "LastMovementSequence",
                table: "Stocks");
        }
    }
}
