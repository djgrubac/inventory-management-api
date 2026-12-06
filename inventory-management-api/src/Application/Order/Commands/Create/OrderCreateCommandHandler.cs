using Inventory_Management.Application.Common.Exceptions;
using Inventory_Management.Application.Common.Interfaces;
using Inventory_Management.Application.Common.Security;
using Inventory_Management.Domain.Enums;
using InventoryManagement.Core.Interfaces;
using Entities = Inventory_Management.Domain.Entities;

namespace Microsoft.Extensions.DependencyInjection.Order.Commands.Create;

public class OrderCreateCommandHandler : IRequestHandler<OrderCreateCommand, Guid>
{
    private readonly IOrderRepository _orderRepository;
    private readonly IBaseRepository<Entities.Warehouse> _warehouseRepository;
    private readonly ICurrentUserAccess _access;

    public OrderCreateCommandHandler(
        IOrderRepository orderRepository,
        IBaseRepository<Entities.Warehouse> warehouseRepository,
        ICurrentUserAccess access)
    {
        _orderRepository = orderRepository;
        _warehouseRepository = warehouseRepository;
        _access = access;
    }

    public async Task<Guid> Handle(OrderCreateCommand request, CancellationToken cancellationToken)
    {
        // Validate warehouse exists
        var warehouse = await _warehouseRepository.GetByUidAsync(request.WarehouseUid);
        if (warehouse == null)
        {
            throw new ArgumentException($"Warehouse with UID {request.WarehouseUid} not found.");
        }

        Entities.Warehouse? destination = null;
        if (request.DestinationWarehouseUid is { } destinationUid)
        {
            destination = await _warehouseRepository.GetByUidAsync(destinationUid)
                ?? throw new NotFoundException(destinationUid.ToString(), "Warehouse");
        }

        if (destination == null)
        {
            _access.EnsureCanWrite(warehouse.Id, request.WarehouseUid.ToString(), "Warehouse");
        }
        else
        {
            // Both warehouses must be visible; a hidden one behaves as if it didn't exist.
            _access.EnsureCanRead(warehouse.Id, request.WarehouseUid.ToString(), "Warehouse");
            _access.EnsureCanRead(destination.Id, destination.Uid.ToString(), "Warehouse");
            if (!_access.CanWrite(warehouse.Id) || !_access.CanWrite(destination.Id))
                throw new ForbiddenAccessException(OrderAccessExtensions.TransferWriteRefused);
        }

        // Create new order
        var order = new Entities.Order
        {
            Uid = Guid.NewGuid(),
            Type = request.Type,
            Status = OrderStatus.Pending, // Assuming initial status
            Warehouse = warehouse,
            DestinationWarehouse = destination,
            DestinationWarehouseId = destination?.Id,
            TotalPrice = 0m, // Will be calculated when items are added
            Items = new List<Entities.OrderItem>(),
            Created = DateTimeOffset.UtcNow
        };

        await _orderRepository.AddAsync(order);

        return order.Uid;
    }
}
