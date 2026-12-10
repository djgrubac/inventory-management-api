using Ardalis.GuardClauses;
using Inventory_Management.Application.Common.Exceptions;
using Inventory_Management.Application.Common.Interfaces;
using Inventory_Management.Application.Common.Models;
using Inventory_Management.Domain.Enums;
using InventoryManagement.Core.Interfaces;
using Microsoft.Extensions.DependencyInjection.WarehouseStock.Commands;
using ValidationException = Inventory_Management.Application.Common.Exceptions.ValidationException;
using Entities = Inventory_Management.Domain.Entities;

namespace Inventory_Management.Application.UnitTests.Stock.Commands;

public class AdjustStockCommandHandlerTests
{
    private Mock<IBaseRepository<Entities.Warehouse>> _warehouseRepository = null!;
    private Mock<IBaseRepository<Entities.Product>> _productRepository = null!;
    private List<StockPosting> _posted = null!;
    private int _balance;
    private Entities.Warehouse _warehouse = null!;
    private Entities.Product _product = null!;

    [SetUp]
    public void Setup()
    {
        _warehouseRepository = new Mock<IBaseRepository<Entities.Warehouse>>();
        _productRepository = new Mock<IBaseRepository<Entities.Product>>();
        _posted = new List<StockPosting>();
        _balance = 50;
        _warehouse = new Entities.Warehouse { Id = 1, Name = "Main" };
        _product = new Entities.Product { Id = 2, Name = "Hammer" };
        _warehouseRepository.Setup(r => r.GetByUidAsync(_warehouse.Uid)).ReturnsAsync(_warehouse);
        _productRepository.Setup(r => r.GetByUidAsync(_product.Uid)).ReturnsAsync(_product);
    }

    [Test]
    public async Task Counted47_PostsAdjustmentOfMinus3WithReasonAndTrimmedNote()
    {
        await Handler().Handle(Command(47, AdjustmentReason.Damaged, "  dropped "), CancellationToken.None);

        _posted.Should().Equal(new StockPosting(_product.Id, _warehouse.Id, -3, StockMovementType.Adjustment, null, AdjustmentReason.Damaged, "dropped"));
    }

    [Test]
    public async Task WhitespaceNote_IsStoredAsNull()
    {
        await Handler().Handle(Command(47, AdjustmentReason.Damaged, "   "), CancellationToken.None);

        _posted.Single().Note.Should().BeNull();
    }

    [Test]
    public async Task CountedEqualsBalance_ThrowsQuantityUnchanged()
    {
        var act = () => Handler().Handle(Command(50, AdjustmentReason.StockCount, null), CancellationToken.None);

        (await act.Should().ThrowAsync<ValidationException>())
            .Which.Errors.Should().ContainKey("CountedQuantity")
            .WhoseValue.Should().Equal("Quantity unchanged.");
        _posted.Should().BeEmpty();
    }

    [Test]
    public async Task NeverStockedWarehouse_Counted0_ThrowsQuantityUnchanged()
    {
        _balance = 0;

        var act = () => Handler().Handle(Command(0, AdjustmentReason.StockCount, null), CancellationToken.None);

        await act.Should().ThrowAsync<ValidationException>();
        _posted.Should().BeEmpty();
    }

    [Test]
    public async Task NeverStockedWarehouse_Counted5_PostsPlus5()
    {
        _balance = 0;

        await Handler().Handle(Command(5, AdjustmentReason.Found, null), CancellationToken.None);

        _posted.Should().Equal(new StockPosting(_product.Id, _warehouse.Id, 5, StockMovementType.Adjustment, null, AdjustmentReason.Found, null));
    }

    [Test]
    public async Task ReadOnlyWarehouse_ThrowsForbidden()
    {
        var staff = TestAccess.Staff(5, (_warehouse.Id, WarehousePermission.Read));

        var act = () => Handler(staff).Handle(Command(47, AdjustmentReason.Damaged, null), CancellationToken.None);

        await act.Should().ThrowAsync<ForbiddenAccessException>();
        _posted.Should().BeEmpty();
    }

    [Test]
    public async Task UnknownWarehouse_ThrowsNotFound()
    {
        var act = () => Handler().Handle(new AdjustStockCommand(Guid.NewGuid(), _product.Uid, 47, AdjustmentReason.Damaged, null), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task UnknownProduct_ThrowsNotFound()
    {
        var act = () => Handler().Handle(new AdjustStockCommand(_warehouse.Uid, Guid.NewGuid(), 47, AdjustmentReason.Damaged, null), CancellationToken.None);

        await act.Should().ThrowAsync<NotFoundException>();
    }

    private AdjustStockCommandHandler Handler(ICurrentUserAccess? access = null) =>
        new(_warehouseRepository.Object, _productRepository.Object,
            LedgerMock.Create(_posted, (_, _) => _balance).Object, access ?? TestAccess.Administrator());

    private AdjustStockCommand Command(int counted, AdjustmentReason reason, string? note) =>
        new(_warehouse.Uid, _product.Uid, counted, reason, note);
}
