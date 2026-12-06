using ValidationException = Inventory_Management.Application.Common.Exceptions.ValidationException;
using Inventory_Management.Application.Common.Interfaces;
using Inventory_Management.Application.Common.Models;
using Inventory_Management.Application.Common.Security;
using Inventory_Management.Domain.Enums;
using Entities = Inventory_Management.Domain.Entities;


namespace Microsoft.Extensions.DependencyInjection.Order.Commands.ChangeStatus;

public class ChangeOrderStatusCommandHandler : IRequestHandler<ChangeOrderStatusCommand>
{
    private readonly IOrderRepository _orderRepository;
    private readonly IStockLedger _ledger;
    private readonly ICurrentUserAccess _access;

    public ChangeOrderStatusCommandHandler(
        IOrderRepository orderRepository,
        IStockLedger ledger,
        ICurrentUserAccess access)
    {
        _orderRepository = orderRepository;
        _ledger = ledger;
        _access = access;
    }

    // The status change and every line's stock movement are saved together, or not at all.
    // On a retry the order is read again, so an order completed meanwhile is refused as terminal.
    public Task Handle(ChangeOrderStatusCommand request, CancellationToken ct) =>
        _ledger.CommitAsync(async token =>
        {
            var order = await _orderRepository.GetByUidAsync(request.OrderUid)
                ?? throw new NotFoundException(request.OrderUid.ToString(), "Order");
            _access.EnsureCanWriteOrder(order);

            // Completed and cancelled orders are terminal
            if (order.Status is OrderStatus.Completed or OrderStatus.Cancelled)
                throw new ValidationException(nameof(request.NewStatus), $"A {order.Status} order cannot be changed.");

            if (request.NewStatus == OrderStatus.Completed)
            {
                if (!order.Items.Any())
                    throw new ValidationException(nameof(request.NewStatus), "Cannot complete an empty order.");

                await PostLinesAsync(order, token);
            }

            order.Status = request.NewStatus;
        }, ct);

    // The ledger refuses any line that would take stock below zero, before anything is saved.
    private async Task PostLinesAsync(Entities.Order order, CancellationToken ct)
    {
        foreach (var item in order.Items)
        {
            switch (order.Type)
            {
                case OrderType.Incoming:
                    await _ledger.PostAsync(new StockPosting(item.ProductId, order.WarehouseId, item.Quantity, StockMovementType.Receipt, order.Id), ct);
                    break;
                case OrderType.Outgoing:
                    await _ledger.PostAsync(new StockPosting(item.ProductId, order.WarehouseId, -item.Quantity, StockMovementType.Dispatch, order.Id), ct);
                    break;
                case OrderType.Transfer:
                    await _ledger.PostAsync(new StockPosting(item.ProductId, order.WarehouseId, -item.Quantity, StockMovementType.TransferOut, order.Id), ct);
                    await _ledger.PostAsync(new StockPosting(item.ProductId, order.DestinationWarehouseId!.Value, item.Quantity, StockMovementType.TransferIn, order.Id), ct);
                    break;
                default:
                    throw new InvalidOperationException($"Order type {order.Type} has no stock movements.");
            }
        }
    }
}
