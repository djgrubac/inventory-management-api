using Inventory_Management.Application.Common.Interfaces;
using Inventory_Management.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Inventory_Management.Infrastructure.Data;

public class StockMovementRepository : IStockMovementRepository
{
    private readonly ApplicationDbContext _context;

    public StockMovementRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public IQueryable<StockMovement> Query() => _context.StockMovements.AsNoTracking();

    public Task<bool> AnyForProductAsync(int productId, CancellationToken cancellationToken = default) =>
        _context.StockMovements.AnyAsync(m => m.ProductId == productId, cancellationToken);
}
