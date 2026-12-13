using Inventory_Management.Application.Common.Models;

namespace Microsoft.Extensions.DependencyInjection.Product.Queries.GetCollection;

public class GetProductsResult
{
    public List<ProductDTO> Products { get; set; } = new();
    public int PageNumber { get; set; }
    public int PageSize { get; set; }
    public int TotalPages { get; set; }
    public int TotalCount { get; set; }
}
