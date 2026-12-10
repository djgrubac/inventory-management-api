using ValidationException = Inventory_Management.Application.Common.Exceptions.ValidationException;
using Inventory_Management.Application.Common.Interfaces;
using InventoryManagement.Core.Interfaces;
using Entities = Inventory_Management.Domain.Entities;

namespace Microsoft.Extensions.DependencyInjection.Product.Commands.Delete;

public class ProductDeleteCommandHandler:IRequestHandler<ProductDeleteCommand>
{
    private readonly IBaseRepository<Entities.Product> _productRepository;
    private readonly IOrderItemRepository _orderItemRepository;
    private readonly IStockMovementRepository _movementRepository;

    public ProductDeleteCommandHandler(
        IBaseRepository<Entities.Product> productRepository,
        IOrderItemRepository orderItemRepository,
        IStockMovementRepository movementRepository)
    {
        _productRepository = productRepository;
        _orderItemRepository = orderItemRepository;
        _movementRepository = movementRepository;
    }

    public async Task Handle(ProductDeleteCommand request, CancellationToken cancellationToken)
    {
        var product = await _productRepository.GetByUidAsync(request.Uid);
        if (product == null)
        {
            throw new KeyNotFoundException($"Product with Uid {request.Uid} not found.");
        }

        // Order lines and stock movements are history and their FKs are Restrict, so refuse up front
        // instead of surfacing a DbUpdateException. Any stock on hand has movements, so this covers it too.
        if (await _orderItemRepository.AnyForProductAsync(product.Id, cancellationToken))
        {
            throw new ValidationException(nameof(request.Uid), "Product cannot be deleted because it appears on one or more orders.");
        }

        if (await _movementRepository.AnyForProductAsync(product.Id, cancellationToken))
        {
            throw new ValidationException(nameof(request.Uid), "This product has stock history and can't be deleted.");
        }

        await _productRepository.DeleteAsync(request.Uid);
    }
}
