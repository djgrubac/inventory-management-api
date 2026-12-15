using Ardalis.GuardClauses;
using Inventory_Management.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection.WarehouseStock.Queries.GetMovements;

namespace Inventory_Management.Application.IntegrationTests.Queries;

// The item card. Hammer's history, one hour apart, across two warehouses:
//   T1 Alpha Receipt +10 (10)   T2 Beta Receipt +7 (7)   T3 Alpha Dispatch -4 (6)
//   T4 Beta Dispatch -2 (5)     T5 Alpha Adjustment -1 (5)
// so the all-warehouses running balance is 10, 17, 13, 11, 10.
public class GetStockMovementsQueryHandlerTests : IntegrationTestBase
{
    private Category _tools = null!;
    private Product _hammer = null!;
    private Warehouse _alpha = null!, _beta = null!;

    [SetUp]
    public async Task SeedHistory()
    {
        _tools = TestData.Category();
        _hammer = TestData.Product(_tools, "Hammer");
        _alpha = TestData.Warehouse("Alpha");
        _beta = TestData.Warehouse("Beta");
        var damaged = TestData.Movement(_hammer, _alpha, 3, -1, StockMovementType.Adjustment, 5, At(5));
        damaged.Reason = AdjustmentReason.Damaged;
        damaged.Note = "Dropped";

        await SeedAsync(
            TestData.Movement(_hammer, _alpha, 1, 10, StockMovementType.Receipt, 10, At(1)),
            TestData.Movement(_hammer, _alpha, 2, -4, StockMovementType.Dispatch, 6, At(3)),
            damaged,
            TestData.Movement(_hammer, _beta, 1, 7, StockMovementType.Receipt, 7, At(2)),
            TestData.Movement(_hammer, _beta, 2, -2, StockMovementType.Dispatch, 5, At(4)));
    }

    [Test]
    public async Task SingleWarehouse_RunningBalanceEqualsBalanceAfter()
    {
        var result = await Handle(new GetStockMovementsQuery { ProductUid = _hammer.Uid, WarehouseUid = _alpha.Uid });

        result.Movements.Select(m => (m.Type, m.Quantity, m.RunningBalance)).Should().Equal(
            (StockMovementType.Receipt, 10, 10),
            (StockMovementType.Dispatch, -4, 6),
            (StockMovementType.Adjustment, -1, 5));
        result.Movements.Should().OnlyContain(m => m.Warehouse.Name == "Alpha");
        result.Movements[2].Reason.Should().Be(AdjustmentReason.Damaged);
        result.Movements[2].Note.Should().Be("Dropped");
        (result.OpeningBalance, result.ClosingBalance).Should().Be((0, 5));
        result.ProductUid.Should().Be(_hammer.Uid);
        result.ProductName.Should().Be("Hammer");
    }

    [Test]
    public async Task AllWarehouses_RunningBalanceSumsReadableWarehousesInTimeOrder()
    {
        var result = await Handle(new GetStockMovementsQuery { ProductUid = _hammer.Uid });

        result.Movements.Select(m => (m.Warehouse.Name, m.RunningBalance)).Should().Equal(
            ("Alpha", 10), ("Beta", 17), ("Alpha", 13), ("Beta", 11), ("Alpha", 10));
        (result.OpeningBalance, result.ClosingBalance).Should().Be((0, 10));
        result.TotalCount.Should().Be(5);
    }

    [Test]
    public async Task DateRange_OpeningIsSumBeforeFrom_ClosingIsSumBeforeTo()
    {
        var result = await Handle(new GetStockMovementsQuery { ProductUid = _hammer.Uid, From = At(2), To = At(4) });

        result.Movements.Select(m => (m.Warehouse.Name, m.Quantity, m.RunningBalance)).Should().Equal(
            ("Beta", 7, 17), ("Alpha", -4, 13));
        (result.OpeningBalance, result.ClosingBalance).Should().Be((10, 13));
    }

