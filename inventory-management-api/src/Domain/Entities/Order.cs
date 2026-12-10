namespace Inventory_Management.Domain.Entities;

public class Order : BaseAuditableEntity
{
    public OrderStatus Status { get; set; }
    public OrderType Type { get; set; }
    public int WarehouseId { get; set; }
    public Warehouse Warehouse { get; set; } = null!;
    // Transfers only: where the stock goes. The order's warehouse is where it comes from.
    public int? DestinationWarehouseId { get; set; }
    public Warehouse? DestinationWarehouse { get; set; }
    public decimal TotalPrice { get; set; }
    public List<OrderItem> Items { get; set; } = new();
    // Bumped on every save that changes the order or its lines (see ApplicationDbContext); a
    // concurrency token, so a request that read an older version can't save over a newer one.
    public int Version { get; set; }
}
