using Inventory_Management.Infrastructure.Data;
using Inventory_Management.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection.Product.Queries.GetCollection;
using Microsoft.Extensions.DependencyInjection.Product.Queries.GetSingle;

namespace Inventory_Management.Application.IntegrationTests.Queries;

// A product's stock is the sum of its Stocks rows, over the warehouses the caller can read.
public class GetProductsQueryHandlerTests : IntegrationTestBase
{
    private Product _hammer = null!, _saw = null!;
    private Warehouse _alpha = null!;

    [SetUp]
    public async Task SeedStock()
    {
        var tools = TestData.Category();
        _hammer = TestData.Product(tools, "Hammer");
        _saw = TestData.Product(tools, "Saw");
        _alpha = TestData.Warehouse("Alpha");
        var beta = TestData.Warehouse("Beta");
        await SeedAsync(_saw, TestData.Stock(_hammer, _alpha, 4), TestData.Stock(_hammer, beta, 6));
    }

    [Test]
    public async Task GetProducts_StockQuantityIsTotalOverReadableWarehouses()
    {
        var admin = await GetProducts(TestAccess.Administrator());
        var alphaStaff = await GetProducts(TestAccess.Staff(5, (_alpha.Id, WarehousePermission.Read)));

        admin.Should().BeEquivalentTo(new Dictionary<string, int?> { ["Hammer"] = 10, ["Saw"] = 0 });
        alphaStaff.Should().BeEquivalentTo(new Dictionary<string, int?> { ["Hammer"] = 4, ["Saw"] = 0 });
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

    private async Task<Dictionary<string, int?>> GetProducts(TestAccess access)
    {
        var context = CreateContext();
        var products = await new GetProductsQueryHandler(new ProductRepository(context), new StockRepository(context), access)
            .Handle(new GetProductsQuery(), CancellationToken.None);
        return products.ToDictionary(p => p.Name!, p => p.StockQuantity);
    }
}