    [Test]
    public async Task MovementExactlyAtFrom_IsIncluded_ExactlyAtTo_IsExcluded()
    {
        var result = await Handle(new GetStockMovementsQuery { ProductUid = _hammer.Uid, WarehouseUid = _alpha.Uid, From = At(3), To = At(5) });

        result.Movements.Select(m => m.OccurredAt).Should().Equal(At(3));
        (result.OpeningBalance, result.ClosingBalance).Should().Be((10, 6));
    }

    // The portal sends local midnights; PostgreSQL only takes UTC timestamps.
    [Test]
    public async Task NonUtcOffsets_MeanTheSameInstantsAsUtc()
    {
        var plusOne = TimeSpan.FromHours(1);

        var result = await Handle(new GetStockMovementsQuery
        {
            ProductUid = _hammer.Uid, WarehouseUid = _alpha.Uid, From = At(3).ToOffset(plusOne), To = At(5).ToOffset(plusOne)
        });

        result.Movements.Select(m => m.OccurredAt).Should().Equal(At(3));
        (result.OpeningBalance, result.ClosingBalance).Should().Be((10, 6));
    }

    [Test]
    public async Task NoMovements_Returns200ShapeWithEmptyListAndOpeningEqualsClosing()
    {
        var saw = TestData.Product(_tools, "Saw");
        await SeedAsync(saw);

        var none = await Handle(new GetStockMovementsQuery { ProductUid = saw.Uid });
        var quietRange = await Handle(new GetStockMovementsQuery { ProductUid = _hammer.Uid, From = At(6), To = At(7) });

        none.Movements.Should().BeEmpty();
        (none.OpeningBalance, none.ClosingBalance, none.TotalCount, none.TotalPages).Should().Be((0, 0, 0, 0));
        none.ProductName.Should().Be("Saw");
        quietRange.Movements.Should().BeEmpty();
        (quietRange.OpeningBalance, quietRange.ClosingBalance).Should().Be((10, 10));
    }

    [Test]
    public async Task TypeFilter_HidesOtherRowsButRunningBalanceStillCountsThem()
    {
        var result = await Handle(new GetStockMovementsQuery { ProductUid = _hammer.Uid, Type = StockMovementType.Dispatch });

        result.Movements.Select(m => (m.Quantity, m.RunningBalance)).Should().Equal((-4, 13), (-2, 11));
        (result.OpeningBalance, result.ClosingBalance).Should().Be((0, 10));
        result.TotalCount.Should().Be(2);
    }

    [Test]
    public async Task StaffWithoutBeta_AllWarehouses_SeesOnlyAlpha()
    {
        var staff = TestAccess.Staff(5, (_alpha.Id, WarehousePermission.Read));

        var result = await Handle(new GetStockMovementsQuery { ProductUid = _hammer.Uid }, staff);

        result.Movements.Select(m => (m.Warehouse.Name, m.RunningBalance)).Should().Equal(
            ("Alpha", 10), ("Alpha", 6), ("Alpha", 5));
        (result.OpeningBalance, result.ClosingBalance).Should().Be((0, 5));
    }

