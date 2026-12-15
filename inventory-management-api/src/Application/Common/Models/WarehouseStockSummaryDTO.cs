namespace Inventory_Management.Application.Common.Models;

// One warehouse's stock totals for the dashboard.
public class WarehouseStockSummaryDTO
{
    // Uid and Name only.
    public required WarehouseDTO Warehouse { get; init; }
    public required int Quantity { get; init; }
    // Quantity times the product's current price; there is no cost price to value stock at.
    public required decimal Value { get; init; }
}
