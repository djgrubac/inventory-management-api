using Inventory_Management.Domain.Enums;

namespace Inventory_Management.Application.Common.Models;

// One row of the item card, or of the dashboard's latest movements.
public class StockMovementDTO
{
    public required Guid Uid { get; init; }
    public required DateTimeOffset OccurredAt { get; init; }
    // Uid and Name only.
    public required ProductDTO Product { get; init; }
    // Uid and Name only.
    public required WarehouseDTO Warehouse { get; init; }
    public required StockMovementType Type { get; init; }
    public required int Quantity { get; init; }
    // The balance after this row, over every movement in scope (a type filter hides rows, not their quantities).
    // Null without a product.
    public required int? RunningBalance { get; init; }
    public AdjustmentReason? Reason { get; init; }
    public string? Note { get; init; }
    public Guid? OrderUid { get; init; }
    // Transfers only: where the stock went to or came from, shown even if the caller can't read it.
    public WarehouseDTO? OtherWarehouse { get; init; }
    // The user's name, else their email; null for opening balances and for ids that match no user.
    public string? User { get; set; }
}
