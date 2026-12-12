using Inventory_Management.Application.Common.Exceptions;
using Inventory_Management.Application.Common.Models;
using Inventory_Management.Infrastructure.Data;

namespace Inventory_Management.Application.IntegrationTests.Ledger;

public class StockLedgerTests : IntegrationTestBase
{
    private Product _hammer = null!;
    private Warehouse _main = null!;

    [SetUp]
    public async Task SeedProductAndWarehouse()
    {
        _hammer = TestData.Product(TestData.Category(), "Hammer");
        _main = TestData.Warehouse("Main");
        await SeedAsync(_hammer, _main);
    }

    [Test]
    public async Task Post_ToStockWithoutRow_CreatesStockAndFirstMovement()
    {
        var ledger = Ledger(CreateContext());

        await ledger.CommitAsync(ct => ledger.PostAsync(Receipt(5), ct), CancellationToken.None);

        var check = CreateContext();
        var stock = await check.Stocks.SingleAsync();
        stock.Quantity.Should().Be(5);
        stock.LastMovementSequence.Should().Be(1);
        var movement = await check.StockMovements.SingleAsync();
        movement.Should().BeEquivalentTo(new
        {
            ProductId = _hammer.Id,
            WarehouseId = _main.Id,
            Sequence = 1,
            Quantity = 5,
            Type = StockMovementType.Receipt,
            BalanceAfter = 5,
            OccurredAt = TestData.BaseTime,
            CreatedBy = "auth0|tester"
        });
    }

    [Test]
    public async Task TwoPostingsOnOneStockInOneCommit_GetConsecutiveSequences()
    {
        var ledger = Ledger(CreateContext());

        await ledger.CommitAsync(async ct =>
        {
            await ledger.PostAsync(Receipt(5), ct);
            await ledger.PostAsync(new StockPosting(_hammer.Id, _main.Id, -2, StockMovementType.Dispatch), ct);
        }, CancellationToken.None);

        var check = CreateContext();
        (await check.Stocks.SingleAsync()).Quantity.Should().Be(3);
        var movements = await check.StockMovements.OrderBy(m => m.Sequence).ToListAsync();
        movements.Select(m => (m.Sequence, m.Quantity, m.BalanceAfter)).Should().Equal((1, 5, 5), (2, -2, 3));
    }

    [Test]
    public async Task Post_BelowZero_ThrowsAndSavesNothing()
    {
        await SeedStockAsync(2);
        var ledger = Ledger(CreateContext());

        var act = () => ledger.CommitAsync(
            ct => ledger.PostAsync(new StockPosting(_hammer.Id, _main.Id, -5, StockMovementType.Dispatch), ct),
            CancellationToken.None);

        (await act.Should().ThrowAsync<ValidationException>())
            .Which.Errors.Values.SelectMany(m => m)
            .Should().Contain("Insufficient stock for Hammer: 2 available, 5 required.");
        var check = CreateContext();
        (await check.Stocks.SingleAsync()).Quantity.Should().Be(2);
        (await check.StockMovements.CountAsync()).Should().Be(1);
    }

    [Test]
    public async Task GetBalance_SeesPostingsStagedEarlierInTheSameCommit()
    {
        var ledger = Ledger(CreateContext());
        int before = -1, after = -1;

        await ledger.CommitAsync(async ct =>
        {
            before = await ledger.GetBalanceAsync(_hammer.Id, _main.Id, ct);
            await ledger.PostAsync(Receipt(5), ct);
            after = await ledger.GetBalanceAsync(_hammer.Id, _main.Id, ct);
        }, CancellationToken.None);

        before.Should().Be(0);
        after.Should().Be(5);
    }

    [Test]
    public async Task Post_Zero_ThrowsArgumentException()
    {
        var ledger = Ledger(CreateContext());

        var act = () => ledger.PostAsync(Receipt(0), CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Test]
    public async Task Commit_WhenAnotherCommitTakesTheSameSequence_RetriesAndSucceeds()
    {
        var ledger = Ledger(CreateContext());
        var runs = 0;

        await ledger.CommitAsync(async ct =>
        {
            runs++;
            await ledger.PostAsync(Receipt(5), ct);
            if (runs == 1)
                await CommitElsewhereAsync(1);
        }, CancellationToken.None);

        runs.Should().Be(2);
        var check = CreateContext();
        (await check.Stocks.SingleAsync()).Quantity.Should().Be(6);
        var movements = await check.StockMovements.OrderBy(m => m.Sequence).ToListAsync();
        movements.Select(m => (m.Sequence, m.Quantity, m.BalanceAfter)).Should().Equal((1, 1, 1), (2, 5, 6));
    }

    [Test]
    public async Task Commit_WhenAnotherWriterCreatesTheSameStockRow_RetriesAndSucceeds()
    {
        var ledger = Ledger(CreateContext());
        var runs = 0;

        await ledger.CommitAsync(async ct =>
        {
            runs++;
            await ledger.PostAsync(Receipt(5), ct);
            if (runs == 1)
                await SeedAsync(new Stock { ProductId = _hammer.Id, WarehouseId = _main.Id });
        }, CancellationToken.None);

        runs.Should().Be(2);
        var check = CreateContext();
        var stock = await check.Stocks.SingleAsync();
        (stock.Quantity, stock.LastMovementSequence).Should().Be((5, 1));
        (await check.StockMovements.SingleAsync()).BalanceAfter.Should().Be(5);
    }

    [Test]
    public async Task Commit_WhenTheCollisionRepeats_ThrowsConflictException()
    {
        var ledger = Ledger(CreateContext());
        var runs = 0;

        var act = () => ledger.CommitAsync(async ct =>
        {
            runs++;
            await ledger.PostAsync(Receipt(5), ct);
            await CommitElsewhereAsync(1);
        }, CancellationToken.None);

        (await act.Should().ThrowAsync<ConflictException>())
            .Which.Message.Should().Be("Stock changed at the same time. Please try again.");
        runs.Should().Be(2);
        var check = CreateContext();
        (await check.Stocks.SingleAsync()).Quantity.Should().Be(2);
    }

    private StockLedger Ledger(ApplicationDbContext context) =>
        new(context, new TestUser("auth0|tester"), new FixedTimeProvider(TestData.BaseTime));

    private StockPosting Receipt(int quantity) =>
        new(_hammer.Id, _main.Id, quantity, StockMovementType.Receipt);

    // Another request changing the same stock, committed on its own context.
    private async Task CommitElsewhereAsync(int quantity)
    {
        var other = Ledger(CreateContext());
        await other.CommitAsync(ct => other.PostAsync(Receipt(quantity), ct), CancellationToken.None);
    }

    private Task SeedStockAsync(int quantity) => SeedAsync(
        new Stock { Product = _hammer, Warehouse = _main, Quantity = quantity, LastMovementSequence = 1 },
        TestData.Movement(_hammer, _main, 1, quantity, StockMovementType.Receipt, quantity, TestData.BaseTime.AddDays(-1)));
}
