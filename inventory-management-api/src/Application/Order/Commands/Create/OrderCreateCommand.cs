using Inventory_Management.Domain.Enums;

namespace Microsoft.Extensions.DependencyInjection.Order.Commands.Create;

public class OrderCreateCommand : IRequest<Guid>
{
    public OrderType Type { get; set; }
    public Guid WarehouseUid { get; set; }
    // Transfers only: the warehouse the stock goes to. WarehouseUid is where it comes from.
    public Guid? DestinationWarehouseUid { get; set; }

    public OrderCreateCommand(OrderType type, Guid warehouseUid, Guid? destinationWarehouseUid = null)
    {
        Type = type;
        WarehouseUid = warehouseUid;
        DestinationWarehouseUid = destinationWarehouseUid;
    }
}
