using FluentValidation;

namespace EcommercePlatform.Application.Features.Chat.Commands.ConfirmChatCheckout;

public sealed class ConfirmChatCheckoutValidator : AbstractValidator<ConfirmChatCheckoutCommand>
{
    public ConfirmChatCheckoutValidator()
    {
        RuleFor(x => x.ConfirmationToken)
            .NotEmpty().WithMessage("Confirmation token is required.")
            .MaximumLength(128).WithMessage("Confirmation token is invalid.");
    }
}
