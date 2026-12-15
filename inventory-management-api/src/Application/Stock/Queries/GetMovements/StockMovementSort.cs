namespace Microsoft.Extensions.DependencyInjection.WarehouseStock.Queries.GetMovements;

// Oldest first is the item card's ledger order; newest first is the dashboard's feed.
public enum StockMovementSort
{
    Oldest = 1,
    Newest = 2
}
