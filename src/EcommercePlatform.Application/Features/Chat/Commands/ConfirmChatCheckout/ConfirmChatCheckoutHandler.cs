using EcommercePlatform.Application.Common.Interfaces;
using EcommercePlatform.Application.Features.Orders.Commands.Checkout;
using EcommercePlatform.Application.Features.Orders.DTOs;
using EcommercePlatform.Domain.Exceptions;
using MediatR;

namespace EcommercePlatform.Application.Features.Chat.Commands.ConfirmChatCheckout;

public sealed class ConfirmChatCheckoutHandler(
    ICurrentUser currentUser,
    IChatSessionStore sessionStore,
    ISender sender) : IRequestHandler<ConfirmChatCheckoutCommand, OrderDto>
{
    public async Task<OrderDto> Handle(
        ConfirmChatCheckoutCommand request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserGuid
            ?? throw new UnauthorizedAccessException("Authenticated user context is required.");

        var pending = await sessionStore.GetPendingCheckoutAsync(
            userId,
            request.ConfirmationToken.Trim(),
            cancellationToken);

        if (pending is null || pending.ExpiresAt <= DateTimeOffset.UtcNow)
        {
            throw new NotFoundException("PendingCheckout", request.ConfirmationToken);
        }

        // Remove confirmation token before dispatching checkout to prevent duplicate orders
        await sessionStore.RemovePendingCheckoutAsync(userId, pending.ConfirmationToken, cancellationToken);

        return await sender.Send(
            new CheckoutCommand(
                pending.ShippingRecipientName,
                pending.ShippingPhone,
                pending.ShippingAddress,
                pending.Notes),
            cancellationToken);
    }
}