    [Test]
    public async Task UnreadableWarehouse_ThrowsNotFound()
    {
        var staff = TestAccess.Staff(5, (_alpha.Id, WarehousePermission.Read));

        var unreadable = () => Handle(new GetStockMovementsQuery { ProductUid = _hammer.Uid, WarehouseUid = _beta.Uid }, staff);
        var unknown = () => Handle(new GetStockMovementsQuery { ProductUid = _hammer.Uid, WarehouseUid = Guid.NewGuid() });

        await unreadable.Should().ThrowAsync<NotFoundException>();
        await unknown.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task UnknownProduct_ThrowsNotFound()
    {
        var act = () => Handle(new GetStockMovementsQuery { ProductUid = Guid.NewGuid() });

        await act.Should().ThrowAsync<NotFoundException>();
    }

    [Test]
    public async Task TransferRows_ShowOtherWarehouse_EvenWhenUnreadable()
    {
        var transfer = TestData.Transfer(_alpha, _beta, OrderStatus.Completed, At(6), (_hammer, 3));
        await SeedAsync(
            TestData.Movement(_hammer, _alpha, 4, -3, StockMovementType.TransferOut, 2, At(6), transfer),
            TestData.Movement(_hammer, _beta, 3, 3, StockMovementType.TransferIn, 8, At(6), transfer));

        var alphaOnly = await Handle(new GetStockMovementsQuery { ProductUid = _hammer.Uid, Type = StockMovementType.TransferOut },
            TestAccess.Staff(5, (_alpha.Id, WarehousePermission.Read)));
        var beta = await Handle(new GetStockMovementsQuery { ProductUid = _hammer.Uid, WarehouseUid = _beta.Uid, Type = StockMovementType.TransferIn });

        var transferOut = alphaOnly.Movements.Should().ContainSingle().Subject;
        transferOut.OtherWarehouse!.Name.Should().Be("Beta");
        transferOut.OrderUid.Should().Be(transfer.Uid);
        var transferIn = beta.Movements.Should().ContainSingle().Subject;
        transferIn.OtherWarehouse!.Name.Should().Be("Alpha");
        transferIn.RunningBalance.Should().Be(8);
        (await Handle(new GetStockMovementsQuery { ProductUid = _hammer.Uid, Type = StockMovementType.Receipt }))
            .Movements.Should().OnlyContain(m => m.OtherWarehouse == null && m.OrderUid == null);
    }

    [Test]
    public async Task User_ShowsAppUserName_FallsBackToEmail_ElseNull()
    {
        var saw = TestData.Product(_tools, "Saw");
        await SeedAsync(
            new AppUser { Auth0UserId = "auth0|named", Email = "nina@example.test", Name = "Nina" },
            new AppUser { Auth0UserId = "auth0|emailonly", Email = "eli@example.test" },
            TestData.Movement(saw, _alpha, 1, 1, StockMovementType.Receipt, 1, At(1), createdBy: "auth0|named"),
            TestData.Movement(saw, _alpha, 2, 1, StockMovementType.Receipt, 2, At(2), createdBy: "auth0|emailonly"),
            TestData.Movement(saw, _alpha, 3, 1, StockMovementType.Receipt, 3, At(3), createdBy: "auth0|gone"),
            TestData.Movement(saw, _alpha, 4, 1, StockMovementType.Receipt, 4, At(4)));

        var result = await Handle(new GetStockMovementsQuery { ProductUid = saw.Uid });

        // An id that matches no user (such as one from the old ASP.NET Identity login) is never shown.
        result.Movements.Select(m => m.User).Should().Equal("Nina", "eli@example.test", null, null);
    }

    [Test]
    public async Task Paging_25PerPage_RunningBalanceContinuesAcrossPages()
    {
        var nails = TestData.Product(_tools, "Nails");
        await SeedAsync(Enumerable.Range(1, 30)
            .Select(i => (object)TestData.Movement(nails, _alpha, i, 1, StockMovementType.Receipt, i, At(10).AddMinutes(i)))
            .ToArray());

        var first = await Handle(new GetStockMovementsQuery { ProductUid = nails.Uid });
        var second = await Handle(new GetStockMovementsQuery { ProductUid = nails.Uid, PageNumber = 2 });

        first.Movements.Should().HaveCount(25);
        first.Movements[^1].RunningBalance.Should().Be(25);
        second.Movements.Select(m => m.RunningBalance).Should().Equal(26, 27, 28, 29, 30);
        (second.PageNumber, second.PageSize, second.TotalCount, second.TotalPages).Should().Be((2, 25, 30, 2));
    }

    // The dashboard feed: no product, newest first, no balances.
    [Test]
    public async Task WithoutProduct_ReturnsEveryProduct_NewestFirst_WithNullBalances()
    {
        await SeedSawAsync();

        var result = await Handle(new GetStockMovementsQuery { Sort = StockMovementSort.Newest });

        result.Movements.Select(m => (m.Product.Name, m.OccurredAt)).Should().Equal(
            ("Saw", At(6)), ("Hammer", At(5)), ("Hammer", At(4)), ("Hammer", At(3)), ("Hammer", At(2)), ("Hammer", At(1)));
        result.Movements.Should().OnlyContain(m => m.RunningBalance == null);
        result.ProductUid.Should().BeNull();
        result.ProductName.Should().BeNull();
        result.OpeningBalance.Should().BeNull();
        result.ClosingBalance.Should().BeNull();
        result.TotalCount.Should().Be(6);
    }

    [Test]
    public async Task WithoutProduct_WarehouseFilter_ReturnsOnlyThatWarehouse()
    {
        await SeedSawAsync();

        var result = await Handle(new GetStockMovementsQuery { WarehouseUid = _alpha.Uid, Sort = StockMovementSort.Newest });

        result.Movements.Select(m => (m.Warehouse.Name, m.OccurredAt)).Should().Equal(
            ("Alpha", At(5)), ("Alpha", At(3)), ("Alpha", At(1)));
    }

    [Test]
    public async Task WithoutProduct_StaffSeesOnlyReadableWarehouses()
    {
        await SeedSawAsync();
        var staff = TestAccess.Staff(5, (_alpha.Id, WarehousePermission.Read));

        var result = await Handle(new GetStockMovementsQuery { Sort = StockMovementSort.Newest }, staff);

        result.Movements.Should().OnlyContain(m => m.Warehouse.Name == "Alpha");
        result.TotalCount.Should().Be(3);
    }

    [Test]
    public async Task WithoutProduct_PageSizeLimitsRows()
    {
        await SeedSawAsync();

        var result = await Handle(new GetStockMovementsQuery { Sort = StockMovementSort.Newest, PageSize = 2 });

        result.Movements.Select(m => m.OccurredAt).Should().Equal(At(6), At(5));
        result.TotalCount.Should().Be(6);
    }

    [Test]
    public async Task WithProduct_Newest_KeepsRunningBalances()
    {
        var result = await Handle(new GetStockMovementsQuery { ProductUid = _hammer.Uid, Sort = StockMovementSort.Newest });

        result.Movements.Select(m => (m.OccurredAt, m.RunningBalance)).Should().Equal(
            (At(5), 10), (At(4), 11), (At(3), 13), (At(2), 17), (At(1), 10));
        result.OpeningBalance.Should().Be(0);
        result.ClosingBalance.Should().Be(10);
    }

    [Test]
    public async Task Rows_CarryTheirProduct()
    {
        var result = await Handle(new GetStockMovementsQuery { ProductUid = _hammer.Uid });

        result.Movements.Should().OnlyContain(m => m.Product.Uid == _hammer.Uid && m.Product.Name == "Hammer");
    }

    private async Task SeedSawAsync()
    {
        var saw = TestData.Product(_tools, "Saw");
        await SeedAsync(TestData.Movement(saw, _beta, 1, 3, StockMovementType.Receipt, 3, At(6)));
    }

    private Task<GetStockMovementsResult> Handle(GetStockMovementsQuery query, TestAccess? access = null)
    {
        var context = CreateContext();
        return new GetStockMovementsQueryHandler(
                new StockMovementRepository(context),
                new ProductRepository(context),
                new WarehouseRepository(context),
                new AppUserRepository(context),
                access ?? TestAccess.Administrator())
            .Handle(query, CancellationToken.None);
    }

    private static DateTimeOffset At(int hours) => TestData.BaseTime.AddHours(hours);
}
