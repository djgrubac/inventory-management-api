using Inventory_Management.Application.Common.Exceptions;
using Inventory_Management.Application.Common.Interfaces;
using Inventory_Management.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Inventory_Management.Infrastructure.Data;

public class OrderRepository : IOrderRepository
{
    private readonly ApplicationDbContext _context;

    public OrderRepository(ApplicationDbContext context)
    {
        _context = context;
    }
    public IQueryable<Order> Query()
    {
        return _context.Orders.AsNoTracking();
    }

    public async Task<Order?> GetByUidAsync(Guid uid)
    {
        return await _context.Orders
            .Include(o => o.Warehouse)
            .Include(o => o.DestinationWarehouse)
            .Include(o => o.Items)
            .ThenInclude(i => i.Product)
            .FirstOrDefaultAsync(o => o.Uid == uid);

    }

    public async Task<Order?> GetByIdAsync(int id)
    {
        return await _context.Orders
            .Include(o => o.Warehouse)
            .Include(o => o.DestinationWarehouse)
            .Include(o => o.Items)
                .ThenInclude(i => i.Product)
            .FirstOrDefaultAsync(o => o.Id == id);
    }

    public async Task<IEnumerable<Order>> GetAllAsync()
    {
        return await _context.Orders
            .Include(o => o.Warehouse)
            .Include(o => o.DestinationWarehouse)
            .Include(o => o.Items)
                .ThenInclude(i => i.Product)
            .ToListAsync();
    }

    public async Task<IEnumerable<Order>> GetByWarehouseUidAsync(Guid warehouseUid)
    {
        return await _context.Orders
            .Include(o => o.Warehouse)
            .Include(o => o.DestinationWarehouse)
            .Include(o => o.Items)
                .ThenInclude(i => i.Product)
            .Where(o => o.Warehouse.Uid == warehouseUid ||
                        (o.DestinationWarehouse != null && o.DestinationWarehouse.Uid == warehouseUid))
            .ToListAsync();
    }

    public async Task AddAsync(Order order)
    {
        await _context.Orders.AddAsync(order);
        await _context.SaveChangesAsync();
    }

    public async Task UpdateAsync(Order order)
    {
        _context.Orders.Update(order);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            // Another request changed the order, or completed or cancelled it, after it was read.
            throw new ConflictException("The order changed at the same time. Please reload it and try again.");
        }
    }
}
