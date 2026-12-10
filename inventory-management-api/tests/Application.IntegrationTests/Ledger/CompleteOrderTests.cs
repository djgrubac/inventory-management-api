using Inventory_Management.Application.Common.Exceptions;
using Inventory_Management.Application.Common.Interfaces;
using Inventory_Management.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection.Order.Commands.AddItem;
using Microsoft.Extensions.DependencyInjection.Order.Commands.ChangeStatus;
using ValidationException = Inventory_Management.Application.Common.Exceptions.ValidationException;

namespace Inventory_Management.Application.IntegrationTests.Ledger;

// Completing orders end to end: real repositories, the real ledger and SQLite.
public class CompleteOrderTests : IntegrationTestBase
{
    private Product _hammer = null!, _saw = null!;
    private Warehouse _main = null!;

    [SetUp]
    public async Task SeedCatalog()
    {
        var tools = TestData.Category();
        _hammer = TestData.Product(tools, "Hammer");
        _saw = TestData.Product(tools, "Saw");
        _main = TestData.Warehouse("Main");
        await SeedAsync(_hammer, _saw, _main);
    }

    [Test]
    public async Task CompleteOutgoing_SecondLineShort_SavesNothing()
    {
        await CompleteAsync(TestData.Order(_main, OrderType.Incoming, OrderStatus.Pending, null, (_hammer, 10), (_saw, 3)));
        var outgoing = TestData.Order(_main, OrderType.Outgoing, OrderStatus.Pending, null, (_hammer, 2), (_saw, 9));
        await SeedAsync(outgoing);

        var act = () => Complete(outgoing.Uid);

        (await act.Should().ThrowAsync<ValidationException>())
            .Which.Errors.Values.SelectMany(m => m).Should().Contain("Insufficient stock for Saw: 3 available, 9 required.");
        var check = CreateContext();
        (await QuantitiesAsync(check)).Should().BeEquivalentTo(new Dictionary<string, int> { ["Hammer"] = 10, ["Saw"] = 3 });
        (await check.StockMovements.CountAsync()).Should().Be(2);
        (await check.Orders.SingleAsync(o => o.Uid == outgoing.Uid)).Status.Should().Be(OrderStatus.Pending);
    }

    [Test]
    public async Task CompleteIncomingThenOutgoing_StocksEqualSumOfMovements()
    {
        var incoming = TestData.Order(_main, OrderType.Incoming, OrderStatus.Pending, null, (_hammer, 10), (_saw, 3));
        await CompleteAsync(incoming);
        var outgoing = TestData.Order(_main, OrderType.Outgoing, OrderStatus.Pending, null, (_hammer, 4));
        await CompleteAsync(outgoing);

        var check = CreateContext();
        (await QuantitiesAsync(check)).Should().BeEquivalentTo(new Dictionary<string, int> { ["Hammer"] = 6, ["Saw"] = 3 });
        var sums = await check.StockMovements.GroupBy(m => m.ProductId).Select(g => new { g.Key, Sum = g.Sum(m => m.Quantity) }).ToListAsync();
        sums.Should().BeEquivalentTo(new[] { new { Key = _hammer.Id, Sum = 6 }, new { Key = _saw.Id, Sum = 3 } });
        var hammerMoves = await check.StockMovements.Where(m => m.ProductId == _hammer.Id).OrderBy(m => m.Sequence).ToListAsync();
        hammerMoves.Select(m => (m.Type, m.Quantity, m.BalanceAfter, m.OrderId)).Should().Equal(
            (StockMovementType.Receipt, 10, 10, (int?)incoming.Id),
            (StockMovementType.Dispatch, -4, 6, (int?)outgoing.Id));
    }

    // A double-clicked Complete: both requests read the order as Pending.
    [Test]
    public async Task CompletingTheSameOrderTwiceConcurrently_AppliesStockOnce()
    {
        var incoming = TestData.Order(_main, OrderType.Incoming, OrderStatus.Pending, null, (_hammer, 5));
        await SeedAsync(incoming);
        var context = CreateContext();
        var ledger = new InterleavingLedger(Ledger(context), () => Complete(incoming.Uid));
        var handler = new ChangeOrderStatusCommandHandler(new OrderRepository(context), ledger, TestAccess.Administrator());

        var act = () => handler.Handle(new ChangeOrderStatusCommand(incoming.Uid, OrderStatus.Completed), CancellationToken.None);

        (await act.Should().ThrowAsync<ValidationException>())
            .Which.Errors.Values.SelectMany(m => m).Should().Contain("A Completed order cannot be changed.");
        var check = CreateContext();
        (await QuantitiesAsync(check)).Should().BeEquivalentTo(new Dictionary<string, int> { ["Hammer"] = 5 });
        (await check.StockMovements.CountAsync()).Should().Be(1);
    }

