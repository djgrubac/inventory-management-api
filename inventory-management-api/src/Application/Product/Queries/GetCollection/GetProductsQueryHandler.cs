using Inventory_Management.Application.Common.Interfaces;
using InventoryManagement.Core.Interfaces;
using Entities = Inventory_Management.Domain.Entities;

namespace Microsoft.Extensions.DependencyInjection.Product.Queries.GetCollection;

public class GetProductsQueryHandler : IRequestHandler<GetProductsQuery, GetProductsResult>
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

    // Replaced by the paged query in the next commit.
    public Task<GetProductsResult> Handle(GetProductsQuery request, CancellationToken cancellationToken) =>
        throw new NotImplementedException();
}
