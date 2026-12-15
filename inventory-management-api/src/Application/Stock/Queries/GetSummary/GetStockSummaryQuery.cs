using Inventory_Management.Application.Common.Models;

namespace Microsoft.Extensions.DependencyInjection.WarehouseStock.Queries.GetSummary;

// Stock quantity and value per warehouse the caller can read, or only the filtered one.
public class GetStockSummaryQuery : IRequest<List<WarehouseStockSummaryDTO>>
{
    public Guid? WarehouseUid { get; set; }
}
