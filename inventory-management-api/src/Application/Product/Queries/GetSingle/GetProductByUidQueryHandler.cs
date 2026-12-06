using Inventory_Management.Application.Common.Interfaces;
using Inventory_Management.Application.Common.Models;
using Inventory_Management.Application.Common.Security;
using InventoryManagement.Core.Interfaces;
using Entities = Inventory_Management.Domain.Entities;

namespace Microsoft.Extensions.DependencyInjection.Product.Queries.GetSingle;

public class GetProductByUidQueryHandler:IRequestHandler<GetProductByUidQuery, ProductDTO?>
{
    private readonly IBaseRepository<Entities.Product> _productRepository;
    private readonly IStockRepository _stockRepository;
    private readonly ICurrentUserAccess _access;

    public GetProductByUidQueryHandler(
        IBaseRepository<Entities.Product> productRepository,
        IStockRepository stockRepository,
        ICurrentUserAccess access)
    {
        _productRepository = productRepository;
        _stockRepository = stockRepository;
        _access = access;
    }
    
    public async Task<ProductDTO?> Handle(GetProductByUidQuery request, CancellationToken cancellationToken)
    {
        var product = await _productRepository.GetByUidAsync(request.Uid);
        if(product == null)
            return null;

        // Only warehouses the caller can read count, so the total doesn't reveal stock they can't see.
        var totals = await _stockRepository.GetTotalsByProductAsync(
            _access.IsAdministrator ? null : _access.ReadableWarehouseIds(), product.Id, cancellationToken);

        return new ProductDTO
        {
            Uid = product.Uid,
            Name = product.Name,
            CategoryUid = product.Category.Uid,
            Price = product.Price,
            StockQuantity = totals.GetValueOrDefault(product.Id),
            Description = product.Description
        };
    }
}
