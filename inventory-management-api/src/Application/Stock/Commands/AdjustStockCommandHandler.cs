using Inventory_Management.Application.Common.Interfaces;
using Inventory_Management.Application.Common.Models;
using Inventory_Management.Application.Common.Security;
using Inventory_Management.Domain.Enums;
using InventoryManagement.Core.Interfaces;
using ValidationException = Inventory_Management.Application.Common.Exceptions.ValidationException;
using Entities = Inventory_Management.Domain.Entities;

namespace Microsoft.Extensions.DependencyInjection.WarehouseStock.Commands;

public class AdjustStockCommandHandler : IRequestHandler<AdjustStockCommand>
{
    private readonly IBaseRepository<Entities.Warehouse> _warehouseRepository;
    private readonly IBaseRepository<Entities.Product> _productRepository;
    private readonly IStockLedger _ledger;
    private readonly ICurrentUserAccess _access;

    public AdjustStockCommandHandler(
        IBaseRepository<Entities.Warehouse> warehouseRepository,
        IBaseRepository<Entities.Product> productRepository,
        IStockLedger ledger,
        ICurrentUserAccess access)
    {
        _warehouseRepository = warehouseRepository;
        _productRepository = productRepository;
        _ledger = ledger;
        _access = access;
    }

    public Task Handle(AdjustStockCommand request, CancellationToken cancellationToken) =>
        _ledger.CommitAsync(async ct =>
        {
            var warehouse = await _warehouseRepository.GetByUidAsync(request.WarehouseUid)
                            ?? throw new NotFoundException(request.WarehouseUid.ToString(), "Warehouse");
            _access.EnsureCanWrite(warehouse.Id, request.WarehouseUid.ToString(), "Warehouse");

            var product = await _productRepository.GetByUidAsync(request.ProductUid)
                          ?? throw new NotFoundException(request.ProductUid.ToString(), "Product");

            var balance = await _ledger.GetBalanceAsync(product.Id, warehouse.Id, ct);
            var difference = request.CountedQuantity - balance;
            if (difference == 0)
                throw new ValidationException(nameof(request.CountedQuantity), "Quantity unchanged.");

            var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
            await _ledger.PostAsync(
                new StockPosting(product.Id, warehouse.Id, difference, StockMovementType.Adjustment, null, request.Reason, note), ct);
        }, cancellationToken);
}
