using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Inventory_Management.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddOrderDestinationWarehouse : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DestinationWarehouseId",
                table: "Orders",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Orders_DestinationWarehouseId",
                table: "Orders",
                column: "DestinationWarehouseId");

            migrationBuilder.AddForeignKey(
                name: "FK_Orders_Warehouses_DestinationWarehouseId",
                table: "Orders",
                column: "DestinationWarehouseId",
                principalTable: "Warehouses",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Orders_Warehouses_DestinationWarehouseId",
                table: "Orders");

            migrationBuilder.DropIndex(
                name: "IX_Orders_DestinationWarehouseId",
                table: "Orders");

            migrationBuilder.DropColumn(
                name: "DestinationWarehouseId",
                table: "Orders");
        }
    }
}
