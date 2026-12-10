using FluentValidation.TestHelper;
using Microsoft.Extensions.DependencyInjection.WarehouseStock.Queries.GetMovements;

namespace Inventory_Management.Application.UnitTests.Stock;

public class GetStockMovementsQueryValidatorTests
{
    private static readonly DateTimeOffset Noon = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void ValidQuery_HasNoErrors()
    {
        var query = new GetStockMovementsQuery { ProductUid = Guid.NewGuid(), From = Noon, To = Noon.AddDays(1), PageSize = 100 };

        new GetStockMovementsQueryValidator().TestValidate(query).ShouldNotHaveAnyValidationErrors();
        new GetStockMovementsQuery().PageSize.Should().Be(25);
    }

    [Test]
    public void EmptyProductUid_HasError()
    {
        new GetStockMovementsQueryValidator().TestValidate(new GetStockMovementsQuery())
            .ShouldHaveValidationErrorFor(q => q.ProductUid);
    }

    [TestCase(0)]
    [TestCase(101)]
    public void PageSizeOutOfRange_HasError(int pageSize)
    {
        new GetStockMovementsQueryValidator().TestValidate(new GetStockMovementsQuery { ProductUid = Guid.NewGuid(), PageSize = pageSize })
            .ShouldHaveValidationErrorFor(q => q.PageSize);
    }

    [Test]
    public void PageNumberZero_HasError()
    {
        new GetStockMovementsQueryValidator().TestValidate(new GetStockMovementsQuery { ProductUid = Guid.NewGuid(), PageNumber = 0 })
            .ShouldHaveValidationErrorFor(q => q.PageNumber);
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void ToNotAfterFrom_HasError(int hours)
    {
        new GetStockMovementsQueryValidator().TestValidate(new GetStockMovementsQuery { ProductUid = Guid.NewGuid(), From = Noon, To = Noon.AddHours(hours) })
            .ShouldHaveValidationErrorFor(q => q.To);
    }
}
