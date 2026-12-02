using MediatR;

namespace EcommercePlatform.Application.Features.Chat.Commands.ClearChatSession;

public sealed record ClearChatSessionCommand(string SessionId) : IRequest;
