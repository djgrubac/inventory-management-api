using Inventory_Management.Application.Common.Interfaces;
using Inventory_Management.Application.Common.Models;

namespace Inventory_Management.Application.UnitTests;

// An IStockLedger that runs the stage once, records every posting and answers balances from a function.
public static class LedgerMock
{
    public static Mock<IStockLedger> Create(List<StockPosting> posted, Func<int, int, int>? balance = null)
    {
        var ledger = new Mock<IStockLedger>();

        ledger.Setup(l => l.CommitAsync(It.IsAny<Func<CancellationToken, Task>>(), It.IsAny<CancellationToken>()))
            .Returns<Func<CancellationToken, Task>, CancellationToken>((stage, ct) => stage(ct));

        ledger.Setup(l => l.PostAsync(It.IsAny<StockPosting>(), It.IsAny<CancellationToken>()))
            .Callback<StockPosting, CancellationToken>((posting, _) => posted.Add(posting))
            .Returns(Task.CompletedTask);

        ledger.Setup(l => l.GetBalanceAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .Returns<int, int, CancellationToken>((productId, warehouseId, _) =>
                Task.FromResult(balance?.Invoke(productId, warehouseId) ?? 0));

        return ledger;
    }
}
