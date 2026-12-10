using FluentValidation.TestHelper;
using Inventory_Management.Domain.Enums;
using Microsoft.Extensions.DependencyInjection.WarehouseStock.Commands;

namespace Inventory_Management.Application.UnitTests.Stock.Commands;

public class AdjustStockCommandValidatorTests
{
    private readonly AdjustStockCommandValidator _validator = new();

    [Test]
    public void DamagedWithoutNote_HasNoErrors()
    {
        _validator.TestValidate(Command(5, AdjustmentReason.Damaged, null)).ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void NegativeCountedQuantity_HasError()
    {
        _validator.TestValidate(Command(-1, AdjustmentReason.StockCount, null))
            .ShouldHaveValidationErrorFor(c => c.CountedQuantity)
            .WithErrorMessage("Counted quantity can't be negative.");
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void OtherWithoutNote_HasError(string? note)
    {
        _validator.TestValidate(Command(5, AdjustmentReason.Other, note))
            .ShouldHaveValidationErrorFor(c => c.Note)
            .WithErrorMessage("A note is required when the reason is Other.");
    }

    [Test]
    public void OtherWithNote_HasNoErrors()
    {
        _validator.TestValidate(Command(5, AdjustmentReason.Other, "Returned by customer")).ShouldNotHaveAnyValidationErrors();
    }

    [Test]
    public void NoteLongerThan500_HasError()
    {
        _validator.TestValidate(Command(5, AdjustmentReason.Damaged, new string('x', 501)))
            .ShouldHaveValidationErrorFor(c => c.Note);
    }

    [Test]
    public void UnknownReason_HasError()
    {
        _validator.TestValidate(Command(5, (AdjustmentReason)99, null))
            .ShouldHaveValidationErrorFor(c => c.Reason);
    }

    [Test]
    public void EmptyUids_HaveErrors()
    {
        var result = _validator.TestValidate(new AdjustStockCommand(Guid.Empty, Guid.Empty, 5, AdjustmentReason.Damaged, null));

        result.ShouldHaveValidationErrorFor(c => c.WarehouseUid);
        result.ShouldHaveValidationErrorFor(c => c.ProductUid);
    }

    private static AdjustStockCommand Command(int counted, AdjustmentReason reason, string? note) =>
        new(Guid.NewGuid(), Guid.NewGuid(), counted, reason, note);
}
