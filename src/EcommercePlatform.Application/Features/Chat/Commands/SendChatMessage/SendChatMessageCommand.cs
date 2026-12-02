using EcommercePlatform.Application.Features.Chat.DTOs;
using MediatR;

namespace EcommercePlatform.Application.Features.Chat.Commands.SendChatMessage;

public sealed record SendChatMessageCommand(
    string Message,
    string? SessionId = null) : IRequest<ChatResponseDto>;
