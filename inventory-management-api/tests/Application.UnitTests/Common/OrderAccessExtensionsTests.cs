using Ardalis.GuardClauses;
using Inventory_Management.Application.Common.Exceptions;
using Inventory_Management.Application.Common.Security;
using Inventory_Management.Domain.Enums;
using Entities = Inventory_Management.Domain.Entities;

namespace Inventory_Management.Application.UnitTests.Common;

public class OrderAccessExtensionsTests
{
    private const int Source = 7, Destination = 8, Elsewhere = 9;

    private static Entities.Order Transfer() =>
        new() { Id = 1, Type = OrderType.Transfer, WarehouseId = Source, DestinationWarehouseId = Destination };

    private static Entities.Order Incoming() =>
        new() { Id = 2, Type = OrderType.Incoming, WarehouseId = Source };

    [Test]
    public void CanReadOrder_DestinationOnlyReadable_IsTrue()
    {
        TestAccess.Staff(5, (Destination, WarehousePermission.Read)).CanReadOrder(Transfer()).Should().BeTrue();
    }

    [Test]
    public void CanReadOrder_NeitherWarehouseReadable_IsFalse()
    {
        TestAccess.Staff(5, (Elsewhere, WarehousePermission.Write)).CanReadOrder(Transfer()).Should().BeFalse();
    }

    [Test]
    public void EnsureCanReadOrder_NeitherWarehouseReadable_ThrowsNotFound()
    {
        var order = Transfer();

        var act = () => TestAccess.Staff(5, (Elsewhere, WarehousePermission.Write)).EnsureCanReadOrder(order);

        act.Should().Throw<NotFoundException>();
    }

    [Test]
    public void WhereReadable_KeepsTransfersReadableFromEitherSide()
    {
        var orders = new[] { Transfer(), Incoming() }.AsQueryable();

        orders.WhereReadable(TestAccess.Staff(5, (Destination, WarehousePermission.Read)))
            .Select(o => o.Id).Should().Equal(1);
        orders.WhereReadable(TestAccess.Staff(5, (Elsewhere, WarehousePermission.Read)))
            .Should().BeEmpty();
        orders.WhereReadable(TestAccess.Administrator()).Should().HaveCount(2);
    }

    [Test]
    public void EnsureCanWriteOrder_TransferWithReadOnlyDestination_ThrowsTransferMessage()
    {
        var access = TestAccess.Staff(5, (Source, WarehousePermission.Write), (Destination, WarehousePermission.Read));

        var act = () => access.EnsureCanWriteOrder(Transfer());

        act.Should().Throw<ForbiddenAccessException>()
            .WithMessage("You need write access to both warehouses of this transfer.");
    }

    [Test]
    public void EnsureCanWriteOrder_TransferWithWriteOnBoth_Passes()
    {
        var access = TestAccess.Staff(5, (Source, WarehousePermission.Write), (Destination, WarehousePermission.Write));

        var act = () => access.EnsureCanWriteOrder(Transfer());

        act.Should().NotThrow();
    }

    [Test]
    public void EnsureCanWriteOrder_ReadOnlyIncoming_KeepsWarehouseMessage()
    {
        var access = TestAccess.Staff(5, (Source, WarehousePermission.Read));

        var act = () => access.EnsureCanWriteOrder(Incoming());

        act.Should().Throw<ForbiddenAccessException>().WithMessage("You have read-only access to this warehouse.");
    }
}
