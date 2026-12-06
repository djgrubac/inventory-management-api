using FluentValidation;
using Inventory_Management.Domain.Enums;

namespace Microsoft.Extensions.DependencyInjection.Order.Commands.Create;

public class OrderCreateCommandValidator : AbstractValidator<OrderCreateCommand>
{
    public OrderCreateCommandValidator()
    {
        RuleFor(x => x.WarehouseUid)
            .NotEmpty();
        // OrderType is an enum and we rely on model binding to reject invalid values.

        When(x => x.Type == OrderType.Transfer, () =>
        {
            RuleFor(x => x.DestinationWarehouseUid)
                .Must(uid => uid.HasValue && uid.Value != Guid.Empty)
                .WithMessage("A transfer needs a destination warehouse.")
                .DependentRules(() =>
                    RuleFor(x => x.DestinationWarehouseUid)
                        .Must((command, uid) => uid != command.WarehouseUid)
                        .WithMessage("A transfer's destination must be a different warehouse."));
        }).Otherwise(() =>
        {
            RuleFor(x => x.DestinationWarehouseUid)
                .Null()
                .WithMessage("Only transfers have a destination warehouse.");
        });
    }
}
