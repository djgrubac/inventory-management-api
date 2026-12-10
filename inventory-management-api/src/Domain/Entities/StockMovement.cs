namespace Inventory_Management.Domain.Entities;

// One permanent change to a product's stock in one warehouse. Movements are never edited
// or deleted; a mistake is corrected by a new adjustment. Only StockLedger writes them.
public class StockMovement : BaseEntity
{
    public int ProductId { get; set; }
    public Product Product { get; set; } = default!;
    public int WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = default!;

    // 1, 2, 3... per product and warehouse. Unique, so two concurrent changes to the same
    // stock can't both be saved.
    public int Sequence { get; set; }

    // Signed change: positive adds stock, negative removes it. Never 0.
    public int Quantity { get; set; }
    public StockMovementType Type { get; set; }

    // The product's quantity in this warehouse right after this movement.
    public int BalanceAfter { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    // The Auth0 "sub" of whoever made the change, like the other CreatedBy columns.
    public string? CreatedBy { get; set; }

    // The order whose completion caused this movement (receipts, dispatches, transfers).
    public int? OrderId { get; set; }
    public Order? Order { get; set; }

    // Adjustments only.
    public AdjustmentReason? Reason { get; set; }
    public string? Note { get; set; }
}
