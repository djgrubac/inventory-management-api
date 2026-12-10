namespace Inventory_Management.Domain.Enums;

public enum OrderType
{
    Incoming = 1,
    Outgoing = 2,
    // Moves stock from the order's warehouse to its destination warehouse.
    Transfer = 3
}
