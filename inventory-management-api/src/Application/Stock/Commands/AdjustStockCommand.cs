using Inventory_Management.Domain.Enums;

namespace Microsoft.Extensions.DependencyInjection.WarehouseStock.Commands;

// Someone counted what's on the shelf. The ledger records the difference from the current
// balance as an Adjustment, with the reason and an optional note.
public record AdjustStockCommand(
    Guid WarehouseUid,
    Guid ProductUid,
    int CountedQuantity,
    AdjustmentReason Reason,
    string? Note
) : IRequest;
