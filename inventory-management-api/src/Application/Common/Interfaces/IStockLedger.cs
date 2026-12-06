using Inventory_Management.Application.Common.Models;

namespace Inventory_Management.Application.Common.Interfaces;

// The only way stock changes. Every change writes a StockMovement and updates the Stocks
// balance in the same save, so the two can't disagree.
//
// Usage: do the whole unit of work inside CommitAsync's stage. The stage loads what it needs,
// checks access, changes tracked entities and calls PostAsync. It must never save anything
// itself (no repository AddAsync / UpdateAsync / SaveChanges): CommitAsync saves once, and may
// run the stage a second time if another request changed the same stock at the same moment.
public interface IStockLedger
{
    // Current balance, including postings already staged in this unit of work; 0 when there's no Stocks row.
    Task<int> GetBalanceAsync(int productId, int warehouseId, CancellationToken cancellationToken);

    // Stages one movement and the matching Stocks change. Saves nothing.
    // Throws ValidationException when the balance would go below zero.
    Task PostAsync(StockPosting posting, CancellationToken cancellationToken);

    // Runs stage, then saves once. On a sequence collision: clears tracked state, runs stage
    // once more, then throws ConflictException.
    Task CommitAsync(Func<CancellationToken, Task> stage, CancellationToken cancellationToken);
}
