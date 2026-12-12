using Inventory_Management.Application.Common.Interfaces;
using Inventory_Management.Application.Common.Models;
using Inventory_Management.Application.Common.Security;
using InventoryManagement.Core.Interfaces;
using Entities = Inventory_Management.Domain.Entities;

namespace Microsoft.Extensions.DependencyInjection.Order.Queries.GetCollection;

public class GetOrdersQueryHandler : IRequestHandler<GetOrdersQuery, GetOrdersResult>
{
    private readonly IOrderRepository _orderRepository;
    private readonly IBaseRepository<Entities.Warehouse> _warehouseRepository;
    private readonly ICurrentUserAccess _access;

    public GetOrdersQueryHandler(
        IOrderRepository orderRepository,
        IBaseRepository<Entities.Warehouse> warehouseRepository,
        ICurrentUserAccess access)
    {
        _orderRepository = orderRepository;
        _warehouseRepository = warehouseRepository;
        _access = access;
    }

    public async Task<GetOrdersResult> Handle(GetOrdersQuery request, CancellationToken cancellationToken)
    {
        var query = _orderRepository.Query().WhereReadable(_access);

        // A warehouse's orders include transfers into it. Resolve the id first: an OR on the Uids of
        // two joined warehouses can't use an index on Orders, while an OR on its own columns can.
        if (request.WarehouseUid.HasValue)
        {
            var warehouse = await _warehouseRepository.GetByUidAsync(request.WarehouseUid.Value);
            if (warehouse == null)
                return new GetOrdersResult { Orders = [], PageNumber = request.PageNumber, PageSize = request.PageSize };

            query = query.Where(o => o.WarehouseId == warehouse.Id || o.DestinationWarehouseId == warehouse.Id);
        }

        if (request.Type.HasValue)
            query = query.Where(o => o.Type == request.Type.Value);

        if (request.Status.HasValue)
            query = query.Where(o => o.Status == request.Status.Value);

        // Newest first; Id breaks ties so paging is stable.
        query = query.OrderByDescending(o => o.Created).ThenByDescending(o => o.Id);

        var orders = await PaginatedList<OrderDTO>
            .CreateAsync(query.Select(OrderDTO.Projection), request.PageNumber, request.PageSize, cancellationToken);

        return new GetOrdersResult
        {
            Orders = orders.Items.ToList(),
            PageNumber = request.PageNumber,
            PageSize = request.PageSize,
            TotalCount = orders.TotalCount,
            TotalPages = orders.TotalPages
        };
    }
}
