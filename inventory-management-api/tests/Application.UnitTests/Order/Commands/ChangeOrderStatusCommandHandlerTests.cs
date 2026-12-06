using Ardalis.GuardClauses;
using Inventory_Management.Application.Common.Exceptions;
using Inventory_Management.Application.Common.Interfaces;
using Inventory_Management.Application.Common.Models;
using Inventory_Management.Domain.Enums;
using Microsoft.Extensions.DependencyInjection.Order.Commands.ChangeStatus;
using ValidationException = Inventory_Management.Application.Common.Exceptions.ValidationException;
using Entities = Inventory_Management.Domain.Entities;

namespace Inventory_Management.Application.UnitTests.Order.Commands;

public class ChangeOrderStatusCommandHandlerTests
{
    private Mock<IOrderRepository> _orderRepository = null!;
    private Mock<IStockLedger> _ledger = null!;
    private List<StockPosting> _posted = null!;
    private Entities.Warehouse _warehouse = null!;
    private Entities.Warehouse _destination = null!;

    [SetUp]
    public void Setup()
    {
        _orderRepository = new Mock<IOrderRepository>();
        _posted = new List<StockPosting>();
        _ledger = LedgerMock.Create(_posted);
        _warehouse = new Entities.Warehouse { Id = 7, Name = "Main" };
        _destination = new Entities.Warehouse { Id = 8, Name = "East" };
    }

    [Test]
    public async Task CompleteIncoming_PostsReceiptPerLine()
    {
        var order = SetupOrder(OrderStatus.Pending, OrderType.Incoming, (CreateProduct(1), 5), (CreateProduct(2), 3));

        await Handler().Handle(new ChangeOrderStatusCommand(order.Uid, OrderStatus.Completed), CancellationToken.None);

        _posted.Should().Equal(
            new StockPosting(1, _warehouse.Id, 5, StockMovementType.Receipt, order.Id),
            new StockPosting(2, _warehouse.Id, 3, StockMovementType.Receipt, order.Id));
        order.Status.Should().Be(OrderStatus.Completed);
        _ledger.Verify(l => l.CommitAsync(It.IsAny<Func<CancellationToken, Task>>(), It.IsAny<CancellationToken>()), Times.Once);
        _orderRepository.Verify(r => r.UpdateAsync(It.IsAny<Entities.Order>()), Times.Never);
    }

    [Test]
    public async Task CompleteOutgoing_PostsDispatchPerLine()
    {
        var order = SetupOrder(OrderStatus.Pending, OrderType.Outgoing, (CreateProduct(1), 4), (CreateProduct(2), 2));

        await Handler().Handle(new ChangeOrderStatusCommand(order.Uid, OrderStatus.Completed), CancellationToken.None);

        _posted.Should().Equal(
            new StockPosting(1, _warehouse.Id, -4, StockMovementType.Dispatch, order.Id),
            new StockPosting(2, _warehouse.Id, -2, StockMovementType.Dispatch, order.Id));
        order.Status.Should().Be(OrderStatus.Completed);
    }

