using Inventory_Management.Application.Common.Exceptions;
using Inventory_Management.Application.Common.Interfaces;
using Inventory_Management.Domain.Entities;

namespace Inventory_Management.Application.Common.Security;

// Who may see and change an order. A transfer touches two warehouses: it can be seen from
// either of them, and changing it needs write access to both.
public static class OrderAccessExtensions
{
    public const string TransferWriteRefused = "You need write access to both warehouses of this transfer.";

    public static bool CanReadOrder(this ICurrentUserAccess access, Order order) =>
        access.CanRead(order.WarehouseId) ||
        (order.DestinationWarehouseId is { } destinationId && access.CanRead(destinationId));

    // An order the caller can't read looks the same as a missing one.
    public static void EnsureCanReadOrder(this ICurrentUserAccess access, Order order)
    {
        if (!access.CanReadOrder(order))
            throw new NotFoundException(order.Uid.ToString(), "Order");
    }

    public static void EnsureCanWriteOrder(this ICurrentUserAccess access, Order order)
    {
        access.EnsureCanReadOrder(order);

        if (order.DestinationWarehouseId is { } destinationId)
        {
            if (!access.CanWrite(order.WarehouseId) || !access.CanWrite(destinationId))
                throw new ForbiddenAccessException(TransferWriteRefused);
        }
        else if (!access.CanWrite(order.WarehouseId))
        {
            throw new ForbiddenAccessException("You have read-only access to this warehouse.");
        }
    }

    public static IQueryable<Order> WhereReadable(this IQueryable<Order> orders, ICurrentUserAccess access)
    {
        if (access.IsAdministrator)
            return orders;

        var warehouseIds = access.ReadableWarehouseIds();
        return orders.Where(o => warehouseIds.Contains(o.WarehouseId) ||
                                 (o.DestinationWarehouseId != null && warehouseIds.Contains(o.DestinationWarehouseId.Value)));
    }
}
