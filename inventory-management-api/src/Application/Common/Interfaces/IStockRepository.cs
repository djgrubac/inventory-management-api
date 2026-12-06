using Inventory_Management.Domain.Entities;

namespace Inventory_Management.Application.Common.Interfaces;

// Reads only: every stock change goes through IStockLedger.
public interface IStockRepository
{
    IQueryable<Stock> Query();
    Task<Stock?> GetAsync(Guid warehouseUid, Guid productUid, CancellationToken cancellationToken = default);
    Task <IEnumerable<Stock>> GetByWarehouseAsync(Guid warehouseUid, CancellationToken cancellationToken = default);
    // Stock per product id, summed over warehouseIds (every warehouse when null). Products without stock are left out.
    Task<IReadOnlyDictionary<int, int>> GetTotalsByProductAsync(
        IReadOnlyCollection<int>? warehouseIds, int? productId = null, CancellationToken cancellationToken = default);
    // Task<Product?> GetByProductAsync(Guid productUid, CancellationToken cancellationToken = default);
}
