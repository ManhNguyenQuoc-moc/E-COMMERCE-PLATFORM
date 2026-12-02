using EcommercePlatform.Application.Features.Orders.DTOs;
using MediatR;

namespace EcommercePlatform.Application.Features.Chat.Commands.ConfirmChatCheckout;

public sealed record ConfirmChatCheckoutCommand(string ConfirmationToken) : IRequest<OrderDto>;
