using Inventory_Management.Application.Common.Exceptions;
using Inventory_Management.Application.Common.Interfaces;
using Inventory_Management.Domain.Enums;
using InventoryManagement.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection.Order.Commands.Create;
using Entities = Inventory_Management.Domain.Entities;

namespace Inventory_Management.Application.UnitTests.Order.Commands;

public class OrderCreateCommandHandlerTests
{
    private Mock<IOrderRepository> _orderRepository = null!;
    private Mock<IBaseRepository<Entities.Warehouse>> _warehouseRepository = null!;
    private OrderCreateCommandHandler _handler = null!;

    [SetUp]
    public void Setup()
    {
        _orderRepository = new Mock<IOrderRepository>();
        _warehouseRepository = new Mock<IBaseRepository<Entities.Warehouse>>();
        _handler = new OrderCreateCommandHandler(_orderRepository.Object, _warehouseRepository.Object, TestAccess.Administrator());
    }

    [Test]
    public async Task Handle_WarehouseExists_AddsPendingOrderAndReturnsUid()
    {
        var warehouse = new Entities.Warehouse { Id = 1, Name = "Main" };
        _warehouseRepository.Setup(r => r.GetByUidAsync(warehouse.Uid)).ReturnsAsync(warehouse);
        Entities.Order? added = null;
        _orderRepository.Setup(r => r.AddAsync(It.IsAny<Entities.Order>()))
            .Callback<Entities.Order>(o => added = o);

        var uid = await _handler.Handle(new OrderCreateCommand(OrderType.Incoming, warehouse.Uid), CancellationToken.None);

        added.Should().NotBeNull();
        added!.Uid.Should().Be(uid);
        added.Status.Should().Be(OrderStatus.Pending);
        added.Type.Should().Be(OrderType.Incoming);
        added.Warehouse.Should().BeSameAs(warehouse);
        added.Items.Should().BeEmpty();
        added.TotalPrice.Should().Be(0m);
    }

    [Test]
    public async Task Handle_WarehouseMissing_ThrowsAndDoesNotAddOrder()
    {
        var act = () => _handler.Handle(new OrderCreateCommand(OrderType.Outgoing, Guid.NewGuid()), CancellationToken.None);

        await act.Should().ThrowAsync<ArgumentException>();
        _orderRepository.Verify(r => r.AddAsync(It.IsAny<Entities.Order>()), Times.Never);
    }

