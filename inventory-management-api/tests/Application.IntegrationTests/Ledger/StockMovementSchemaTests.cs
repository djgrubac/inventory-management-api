namespace Inventory_Management.Application.IntegrationTests.Ledger;

public class StockMovementSchemaTests : IntegrationTestBase
{
    private Product _hammer = null!;
    private Warehouse _main = null!;
    private Warehouse _second = null!;

    [SetUp]
    public async Task SeedFirstMovement()
    {
        _hammer = TestData.Product(TestData.Category());
        _main = TestData.Warehouse("Main");
        _second = TestData.Warehouse("Second");

        await SeedAsync(TestData.Movement(_hammer, _main, 1, 10, StockMovementType.Receipt, 10, TestData.BaseTime), _second);
    }

    // The unique (ProductId, WarehouseId, Sequence) index is what stops two concurrent changes
    // to the same stock from both being saved.
    [Test]
    public async Task SavingTwoMovementsWithTheSameSequenceForOneStock_Fails()
    {
        var act = () => SeedAsync(TestData.Movement(_hammer, _main, 1, 5, StockMovementType.Receipt, 10, TestData.BaseTime));

        await act.Should().ThrowAsync<DbUpdateException>();
    }

    [Test]
    public async Task SameSequenceInAnotherWarehouse_IsAllowed()
    {
        var act = () => SeedAsync(TestData.Movement(_hammer, _second, 1, 5, StockMovementType.Receipt, 5, TestData.BaseTime));

        await act.Should().NotThrowAsync();
    }
}
