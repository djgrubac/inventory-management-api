using Inventory_Management.Application.Common.Models;
using Inventory_Management.Infrastructure.Data;
using Inventory_Management.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection.WarehouseStock.Queries.GetSummary;

namespace Inventory_Management.Application.IntegrationTests.Queries;

// The dashboard's stock per warehouse. Prices: Hammer 10, Saw 25, Rake 15.
//   Alpha: Hammer 1, Saw 3, Rake 2  -> 6 units, 10 + 75 + 30 = 115
//   Beta:  Hammer 4, Rake 6         -> 10 units, 40 + 90 = 130
//   Gamma: no stock                 -> 0, 0
public class GetStockSummaryQueryHandlerTests : IntegrationTestBase
{
    private Warehouse _alpha = null!, _beta = null!, _gamma = null!;

    [SetUp]
    public async Task SeedStocks()
    {
        var tools = TestData.Category();
        var hammer = TestData.Product(tools, "Hammer", 10m);
        var saw = TestData.Product(tools, "Saw", 25m);
        var rake = TestData.Product(tools, "Rake", 15m);
        // Inserted out of name order so the test proves the handler sorts.
        _gamma = TestData.Warehouse("Gamma");
        _beta = TestData.Warehouse("Beta");
        _alpha = TestData.Warehouse("Alpha");

        await SeedAsync(
            _gamma,
            TestData.Stock(hammer, _beta, 4),
            TestData.Stock(rake, _beta, 6),
            TestData.Stock(hammer, _alpha, 1),
            TestData.Stock(saw, _alpha, 3),
            TestData.Stock(rake, _alpha, 2));
    }

    [Test]
    public async Task NoFilter_OneRowPerReadableWarehouse_OrderedByName()
    {
        var result = await Handle(new GetStockSummaryQuery());

        Rows(result).Should().Equal(("Alpha", 6, 115m), ("Beta", 10, 130m), ("Gamma", 0, 0m));
    }

    [Test]
    public async Task WarehouseFilter_ReturnsOnlyThatWarehouse()
    {
        var result = await Handle(new GetStockSummaryQuery { WarehouseUid = _beta.Uid });

        Rows(result).Should().Equal(("Beta", 10, 130m));
    }

    [Test]
    public async Task StaffSeesOnlyReadableWarehouses()
    {
        var staff = TestAccess.Staff(5, (_beta.Id, WarehousePermission.Read));

        var result = await Handle(new GetStockSummaryQuery(), staff);

        Rows(result).Should().Equal(("Beta", 10, 130m));
    }

    [Test]
    public async Task UnreadableOrUnknownWarehouse_ReturnsEmpty()
    {
        var staff = TestAccess.Staff(5, (_alpha.Id, WarehousePermission.Read));

        var unreadable = await Handle(new GetStockSummaryQuery { WarehouseUid = _beta.Uid }, staff);
        var unknown = await Handle(new GetStockSummaryQuery { WarehouseUid = Guid.NewGuid() });

        unreadable.Should().BeEmpty();
        unknown.Should().BeEmpty();
    }

    [Test]
    public async Task ProjectsWarehouseUid()
    {
        var result = await Handle(new GetStockSummaryQuery { WarehouseUid = _alpha.Uid });

        result.Should().ContainSingle().Which.Warehouse.Uid.Should().Be(_alpha.Uid);
    }

    private async Task<List<WarehouseStockSummaryDTO>> Handle(GetStockSummaryQuery query, TestAccess? access = null)
    {
        var context = CreateContext();
        return await new GetStockSummaryQueryHandler(
                new WarehouseRepository(context),
                new StockRepository(context),
                access ?? TestAccess.Administrator())
            .Handle(query, CancellationToken.None);
    }

    private static IEnumerable<(string?, int, decimal)> Rows(List<WarehouseStockSummaryDTO> result) =>
        result.Select(r => (r.Warehouse.Name, r.Quantity, r.Value));
}
