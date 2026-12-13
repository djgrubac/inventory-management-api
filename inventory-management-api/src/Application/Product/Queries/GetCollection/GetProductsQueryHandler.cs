using Inventory_Management.Application.Common.Interfaces;
using Inventory_Management.Application.Common.Models;
using Inventory_Management.Application.Common.Security;

namespace Microsoft.Extensions.DependencyInjection.Product.Queries.GetCollection;

public class GetProductsQueryHandler : IRequestHandler<GetProductsQuery, GetProductsResult>
{
    private readonly IProductRepository _productRepository;
    private readonly IStockRepository _stockRepository;
    private readonly ICurrentUserAccess _access;

    public GetProductsQueryHandler(
        IProductRepository productRepository,
        IStockRepository stockRepository,
        ICurrentUserAccess access)
    {
        _productRepository = productRepository;
        _stockRepository = stockRepository;
        _access = access;
    }

    public async Task<GetProductsResult> Handle(GetProductsQuery request, CancellationToken cancellationToken)
    {
        // Only warehouses the caller can read count, so the total doesn't reveal stock they can't see.
        var stocks = _stockRepository.Query();
        if (!_access.IsAdministrator)
        {
            var warehouseIds = _access.ReadableWarehouseIds();
            stocks = stocks.Where(s => warehouseIds.Contains(s.WarehouseId));
        }

        // One query: the total is a subquery, so the stock filter and the page's totals share it.
        var rows = _productRepository.Query().Select(p => new
        {
            Product = p,
            Total = stocks.Where(s => s.ProductId == p.Id).Sum(s => s.Quantity)
        });

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            // ToLower on both sides so it's case-insensitive on Postgres and SQLite alike.
            var search = request.Search.Trim().ToLower();
            rows = rows.Where(r => (r.Product.Name != null && r.Product.Name.ToLower().Contains(search)) ||
                                   (r.Product.Description != null && r.Product.Description.ToLower().Contains(search)));
        }

        if (request.CategoryUid.HasValue)
            rows = rows.Where(r => r.Product.Category.Uid == request.CategoryUid.Value);

        if (request.MaxStockQuantity.HasValue)
            rows = rows.Where(r => r.Total <= request.MaxStockQuantity.Value);

        // Paging needs a deterministic order, otherwise rows can repeat or go missing between pages.
        var products = rows
            .OrderBy(r => r.Product.Name).ThenBy(r => r.Product.Id)
            .Select(r => new ProductDTO
            {
                Uid = r.Product.Uid,
                Name = r.Product.Name,
                CategoryUid = r.Product.Category.Uid,
                Price = r.Product.Price,
                StockQuantity = r.Total,
                Description = r.Product.Description
            });

        var page = await PaginatedList<ProductDTO>
            .CreateAsync(products, request.PageNumber, request.PageSize, cancellationToken);

        return new GetProductsResult
        {
            Products = page.Items.ToList(),
            PageNumber = request.PageNumber,
            PageSize = request.PageSize,
            TotalCount = page.TotalCount,
            TotalPages = page.TotalPages
        };
    }
}
