using EcommercePlatform.Application.Common.Interfaces;
using MediatR;

namespace EcommercePlatform.Application.Features.Chat.Commands.ClearChatSession;

public sealed class ClearChatSessionHandler(
    ICurrentUser currentUser,
    IChatSessionStore sessionStore) : IRequestHandler<ClearChatSessionCommand>
{
    public async Task Handle(ClearChatSessionCommand request, CancellationToken cancellationToken)
    {
        var userId = currentUser.UserGuid
            ?? throw new UnauthorizedAccessException("Authenticated user context is required.");

        await sessionStore.ClearHistoryAsync(userId, request.SessionId.Trim(), cancellationToken);
    }
}
