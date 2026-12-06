using Inventory_Management.Domain.Enums;

namespace Inventory_Management.Application.Common.Models;

// One stock change to stage with IStockLedger.PostAsync. Quantity is signed: positive adds stock.
public record StockPosting(
    int ProductId,
    int WarehouseId,
    int Quantity,
    StockMovementType Type,
    int? OrderId = null,
    AdjustmentReason? Reason = null,
    string? Note = null);
