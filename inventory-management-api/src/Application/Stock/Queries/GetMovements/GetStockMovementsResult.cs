using Inventory_Management.Application.Common.Models;

namespace Microsoft.Extensions.DependencyInjection.WarehouseStock.Queries.GetMovements;

public class GetStockMovementsResult
{
    // These four are null without a product: a balance summed over different products means nothing.
    public required Guid? ProductUid { get; init; }
    public required string? ProductName { get; init; }
    // The balance just before From (0 without From), and just before To (the current balance without To).
    public required int? OpeningBalance { get; init; }
    public required int? ClosingBalance { get; init; }
    public required List<StockMovementDTO> Movements { get; init; }
    public required int PageNumber { get; init; }
    public required int PageSize { get; init; }
    public required int TotalCount { get; init; }
    public required int TotalPages { get; init; }
}
