using Inventory_Management.Application.Common.Exceptions;
using Inventory_Management.Application.Common.Interfaces;
using Inventory_Management.Application.Common.Models;
using Inventory_Management.Domain.Entities;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Inventory_Management.Infrastructure.Data;

public class StockLedger : IStockLedger
{
    private const string SequenceIndex = "IX_StockMovements_ProductId_WarehouseId_Sequence";
    private const string StockRowIndex = "IX_Stocks_WarehouseId_ProductId";

    private readonly ApplicationDbContext _context;
    private readonly IUser _user;
    private readonly TimeProvider _time;

    public StockLedger(ApplicationDbContext context, IUser user, TimeProvider time)
    {
        _context = context;
        _user = user;
        _time = time;
    }

    public async Task<int> GetBalanceAsync(int productId, int warehouseId, CancellationToken cancellationToken)
    {
        var stock = await FindStockAsync(productId, warehouseId, cancellationToken);
        return stock?.Quantity ?? 0;
    }

    public async Task PostAsync(StockPosting posting, CancellationToken cancellationToken)
    {
        if (posting.Quantity == 0)
            throw new ArgumentException("A stock movement can't be zero.", nameof(posting));

        var stock = await FindStockAsync(posting.ProductId, posting.WarehouseId, cancellationToken);
        if (stock == null)
        {
            stock = new Stock { ProductId = posting.ProductId, WarehouseId = posting.WarehouseId };
            _context.Stocks.Add(stock);
        }

        var balance = stock.Quantity + posting.Quantity;
        if (balance < 0)
        {
            var productName = await _context.Products
                .Where(p => p.Id == posting.ProductId)
                .Select(p => p.Name)
                .FirstOrDefaultAsync(cancellationToken);
            throw new ValidationException("Items",
                $"Insufficient stock for {productName}: {stock.Quantity} available, {-posting.Quantity} required.");
        }

        stock.Quantity = balance;
        stock.LastMovementSequence++;

        _context.StockMovements.Add(new StockMovement
        {
            ProductId = posting.ProductId,
            WarehouseId = posting.WarehouseId,
            Sequence = stock.LastMovementSequence,
            Quantity = posting.Quantity,
            Type = posting.Type,
            BalanceAfter = balance,
            OccurredAt = _time.GetUtcNow(),
            CreatedBy = _user.Id,
            OrderId = posting.OrderId,
            Reason = posting.Reason,
            Note = posting.Note
        });
    }

    public async Task CommitAsync(Func<CancellationToken, Task> stage, CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            await stage(cancellationToken);
            try
            {
                await _context.SaveChangesAsync(cancellationToken);
                return;
            }
            catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || IsStockCollision(ex))
            {
                // Another request saved a movement for the same stock, created the same stock row,
                // or changed an order we read, after we read it. Start over from fresh data once;
                // if it happens again, let the caller try later.
                _context.ChangeTracker.Clear();
                if (attempt == 2)
                    throw new ConflictException("Stock changed at the same time. Please try again.");
            }
        }
    }

    // Stock staged earlier in this unit of work first, so several postings to one stock add up.
    private async Task<Stock?> FindStockAsync(int productId, int warehouseId, CancellationToken cancellationToken) =>
        _context.Stocks.Local.FirstOrDefault(s => s.ProductId == productId && s.WarehouseId == warehouseId)
        ?? await _context.Stocks.FirstOrDefaultAsync(s => s.ProductId == productId && s.WarehouseId == warehouseId, cancellationToken);

    // A unique clash on the movement sequence, or on the one-row-per-stock index when two requests
    // create the same stock row (EF inserts movements first today, so that one is the fallback).
    private static bool IsStockCollision(DbUpdateException ex) => ex.InnerException switch
    {
        PostgresException pg => pg.SqlState == PostgresErrorCodes.UniqueViolation &&
                                pg.ConstraintName is SequenceIndex or StockRowIndex,
        SqliteException sqlite => sqlite.SqliteExtendedErrorCode == 2067 &&
                                  (sqlite.Message.Contains("StockMovements.Sequence") ||
                                   sqlite.Message.Contains("Stocks.WarehouseId, Stocks.ProductId")),
        _ => false
    };
}