    // Cancel reads the order as Pending; a Complete commits before Cancel saves.
    [Test]
    public async Task CancelWhileACompletionCommits_CancelIsRefused()
    {
        var incoming = TestData.Order(_main, OrderType.Incoming, OrderStatus.Pending, null, (_hammer, 5));
        await SeedAsync(incoming);
        var context = CreateContext();
        var ledger = new InterleavingLedger(Ledger(context), () => Complete(incoming.Uid));
        var handler = new ChangeOrderStatusCommandHandler(new OrderRepository(context), ledger, TestAccess.Administrator());

        var act = () => handler.Handle(new ChangeOrderStatusCommand(incoming.Uid, OrderStatus.Cancelled), CancellationToken.None);

        (await act.Should().ThrowAsync<ValidationException>())
            .Which.Errors.Values.SelectMany(m => m).Should().Contain("A Completed order cannot be changed.");
        var check = CreateContext();
        (await check.Orders.SingleAsync(o => o.Id == incoming.Id)).Status.Should().Be(OrderStatus.Completed);
        (await QuantityAsync(check, _main, _hammer)).Should().Be(5);
        (await check.StockMovements.CountAsync()).Should().Be(1);
    }

    // Complete reads one line; another request adds a second line before Complete saves.
    [Test]
    public async Task LineAddedWhileCompleting_TheCompletionCoversIt()
    {
        var incoming = TestData.Order(_main, OrderType.Incoming, OrderStatus.Pending, null, (_hammer, 5));
        await SeedAsync(incoming);
        var context = CreateContext();
        var ledger = new InterleavingLedger(Ledger(context), () => AddItem(new OrderRepository(CreateContext()), incoming.Uid, _saw, 2));
        var handler = new ChangeOrderStatusCommandHandler(new OrderRepository(context), ledger, TestAccess.Administrator());

        await handler.Handle(new ChangeOrderStatusCommand(incoming.Uid, OrderStatus.Completed), CancellationToken.None);

        var check = CreateContext();
        (await QuantitiesAsync(check)).Should().BeEquivalentTo(new Dictionary<string, int> { ["Hammer"] = 5, ["Saw"] = 2 });
        (await check.StockMovements.CountAsync(m => m.OrderId == incoming.Id)).Should().Be(2);
        (await check.OrderItems.CountAsync(i => i.OrderId == incoming.Id)).Should().Be(2);
    }

    // AddItem reads the order as Pending; a Complete commits before AddItem saves.
    [Test]
    public async Task AddItemWhileACompletionCommits_IsRefusedWithConflict()
    {
        var incoming = TestData.Order(_main, OrderType.Incoming, OrderStatus.Pending, null, (_hammer, 5));
        await SeedAsync(incoming);
        var repository = new InterleavingOrderRepository(new OrderRepository(CreateContext()), () => Complete(incoming.Uid));

        var act = () => AddItem(repository, incoming.Uid, _saw, 2);

        await act.Should().ThrowAsync<ConflictException>()
            .WithMessage("The order changed at the same time. Please reload it and try again.");
        var check = CreateContext();
        (await check.Orders.SingleAsync(o => o.Id == incoming.Id)).Status.Should().Be(OrderStatus.Completed);
        (await check.OrderItems.CountAsync(i => i.OrderId == incoming.Id)).Should().Be(1);
        (await check.StockMovements.CountAsync(m => m.OrderId == incoming.Id)).Should().Be(1);
    }

