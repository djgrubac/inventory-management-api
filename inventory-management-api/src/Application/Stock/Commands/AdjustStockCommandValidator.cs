using Inventory_Management.Domain.Enums;

namespace Microsoft.Extensions.DependencyInjection.WarehouseStock.Commands;

public class AdjustStockCommandValidator : AbstractValidator<AdjustStockCommand>
{
    public AdjustStockCommandValidator()
    {
        RuleFor(x => x.WarehouseUid).NotEmpty();
        RuleFor(x => x.ProductUid).NotEmpty();

        RuleFor(x => x.CountedQuantity)
            .GreaterThanOrEqualTo(0).WithMessage("Counted quantity can't be negative.");

        RuleFor(x => x.Reason).IsInEnum();

        RuleFor(x => x.Note)
            .Must(note => !string.IsNullOrWhiteSpace(note))
            .When(x => x.Reason == AdjustmentReason.Other)
            .WithMessage("A note is required when the reason is Other.");

        RuleFor(x => x.Note).MaximumLength(500);
    }
}
