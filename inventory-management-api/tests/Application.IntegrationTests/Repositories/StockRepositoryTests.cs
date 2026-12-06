using Inventory_Management.Infrastructure.Repositories;

namespace Inventory_Management.Application.IntegrationTests.Repositories;

public class StockRepositoryTests : IntegrationTestBase
{
    [Test]
    public async Task GetAsync_ExistingPair_IncludesProductAndWarehouse()
    {
        var category = TestData.Category();
        var hammer = TestData.Product(category, "Hammer");
        var saw = TestData.Product(category, "Saw");
        var north = TestData.Warehouse("North");
        var south = TestData.Warehouse("South");
        await SeedAsync(
            TestData.Stock(hammer, north, 5),
            TestData.Stock(saw, north, 7),
            TestData.Stock(hammer, south, 9));

        var stock = await new StockRepository(CreateContext()).GetAsync(south.Uid, hammer.Uid);

        stock.Should().NotBeNull();
        stock!.Quantity.Should().Be(9);
        stock.Warehouse.Uid.Should().Be(south.Uid);
        stock.Product.Uid.Should().Be(hammer.Uid);
    }

    [Test]
    public async Task GetAsync_NoStockForPair_ReturnsNull()
    {
        var category = TestData.Category();
        var hammer = TestData.Product(category, "Hammer");
        var saw = TestData.Product(category, "Saw");
        var north = TestData.Warehouse("North");
        await SeedAsync(TestData.Stock(hammer, north, 5), saw);

        var stock = await new StockRepository(CreateContext()).GetAsync(north.Uid, saw.Uid);

        stock.Should().BeNull();
    }

    [Test]
    public async Task GetByWarehouseAsync_ReturnsOnlyThatWarehouse_WithNavigations()
    {
        var category = TestData.Category();
        var hammer = TestData.Product(category, "Hammer");
        var saw = TestData.Product(category, "Saw");
        var north = TestData.Warehouse("North");
        var south = TestData.Warehouse("South");
        await SeedAsync(
            TestData.Stock(hammer, north, 5),
            TestData.Stock(saw, north, 7),
            TestData.Stock(hammer, south, 9));

        var stocks = (await new StockRepository(CreateContext()).GetByWarehouseAsync(north.Uid)).ToList();

        stocks.Should().HaveCount(2);
        stocks.Should().OnlyContain(s => s.Warehouse.Uid == north.Uid);
        stocks.Select(s => s.Product.Name).Should().BeEquivalentTo("Hammer", "Saw");
    }

    [Test]
    public async Task Query_IncludesProductAndWarehouse()
    {
        var product = TestData.Product(TestData.Category(), "Hammer");
        var warehouse = TestData.Warehouse("North");
        await SeedAsync(TestData.Stock(product, warehouse, 3));

        var stocks = await new StockRepository(CreateContext()).Query().ToListAsync();

        stocks.Should().ContainSingle();
        stocks[0].Product.Name.Should().Be("Hammer");
        stocks[0].Warehouse.Name.Should().Be("North");
    }

    [Test]
    public async Task GetTotalsByProductAsync_FiltersByWarehouseIds()
    {
        var category = TestData.Category();
        var hammer = TestData.Product(category, "Hammer");
        var saw = TestData.Product(category, "Saw");
        var alpha = TestData.Warehouse("Alpha");
        var beta = TestData.Warehouse("Beta");
        await SeedAsync(
            TestData.Stock(hammer, alpha, 4), TestData.Stock(hammer, beta, 6),
            TestData.Stock(saw, beta, 2));
        var repository = new StockRepository(CreateContext());

        (await repository.GetTotalsByProductAsync(null)).Should().BeEquivalentTo(
            new Dictionary<int, int> { [hammer.Id] = 10, [saw.Id] = 2 });
        (await repository.GetTotalsByProductAsync(new[] { alpha.Id })).Should().BeEquivalentTo(
            new Dictionary<int, int> { [hammer.Id] = 4 });
        (await repository.GetTotalsByProductAsync(new[] { beta.Id }, saw.Id)).Should().BeEquivalentTo(
            new Dictionary<int, int> { [saw.Id] = 2 });
        (await repository.GetTotalsByProductAsync(Array.Empty<int>())).Should().BeEmpty();
    }
}