    [Test]
    public async Task CompleteTransfer_MovesStockBetweenWarehouses()
    {
        var east = TestData.Warehouse("East");
        await CompleteAsync(TestData.Order(_main, OrderType.Incoming, OrderStatus.Pending, null, (_hammer, 10)));
        var transfer = TestData.Transfer(_main, east, OrderStatus.Pending, null, (_hammer, 4));

        await CompleteAsync(transfer);

        var check = CreateContext();
        (await QuantityAsync(check, _main, _hammer)).Should().Be(6);
        (await QuantityAsync(check, east, _hammer)).Should().Be(4);
        var moves = await check.StockMovements.Where(m => m.OrderId == transfer.Id).OrderBy(m => m.Id).ToListAsync();
        moves.Select(m => (m.Type, m.WarehouseId, m.Quantity, m.BalanceAfter)).Should().Equal(
            (StockMovementType.TransferOut, _main.Id, -4, 6),
            (StockMovementType.TransferIn, east.Id, 4, 4));
        (await check.Orders.SingleAsync(o => o.Id == transfer.Id)).Status.Should().Be(OrderStatus.Completed);
    }

    [Test]
    public async Task CompleteTransfer_SourceShort_SavesNothing()
    {
        var east = TestData.Warehouse("East");
        await CompleteAsync(TestData.Order(_main, OrderType.Incoming, OrderStatus.Pending, null, (_hammer, 10), (_saw, 2)));
        var transfer = TestData.Transfer(_main, east, OrderStatus.Pending, null, (_hammer, 4), (_saw, 3));
        await SeedAsync(transfer);

        var act = () => Complete(transfer.Uid);

        (await act.Should().ThrowAsync<ValidationException>())
            .Which.Errors.Values.SelectMany(m => m).Should().Contain("Insufficient stock for Saw: 2 available, 3 required.");
        var check = CreateContext();
        (await QuantityAsync(check, _main, _hammer)).Should().Be(10);
        (await check.Stocks.AnyAsync(s => s.WarehouseId == east.Id)).Should().BeFalse();
        (await check.StockMovements.CountAsync(m => m.OrderId == transfer.Id)).Should().Be(0);
    }

    private async Task CompleteAsync(Order order)
    {
        await SeedAsync(order);
        await Complete(order.Uid);
    }

    // One request: its own context, repository, ledger and handler.
    private Task Complete(Guid orderUid)
    {
        var context = CreateContext();
        var handler = new ChangeOrderStatusCommandHandler(new OrderRepository(context), Ledger(context), TestAccess.Administrator());
        return handler.Handle(new ChangeOrderStatusCommand(orderUid, OrderStatus.Completed), CancellationToken.None);
    }

    private static IStockLedger Ledger(ApplicationDbContext context) =>
        new StockLedger(context, new TestUser("auth0|tester"), new FixedTimeProvider(TestData.BaseTime));

    private static async Task<Dictionary<string, int>> QuantitiesAsync(ApplicationDbContext context) =>
        (await context.Stocks.Select(s => new { s.Product.Name, s.Quantity }).ToListAsync())
            .ToDictionary(s => s.Name!, s => s.Quantity);

    private static async Task<int> QuantityAsync(ApplicationDbContext context, Warehouse warehouse, Product product) =>
        (await context.Stocks.SingleAsync(s => s.WarehouseId == warehouse.Id && s.ProductId == product.Id)).Quantity;

    private Task AddItem(IOrderRepository orders, Guid orderUid, Product product, int quantity) =>
        new AddOrderItemCommandHandler(orders, new ProductRepository(CreateContext()), TestAccess.Administrator())
            .Handle(new AddOrderItemCommand(orderUid, product.Uid, quantity), CancellationToken.None);

    // Lets "another request" commit right after the order is read, before this request saves.
    private sealed class InterleavingOrderRepository(IOrderRepository inner, Func<Task> competitor) : IOrderRepository
    {
        private bool _competed;

        public async Task<Order?> GetByUidAsync(Guid uid)
        {
            var order = await inner.GetByUidAsync(uid);
            if (!_competed)
            {
                _competed = true;
                await competitor();
            }
            return order;
        }

        public IQueryable<Order> Query() => inner.Query();
        public Task<Order?> GetByIdAsync(int id) => inner.GetByIdAsync(id);
        public Task<IEnumerable<Order>> GetAllAsync() => inner.GetAllAsync();
        public Task<IEnumerable<Order>> GetByWarehouseUidAsync(Guid warehouseUid) => inner.GetByWarehouseUidAsync(warehouseUid);
        public Task AddAsync(Order order) => inner.AddAsync(order);
        public Task UpdateAsync(Order order) => inner.UpdateAsync(order);
    }
}
