using Inventory_Management.Infrastructure.Data;
using Inventory_Management.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection.Product.Queries.GetCollection;
using Microsoft.Extensions.DependencyInjection.Product.Queries.GetSingle;

namespace Inventory_Management.Application.IntegrationTests.Queries;

// A product's stock is the sum of its Stocks rows, over the warehouses the caller can read.
public class GetProductsQueryHandlerTests : IntegrationTestBase
{
    private Category _garden = null!;
    private Product _hammer = null!, _saw = null!, _rake = null!;
    private Warehouse _alpha = null!, _beta = null!;

    // Saw is seeded first, so sorting by name (not insertion order) puts it last.
    // Saw has no stock rows and no description; Rake is found by its description.
    [SetUp]
    public async Task SeedStock()
    {
        var tools = TestData.Category("Tools");
        _garden = TestData.Category("Garden");
        _saw = TestData.Product(tools, "Saw");
        _saw.Description = null;
        _hammer = TestData.Product(tools, "Hammer");
        _rake = TestData.Product(_garden, "Rake");
        _rake.Description = "Steel tines";
        _alpha = TestData.Warehouse("Alpha");
        _beta = TestData.Warehouse("Beta");
        await SeedAsync(_saw,
            TestData.Stock(_hammer, _alpha, 4), TestData.Stock(_hammer, _beta, 6),
            TestData.Stock(_rake, _alpha, 12));
    }

    [Test]
    public async Task Handle_NoFilters_SortsByNameWithTotalsOverAllWarehouses()
    {
        var result = await Handle(new GetProductsQuery(), TestAccess.Administrator());

        Totals(result).Should().Equal(("Hammer", 10), ("Rake", 12), ("Saw", 0));
        // The edit form is filled from these rows, so every field must come through.
        result.Products[1].Should().BeEquivalentTo(new
        {
            _rake.Uid,
            Name = "Rake",
            CategoryUid = _garden.Uid,
            Price = (decimal?)_rake.Price,
            StockQuantity = (int?)12,
            Description = "Steel tines"
        });
        result.TotalCount.Should().Be(3);
        result.PageNumber.Should().Be(1);
        result.PageSize.Should().Be(10);
        result.TotalPages.Should().Be(1);
    }

    [Test]
    public async Task Handle_Staff_TotalsCountOnlyReadableWarehouses()
    {
        var result = await Handle(new GetProductsQuery(), TestAccess.Staff(5, (_alpha.Id, WarehousePermission.Read)));

        Totals(result).Should().Equal(("Hammer", 4), ("Rake", 12), ("Saw", 0));
    }

    [Test]
    public async Task Handle_Search_MatchesNameOrDescriptionIgnoringCase()
    {
        var admin = TestAccess.Administrator();

        Names(await Handle(new GetProductsQuery { Search = " ham " }, admin)).Should().Equal("Hammer");
        // Saw has no description, so only its name can match.
        Names(await Handle(new GetProductsQuery { Search = "saw" }, admin)).Should().Equal("Saw");
        Names(await Handle(new GetProductsQuery { Search = "STEEL" }, admin)).Should().Equal("Rake");
        Names(await Handle(new GetProductsQuery { Search = "tines" }, admin)).Should().Equal("Rake");
    }

    [Test]
    public async Task Handle_CategoryFilter_ReturnsOnlyThatCategory()
    {
        var result = await Handle(new GetProductsQuery { CategoryUid = _garden.Uid }, TestAccess.Administrator());

        Names(result).Should().Equal("Rake");
        result.TotalCount.Should().Be(1);
    }

    [Test]
    public async Task Handle_MaxStockQuantity_FiltersOnReadableTotals()
    {
        var admin = TestAccess.Administrator();
        var betaStaff = TestAccess.Staff(5, (_beta.Id, WarehousePermission.Read));

        Names(await Handle(new GetProductsQuery { MaxStockQuantity = 5 }, admin)).Should().Equal("Saw");
        Names(await Handle(new GetProductsQuery { MaxStockQuantity = 5 }, betaStaff)).Should().Equal("Rake", "Saw");
        Names(await Handle(new GetProductsQuery { MaxStockQuantity = 0 }, admin)).Should().Equal("Saw");
    }

    [Test]
    public async Task Handle_Paging_ReturnsRequestedPage()
    {
        var admin = TestAccess.Administrator();

        var second = await Handle(new GetProductsQuery { PageSize = 2, PageNumber = 2 }, admin);
        Names(second).Should().Equal("Saw");
        second.TotalCount.Should().Be(3);
        second.TotalPages.Should().Be(2);

        var pastTheEnd = await Handle(new GetProductsQuery { PageSize = 2, PageNumber = 3 }, admin);
        pastTheEnd.Products.Should().BeEmpty();
        pastTheEnd.TotalCount.Should().Be(3);
    }

    [Test]
    public async Task GetProductByUid_StockQuantityIsTotalOverReadableWarehouses()
    {
        var context = CreateContext();
        var handler = new GetProductByUidQueryHandler(new ProductRepository(context), new StockRepository(context),
            TestAccess.Staff(5, (_alpha.Id, WarehousePermission.Read)));

        var hammer = await handler.Handle(new GetProductByUidQuery(_hammer.Uid), CancellationToken.None);

        hammer!.StockQuantity.Should().Be(4);
    }

    private async Task<GetProductsResult> Handle(GetProductsQuery query, TestAccess access)
    {
        var context = CreateContext();
        return await new GetProductsQueryHandler(new ProductRepository(context), new StockRepository(context), access)
            .Handle(query, CancellationToken.None);
    }

    private static IEnumerable<string> Names(GetProductsResult result) => result.Products.Select(p => p.Name!);

    private static IEnumerable<(string, int?)> Totals(GetProductsResult result) =>
        result.Products.Select(p => (p.Name!, p.StockQuantity));
}
