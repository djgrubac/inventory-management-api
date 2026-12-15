using System.Linq.Expressions;
using Inventory_Management.Application.Common.Interfaces;
using Inventory_Management.Application.Common.Models;
using Inventory_Management.Application.Common.Security;
using Inventory_Management.Domain.Enums;
using InventoryManagement.Core.Interfaces;
using Entities = Inventory_Management.Domain.Entities;

namespace Microsoft.Extensions.DependencyInjection.WarehouseStock.Queries.GetMovements;

public class GetStockMovementsQueryHandler : IRequestHandler<GetStockMovementsQuery, GetStockMovementsResult>
{
    private readonly IStockMovementRepository _movementRepository;
    private readonly IBaseRepository<Entities.Product> _productRepository;
    private readonly IBaseRepository<Entities.Warehouse> _warehouseRepository;
    private readonly IAppUserRepository _userRepository;
    private readonly ICurrentUserAccess _access;

    public GetStockMovementsQueryHandler(
        IStockMovementRepository movementRepository,
        IBaseRepository<Entities.Product> productRepository,
        IBaseRepository<Entities.Warehouse> warehouseRepository,
        IAppUserRepository userRepository,
        ICurrentUserAccess access)
    {
        _movementRepository = movementRepository;
        _productRepository = productRepository;
        _warehouseRepository = warehouseRepository;
        _userRepository = userRepository;
        _access = access;
    }

    public async Task<GetStockMovementsResult> Handle(GetStockMovementsQuery request, CancellationToken cancellationToken)
    {
        // Without a product the scope is every product: the dashboard's feed, which has no balances.
        Entities.Product? product = null;
        if (request.ProductUid is { } productUid)
            product = await _productRepository.GetByUidAsync(productUid)
                ?? throw new NotFoundException(productUid.ToString(), "Product");

        // The scope: every movement the balances count, before any date or type filter.
        var scope = _movementRepository.Query();
        if (product != null)
            scope = scope.Where(m => m.ProductId == product.Id);
        if (request.WarehouseUid is { } warehouseUid)
        {
            var warehouse = await _warehouseRepository.GetByUidAsync(warehouseUid)
                ?? throw new NotFoundException(warehouseUid.ToString(), "Warehouse");
            _access.EnsureCanRead(warehouse.Id, warehouseUid.ToString(), "Warehouse");
            scope = scope.Where(m => m.WarehouseId == warehouse.Id);
        }
        else if (!_access.IsAdministrator)
        {
            var warehouseIds = _access.ReadableWarehouseIds();
            scope = scope.Where(m => warehouseIds.Contains(m.WarehouseId));
        }

        // Movements are stored in UTC and Npgsql refuses other offsets, so compare UTC instants
        // (the portal sends local midnights).
        var from = request.From?.ToUniversalTime();
        var to = request.To?.ToUniversalTime();

        int? openingBalance = null, closingBalance = null;
        if (product != null)
        {
            openingBalance = from is { } openingCutoff
                ? await scope.Where(m => m.OccurredAt < openingCutoff).SumAsync(m => m.Quantity, cancellationToken)
                : 0;
            closingBalance = to is { } closingCutoff
                ? await scope.Where(m => m.OccurredAt < closingCutoff).SumAsync(m => m.Quantity, cancellationToken)
                : await scope.SumAsync(m => m.Quantity, cancellationToken);
        }

        var rows = scope;
        if (from is { } rangeFrom)
            rows = rows.Where(m => m.OccurredAt >= rangeFrom);
        if (to is { } rangeTo)
            rows = rows.Where(m => m.OccurredAt < rangeTo);
        if (request.Type is { } type)
            rows = rows.Where(m => m.Type == type);

        var ordered = request.Sort == StockMovementSort.Newest
            ? rows.OrderByDescending(m => m.OccurredAt).ThenByDescending(m => m.Id)
            : rows.OrderBy(m => m.OccurredAt).ThenBy(m => m.Id);

        // Two projections, so the feed without a product never runs the per-row balance subquery.
        var projected = product != null ? ordered.Select(WithRunningBalance(scope)) : ordered.Select(WithoutRunningBalance);
        var page = await PaginatedList<StockMovementDTO>.CreateAsync(projected, request.PageNumber, request.PageSize, cancellationToken);

        await NameUsersAsync(page.Items, cancellationToken);

        return new GetStockMovementsResult
        {
            ProductUid = product?.Uid,
            ProductName = product == null ? null : product.Name ?? string.Empty,
            OpeningBalance = openingBalance,
            ClosingBalance = closingBalance,
            Movements = page.Items.ToList(),
            PageNumber = request.PageNumber,
            PageSize = request.PageSize,
            TotalCount = page.TotalCount,
            TotalPages = page.TotalPages
        };
    }

