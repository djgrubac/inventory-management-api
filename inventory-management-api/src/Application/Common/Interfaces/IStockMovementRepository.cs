using Inventory_Management.Domain.Entities;

namespace Inventory_Management.Application.Common.Interfaces;

// Reads only: movements are written by IStockLedger and never changed.
public interface IStockMovementRepository
{
    IQueryable<StockMovement> Query();
    Task<bool> AnyForProductAsync(int productId, CancellationToken cancellationToken = default);
}
