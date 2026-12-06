using Inventory_Management.Domain.Enums;

namespace Microsoft.Extensions.DependencyInjection.WarehouseStock.Queries.GetMovements;

// The item card: one product's movements, oldest first. From is inclusive, To exclusive.
public class GetStockMovementsQuery : IRequest<GetStockMovementsResult>
{
    public Guid ProductUid { get; set; }
    // All readable warehouses when empty.
    public Guid? WarehouseUid { get; set; }
    public DateTimeOffset? From { get; set; }
    public DateTimeOffset? To { get; set; }
    public StockMovementType? Type { get; set; }
    public int PageNumber { get; set; } = 1;
    public int PageSize { get; set; } = 25;
}
