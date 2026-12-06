namespace Inventory_Management.Domain.Enums;

public enum StockMovementType
{
    // The part of a stock's quantity that history from before the ledger doesn't explain.
    OpeningBalance = 1,
    // An incoming order was completed.
    Receipt = 2,
    // An outgoing order was completed.
    Dispatch = 3,
    // A transfer order was completed: stock left the source warehouse...
    TransferOut = 4,
    // ...and arrived in the destination warehouse.
    TransferIn = 5,
    // Someone counted the stock and corrected it.
    Adjustment = 6
}
