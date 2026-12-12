using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddLookupAndListIndexes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Fail with a clear message rather than a bare unique violation on the new
            // one-row-per-stock index (PostgreSQL only, like the AddStockLedger guard).
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM "Stocks" GROUP BY "WarehouseId", "ProductId" HAVING count(*) > 1) THEN
                    RAISE EXCEPTION 'Duplicate Stocks rows for the same product and warehouse; merge them before running this migration.';
                  END IF;
                END $$;
                """);

            migrationBuilder.DropIndex(
                name: "IX_Stocks_WarehouseId",
                table: "Stocks");

            migrationBuilder.CreateIndex(
                name: "IX_Warehouses_Uid",
                table: "Warehouses",
                column: "Uid",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserWarehousePermissions_Uid",
                table: "UserWarehousePermissions",
                column: "Uid",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Users_Created_Id",
                table: "Users",
                columns: new[] { "Created", "Id" },
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "IX_Users_Uid",
                table: "Users",
                column: "Uid",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Stocks_Uid",
                table: "Stocks",
                column: "Uid",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Stocks_WarehouseId_ProductId",
                table: "Stocks",
                columns: new[] { "WarehouseId", "ProductId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_StockMovements_Uid",
                table: "StockMovements",
                column: "Uid",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Roles_Uid",
                table: "Roles",
                column: "Uid",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Products_Uid",
                table: "Products",
                column: "Uid",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Orders_Created_Id",
                table: "Orders",
                columns: new[] { "Created", "Id" },
                descending: new bool[0]);

            migrationBuilder.CreateIndex(
                name: "IX_Orders_Uid",
                table: "Orders",
                column: "Uid",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_OrderItems_Uid",
                table: "OrderItems",
                column: "Uid",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Categories_Uid",
                table: "Categories",
                column: "Uid",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Warehouses_Uid",
                table: "Warehouses");

            migrationBuilder.DropIndex(
                name: "IX_UserWarehousePermissions_Uid",
                table: "UserWarehousePermissions");

            migrationBuilder.DropIndex(
                name: "IX_Users_Created_Id",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Users_Uid",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_Stocks_Uid",
                table: "Stocks");

            migrationBuilder.DropIndex(
                name: "IX_Stocks_WarehouseId_ProductId",
                table: "Stocks");

            migrationBuilder.DropIndex(
                name: "IX_StockMovements_Uid",
                table: "StockMovements");

            migrationBuilder.DropIndex(
                name: "IX_Roles_Uid",
                table: "Roles");

            migrationBuilder.DropIndex(
                name: "IX_Products_Uid",
                table: "Products");

            migrationBuilder.DropIndex(
                name: "IX_Orders_Created_Id",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_Orders_Uid",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_OrderItems_Uid",
                table: "OrderItems");

            migrationBuilder.DropIndex(
                name: "IX_Categories_Uid",
                table: "Categories");

            migrationBuilder.CreateIndex(
                name: "IX_Stocks_WarehouseId",
                table: "Stocks",
                column: "WarehouseId");
        }
    }
}
