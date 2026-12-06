using Inventory_Management.Application.Common.Interfaces;
using Inventory_Management.Application.Common.Models;

namespace Inventory_Management.Application.IntegrationTests.Testing;

// Wraps a real ledger and lets "another request" commit right after the first run of a stage,
// before that stage's changes are saved: the moment two concurrent requests collide.
public class InterleavingLedger : IStockLedger
{
    private readonly IStockLedger _inner;
    private readonly Func<Task> _competitor;
    private bool _competed;

    public InterleavingLedger(IStockLedger inner, Func<Task> competitor)
    {
        _inner = inner;
        _competitor = competitor;
    }

    public Task<int> GetBalanceAsync(int productId, int warehouseId, CancellationToken cancellationToken) =>
        _inner.GetBalanceAsync(productId, warehouseId, cancellationToken);

    public Task PostAsync(StockPosting posting, CancellationToken cancellationToken) =>
        _inner.PostAsync(posting, cancellationToken);

    public Task CommitAsync(Func<CancellationToken, Task> stage, CancellationToken cancellationToken) =>
        _inner.CommitAsync(async ct =>
        {
            await stage(ct);
            if (!_competed)
            {
                _competed = true;
                await _competitor();
            }
        }, cancellationToken);
}
