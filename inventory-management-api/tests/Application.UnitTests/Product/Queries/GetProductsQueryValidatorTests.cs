using FluentValidation.TestHelper;
using Microsoft.Extensions.DependencyInjection.Product.Queries.GetCollection;

namespace Inventory_Management.Application.UnitTests.Product.Queries;

public class GetProductsQueryValidatorTests
{
    [Test]
    public void ValidQuery_HasNoErrors()
    {
        var query = new GetProductsQuery { PageSize = 100, MaxStockQuantity = 0, Search = "x", CategoryUid = Guid.NewGuid() };

        new GetProductsQueryValidator().TestValidate(query).ShouldNotHaveAnyValidationErrors();
        new GetProductsQuery().PageNumber.Should().Be(1);
        new GetProductsQuery().PageSize.Should().Be(10);
    }

    [TestCase(0)]
    [TestCase(101)]
    public void PageSizeOutOfRange_HasError(int pageSize)
    {
        new GetProductsQueryValidator().TestValidate(new GetProductsQuery { PageSize = pageSize })
            .ShouldHaveValidationErrorFor(q => q.PageSize);
    }

    [Test]
    public void PageNumberZero_HasError()
    {
        new GetProductsQueryValidator().TestValidate(new GetProductsQuery { PageNumber = 0 })
            .ShouldHaveValidationErrorFor(q => q.PageNumber);
    }

    [Test]
    public void NegativeMaxStockQuantity_HasError()
    {
        new GetProductsQueryValidator().TestValidate(new GetProductsQuery { MaxStockQuantity = -1 })
            .ShouldHaveValidationErrorFor(q => q.MaxStockQuantity);
    }
}