    [Test]
    public async Task Cancel_PostsNothing()
    {
        var order = SetupOrder(OrderStatus.Pending, OrderType.Outgoing, (CreateProduct(1), 2));

        await Handler().Handle(new ChangeOrderStatusCommand(order.Uid, OrderStatus.Cancelled), CancellationToken.None);

        order.Status.Should().Be(OrderStatus.Cancelled);
        _posted.Should().BeEmpty();
        _ledger.Verify(l => l.CommitAsync(It.IsAny<Func<CancellationToken, Task>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [TestCase(OrderStatus.Completed)]
    [TestCase(OrderStatus.Cancelled)]
    public async Task TerminalOrder_ThrowsValidation(OrderStatus status)
    {
        var order = SetupOrder(status, OrderType.Incoming, (CreateProduct(1), 2));

        var act = () => Handler().Handle(new ChangeOrderStatusCommand(order.Uid, OrderStatus.Pending), CancellationToken.None);

        (await act.Should().ThrowAsync<ValidationException>())
            .Which.Errors.Values.SelectMany(m => m).Should().Contain($"A {status} order cannot be changed.");
        order.Status.Should().Be(status);
        _posted.Should().BeEmpty();
    }

    [Test]
    public async Task EmptyOrder_ThrowsValidation()
    {
        var order = SetupOrder(OrderStatus.Pending, OrderType.Incoming);

        var act = () => Handler().Handle(new ChangeOrderStatusCommand(order.Uid, OrderStatus.Completed), CancellationToken.None);

        await act.Should().ThrowAsync<ValidationException>();
        order.Status.Should().Be(OrderStatus.Pending);
    }

    [Test]
    public async Task OrderNotFound_ThrowsNotFound()
    {
        var act = () => Handler().Handle(new ChangeOrderStatusCommand(Guid.NewGuid(), OrderStatus.Cancelled), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task ReadOnlyWarehouse_ThrowsForbidden()
    {
        var order = SetupOrder(OrderStatus.Pending, OrderType.Incoming, (CreateProduct(1), 2));
        var staff = TestAccess.Staff(5, (_warehouse.Id, WarehousePermission.Read));

        var act = () => Handler(staff).Handle(new ChangeOrderStatusCommand(order.Uid, OrderStatus.Completed), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
        _posted.Should().BeEmpty();
        order.Status.Should().Be(OrderStatus.Pending);
    }

    [Test]
    public async Task CompleteTransfer_PostsOutAndInPerLine()
    {
        var order = SetupTransfer((CreateProduct(1), 4), (CreateProduct(2), 1));

        await Handler().Handle(new ChangeOrderStatusCommand(order.Uid, OrderStatus.Completed), CancellationToken.None);

        _posted.Should().Equal(
            new StockPosting(1, _warehouse.Id, -4, StockMovementType.TransferOut, order.Id),
            new StockPosting(1, _destination.Id, 4, StockMovementType.TransferIn, order.Id),
            new StockPosting(2, _warehouse.Id, -1, StockMovementType.TransferOut, order.Id),
            new StockPosting(2, _destination.Id, 1, StockMovementType.TransferIn, order.Id));
        order.Status.Should().Be(OrderStatus.Completed);
    }

    [Test]
    public async Task Transfer_WithReadOnlyDestination_ThrowsForbidden()
    {
        var order = SetupTransfer((CreateProduct(1), 4));
        var staff = TestAccess.Staff(5, (_warehouse.Id, WarehousePermission.Write), (_destination.Id, WarehousePermission.Read));

        var act = () => Handler(staff).Handle(new ChangeOrderStatusCommand(order.Uid, OrderStatus.Cancelled), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>()
            .WithMessage("You need write access to both warehouses of this transfer.");
        order.Status.Should().Be(OrderStatus.Pending);
    }

    private ChangeOrderStatusCommandHandler Handler(ICurrentUserAccess? access = null) =>
        new(_orderRepository.Object, _ledger.Object, access ?? TestAccess.Administrator());

    private static Entities.Product CreateProduct(int id) =>
        new() { Id = id, Name = $"Product {id}", Price = 1m };

    private Entities.Order SetupOrder(OrderStatus status, OrderType type, params (Entities.Product Product, int Quantity)[] lines)
    {
        var order = new Entities.Order
        {
            Id = 1,
            Status = status,
            Type = type,
            Warehouse = _warehouse,
            WarehouseId = _warehouse.Id
        };
        foreach (var (product, quantity) in lines)
            order.Items.Add(new Entities.OrderItem { Product = product, ProductId = product.Id, Quantity = quantity, Price = product.Price });

        _orderRepository.Setup(r => r.GetByUidAsync(order.Uid)).ReturnsAsync(order);
        return order;
    }

    private Entities.Order SetupTransfer(params (Entities.Product Product, int Quantity)[] lines)
    {
        var order = SetupOrder(OrderStatus.Pending, OrderType.Transfer, lines);
        order.DestinationWarehouse = _destination;
        order.DestinationWarehouseId = _destination.Id;
        return order;
    }
}
