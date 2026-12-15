using Inventory_Management.Application.Common.Interfaces;
using Inventory_Management.Application.Common.Models;
using Inventory_Management.Application.Common.Security;
using InventoryManagement.Core.Interfaces;
using Entities = Inventory_Management.Domain.Entities;

namespace Microsoft.Extensions.DependencyInjection.WarehouseStock.Queries.GetSummary;

public class GetStockSummaryQueryHandler : IRequestHandler<GetStockSummaryQuery, List<WarehouseStockSummaryDTO>>
{
    private readonly IBaseRepository<Entities.Warehouse> _warehouseRepository;
    private readonly IStockRepository _stockRepository;
    private readonly ICurrentUserAccess _access;

    public GetStockSummaryQueryHandler(
        IBaseRepository<Entities.Warehouse> warehouseRepository,
        IStockRepository stockRepository,
        ICurrentUserAccess access)
    {
        _warehouseRepository = warehouseRepository;
        _stockRepository = stockRepository;
        _access = access;
    }

    public async Task<List<WarehouseStockSummaryDTO>> Handle(GetStockSummaryQuery request, CancellationToken cancellationToken)
    {
        // Warehouses are few, so they're filtered in memory as GetWarehousesQueryHandler does.
        // An unknown or unreadable warehouse filter matches nothing, like GET /api/stocks.
        var warehouses = (await _warehouseRepository.GetAllAsync())
            .Where(w => _access.CanRead(w.Id))
            .Where(w => request.WarehouseUid is not { } uid || w.Uid == uid)
            .ToList();
        if (warehouses.Count == 0)
            return [];

        var warehouseIds = warehouses.Select(w => w.Id).ToList();
        var totals = await _stockRepository.Query()
            .Where(s => warehouseIds.Contains(s.WarehouseId))
            .GroupBy(s => s.WarehouseId)
            .Select(g => new
            {
                WarehouseId = g.Key,
                Quantity = g.Sum(s => s.Quantity),
                Value = g.Sum(s => s.Quantity * s.Product.Price)
            })
            .ToDictionaryAsync(t => t.WarehouseId, cancellationToken);

        // A warehouse without stock rows still shows, with 0 and 0.
        return warehouses
            .OrderBy(w => w.Name)
            .Select(w => new WarehouseStockSummaryDTO
            {
                Warehouse = new WarehouseDTO { Uid = w.Uid, Name = w.Name },
                Quantity = totals.TryGetValue(w.Id, out var total) ? total.Quantity : 0,
                Value = total?.Value ?? 0m
            })
            .ToList();
    }
}
