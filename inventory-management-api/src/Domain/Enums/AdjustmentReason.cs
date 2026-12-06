namespace Inventory_Management.Domain.Enums;

// Why an adjustment changed stock. Required on every adjustment.
public enum AdjustmentReason
{
    StockCount = 1,
    Damaged = 2,
    Lost = 3,
    Found = 4,
    // Needs a note saying what happened.
    Other = 5
}
