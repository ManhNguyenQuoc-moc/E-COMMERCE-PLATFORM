using FluentValidation;

namespace EcommercePlatform.Application.Features.Chat.Commands.SendChatMessage;

public sealed class SendChatMessageValidator : AbstractValidator<SendChatMessageCommand>
{
    public SendChatMessageValidator()
    {
        RuleFor(x => x.Message)
            .NotEmpty().WithMessage("Message is required.")
            .MaximumLength(2000).WithMessage("Message cannot exceed 2000 characters.");

        RuleFor(x => x.SessionId)
            .MaximumLength(64).WithMessage("SessionId cannot exceed 64 characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.SessionId));
    }
}