    [Test]
    public async Task Handle_StaffWithReadOnly_ThrowsForbiddenAndDoesNotAddOrder()
    {
        var warehouse = new Entities.Warehouse { Id = 1, Name = "Main" };
        _warehouseRepository.Setup(r => r.GetByUidAsync(warehouse.Uid)).ReturnsAsync(warehouse);
        var handler = new OrderCreateCommandHandler(_orderRepository.Object, _warehouseRepository.Object,
            TestAccess.Staff(5, (1, WarehousePermission.Read)));

        var act = () => handler.Handle(new OrderCreateCommand(OrderType.Incoming, warehouse.Uid), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
        _orderRepository.Verify(r => r.AddAsync(It.IsAny<Entities.Order>()), Times.Never);
    }

    [Test]
    public async Task Handle_StaffWithoutPermission_ThrowsNotFound()
    {
        var warehouse = new Entities.Warehouse { Id = 1, Name = "Main" };
        _warehouseRepository.Setup(r => r.GetByUidAsync(warehouse.Uid)).ReturnsAsync(warehouse);
        var handler = new OrderCreateCommandHandler(_orderRepository.Object, _warehouseRepository.Object,
            TestAccess.Staff(5, (2, WarehousePermission.Write)));

        var act = () => handler.Handle(new OrderCreateCommand(OrderType.Incoming, warehouse.Uid), CancellationToken.None);

        await act.Should().ThrowAsync<Ardalis.GuardClauses.NotFoundException>();
    }

    [Test]
    public async Task Handle_StaffWithWrite_AddsOrder()
    {
        var warehouse = new Entities.Warehouse { Id = 1, Name = "Main" };
        _warehouseRepository.Setup(r => r.GetByUidAsync(warehouse.Uid)).ReturnsAsync(warehouse);
        var handler = new OrderCreateCommandHandler(_orderRepository.Object, _warehouseRepository.Object,
            TestAccess.Staff(5, (1, WarehousePermission.Write)));

        await handler.Handle(new OrderCreateCommand(OrderType.Incoming, warehouse.Uid), CancellationToken.None);

        _orderRepository.Verify(r => r.AddAsync(It.IsAny<Entities.Order>()), Times.Once);
    }

    [Test]
    public async Task Handle_TransferWithWriteOnSourceOnly_ThrowsForbiddenAndDoesNotAddOrder()
    {
        var (source, destination) = SetupTransferWarehouses();
        var handler = new OrderCreateCommandHandler(_orderRepository.Object, _warehouseRepository.Object,
            TestAccess.Staff(5, (source.Id, WarehousePermission.Write), (destination.Id, WarehousePermission.Read)));

        var act = () => handler.Handle(new OrderCreateCommand(OrderType.Transfer, source.Uid, destination.Uid), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>()
            .WithMessage("You need write access to both warehouses of this transfer.");
        _orderRepository.Verify(r => r.AddAsync(It.IsAny<Entities.Order>()), Times.Never);
    }

    [Test]
    public async Task Handle_TransferToUnreadableDestination_ThrowsNotFound()
    {
        var (source, destination) = SetupTransferWarehouses();
        var handler = new OrderCreateCommandHandler(_orderRepository.Object, _warehouseRepository.Object,
            TestAccess.Staff(5, (source.Id, WarehousePermission.Write)));

        var act = () => handler.Handle(new OrderCreateCommand(OrderType.Transfer, source.Uid, destination.Uid), CancellationToken.None);

        await act.Should().ThrowAsync<Ardalis.GuardClauses.NotFoundException>();
        _orderRepository.Verify(r => r.AddAsync(It.IsAny<Entities.Order>()), Times.Never);
    }

    [Test]
    public async Task Handle_TransferToUnknownDestination_ThrowsNotFound()
    {
        var (source, _) = SetupTransferWarehouses();

        var act = () => _handler.Handle(new OrderCreateCommand(OrderType.Transfer, source.Uid, Guid.NewGuid()), CancellationToken.None);

        await act.Should().ThrowAsync<Ardalis.GuardClauses.NotFoundException>();
        _orderRepository.Verify(r => r.AddAsync(It.IsAny<Entities.Order>()), Times.Never);
    }

    [Test]
    public async Task Handle_TransferWithWriteOnBoth_AddsOrderWithDestination()
    {
        var (source, destination) = SetupTransferWarehouses();
        Entities.Order? added = null;
        _orderRepository.Setup(r => r.AddAsync(It.IsAny<Entities.Order>())).Callback<Entities.Order>(o => added = o);
        var handler = new OrderCreateCommandHandler(_orderRepository.Object, _warehouseRepository.Object,
            TestAccess.Staff(5, (source.Id, WarehousePermission.Write), (destination.Id, WarehousePermission.Write)));

        await handler.Handle(new OrderCreateCommand(OrderType.Transfer, source.Uid, destination.Uid), CancellationToken.None);

        added!.Type.Should().Be(OrderType.Transfer);
        added.Warehouse.Should().BeSameAs(source);
        added.DestinationWarehouse.Should().BeSameAs(destination);
        added.DestinationWarehouseId.Should().Be(destination.Id);
    }

    private (Entities.Warehouse Source, Entities.Warehouse Destination) SetupTransferWarehouses()
    {
        var source = new Entities.Warehouse { Id = 1, Name = "Main" };
        var destination = new Entities.Warehouse { Id = 2, Name = "East" };
        _warehouseRepository.Setup(r => r.GetByUidAsync(source.Uid)).ReturnsAsync(source);
        _warehouseRepository.Setup(r => r.GetByUidAsync(destination.Uid)).ReturnsAsync(destination);
        return (source, destination);
    }
}