    // Movements in scope are ordered by (OccurredAt, Id); a row's running balance sums
    // everything in scope up to and including it, so filters and sort order never change the numbers.
    private static Expression<Func<Entities.StockMovement, StockMovementDTO>> WithRunningBalance(
        IQueryable<Entities.StockMovement> scope) => m => new StockMovementDTO
    {
        Uid = m.Uid,
        OccurredAt = m.OccurredAt,
        Product = new ProductDTO { Uid = m.Product.Uid, Name = m.Product.Name },
        Warehouse = new WarehouseDTO { Uid = m.Warehouse.Uid, Name = m.Warehouse.Name },
        Type = m.Type,
        Quantity = m.Quantity,
        RunningBalance = scope
            .Where(x => x.OccurredAt < m.OccurredAt || (x.OccurredAt == m.OccurredAt && x.Id <= m.Id))
            .Sum(x => x.Quantity),
        Reason = m.Reason,
        Note = m.Note,
        OrderUid = m.Order == null ? null : m.Order.Uid,
        OtherWarehouse =
            m.Type == StockMovementType.TransferOut && m.Order != null && m.Order.DestinationWarehouse != null
                ? new WarehouseDTO { Uid = m.Order.DestinationWarehouse.Uid, Name = m.Order.DestinationWarehouse.Name }
            : m.Type == StockMovementType.TransferIn && m.Order != null
                ? new WarehouseDTO { Uid = m.Order.Warehouse.Uid, Name = m.Order.Warehouse.Name }
            : null,
        User = m.CreatedBy
    };

    private static readonly Expression<Func<Entities.StockMovement, StockMovementDTO>> WithoutRunningBalance = m => new StockMovementDTO
    {
        Uid = m.Uid,
        OccurredAt = m.OccurredAt,
        Product = new ProductDTO { Uid = m.Product.Uid, Name = m.Product.Name },
        Warehouse = new WarehouseDTO { Uid = m.Warehouse.Uid, Name = m.Warehouse.Name },
        Type = m.Type,
        Quantity = m.Quantity,
        RunningBalance = null,
        Reason = m.Reason,
        Note = m.Note,
        OrderUid = m.Order == null ? null : m.Order.Uid,
        OtherWarehouse =
            m.Type == StockMovementType.TransferOut && m.Order != null && m.Order.DestinationWarehouse != null
                ? new WarehouseDTO { Uid = m.Order.DestinationWarehouse.Uid, Name = m.Order.DestinationWarehouse.Name }
            : m.Type == StockMovementType.TransferIn && m.Order != null
                ? new WarehouseDTO { Uid = m.Order.Warehouse.Uid, Name = m.Order.Warehouse.Name }
            : null,
        User = m.CreatedBy
    };

    // Rows carry the Auth0 id; show the user's name, else their email. An id that matches no
    // user (such as one from the old ASP.NET Identity login) becomes null, never the raw id.
    private async Task NameUsersAsync(IReadOnlyCollection<StockMovementDTO> rows, CancellationToken cancellationToken)
    {
        var auth0Ids = rows.Where(r => r.User != null).Select(r => r.User!).Distinct().ToList();
        if (auth0Ids.Count == 0)
            return;

        var users = await _userRepository.Query()
            .Where(u => auth0Ids.Contains(u.Auth0UserId))
            .Select(u => new { u.Auth0UserId, u.Name, u.Email })
            .ToListAsync(cancellationToken);
        // Auth0 ids are citext in the database, so match them the same way here.
        var names = users
            .GroupBy(u => u.Auth0UserId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var row in rows)
        {
            if (row.User == null)
                continue;

            row.User = names.TryGetValue(row.User, out var user)
                ? !string.IsNullOrWhiteSpace(user.Name) ? user.Name
                  : !string.IsNullOrWhiteSpace(user.Email) ? user.Email
                  : null
                : null;
        }
    }
}
