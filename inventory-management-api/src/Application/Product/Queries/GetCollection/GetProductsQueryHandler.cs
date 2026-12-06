using Inventory_Management.Application.Common.Interfaces;
using Inventory_Management.Application.Common.Models;
using Inventory_Management.Application.Common.Security;
using InventoryManagement.Core.Interfaces;
using Entities = Inventory_Management.Domain.Entities;

namespace Microsoft.Extensions.DependencyInjection.Product.Queries.GetCollection;

public class GetProductsQueryHandler:IRequestHandler<GetProductsQuery,IEnumerable<ProductDTO>>
{
    private readonly IBaseRepository<Entities.Product> _productRepository;
    private readonly IStockRepository _stockRepository;
    private readonly ICurrentUserAccess _access;

    public GetProductsQueryHandler(
        IBaseRepository<Entities.Product> productRepository,
        IStockRepository stockRepository,
        ICurrentUserAccess access)
    {
        _productRepository = productRepository;
        _stockRepository = stockRepository;
        _access = access;
    }
    
    public async Task<IEnumerable<ProductDTO>> Handle(GetProductsQuery request, CancellationToken cancellationToken)
    {
        var products = await _productRepository.GetAllAsync();
        // Only warehouses the caller can read count, so the total doesn't reveal stock they can't see.
        var totals = await _stockRepository.GetTotalsByProductAsync(
            _access.IsAdministrator ? null : _access.ReadableWarehouseIds(), cancellationToken: cancellationToken);

        return products.Select(product=> new ProductDTO
        {
            Uid = product.Uid,
            Name = product.Name,
            CategoryUid = product.Category.Uid,
            Price = product.Price,
            StockQuantity = totals.GetValueOrDefault(product.Id),
            Description = product.Description
        }).ToList();
    }
}
