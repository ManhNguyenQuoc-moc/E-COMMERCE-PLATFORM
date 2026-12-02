using EcommercePlatform.Application.Common.Interfaces;

namespace EcommercePlatform.Infrastructure.Services.Ai;

public sealed class RedisChatSessionStore(ICacheService cacheService) : IChatSessionStore
{
    private static readonly TimeSpan HistoryTtl = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan PendingCheckoutTtl = TimeSpan.FromMinutes(5);

    public async Task<IReadOnlyList<ChatConversationMessage>> GetHistoryAsync(
        Guid userId,
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        var history = await cacheService.GetAsync<List<ChatConversationMessage>>(
            BuildHistoryKey(userId, sessionId),
            cancellationToken);

        return history ?? [];
    }

    public Task SaveHistoryAsync(
        Guid userId,
        string sessionId,
        IReadOnlyList<ChatConversationMessage> messages,
        CancellationToken cancellationToken = default)
    {
        return cacheService.SetAsync(
            BuildHistoryKey(userId, sessionId),
            messages.ToList(),
            HistoryTtl,
            cancellationToken);
    }

    public Task ClearHistoryAsync(
        Guid userId,
        string sessionId,
        CancellationToken cancellationToken = default)
    {
        return cacheService.RemoveAsync(BuildHistoryKey(userId, sessionId), cancellationToken);
    }

    public async Task SavePendingCheckoutAsync(
        PendingCheckoutState pendingCheckout,
        CancellationToken cancellationToken = default)
    {
        await cacheService.SetAsync(
            BuildPendingKey(pendingCheckout.UserId, pendingCheckout.ConfirmationToken),
            pendingCheckout,
            PendingCheckoutTtl,
            cancellationToken);

        await cacheService.SetAsync(
            BuildLatestPendingKey(pendingCheckout.UserId),
            pendingCheckout,
            PendingCheckoutTtl,
            cancellationToken);
    }

    public Task<PendingCheckoutState?> GetPendingCheckoutAsync(
        Guid userId,
        string confirmationToken,
        CancellationToken cancellationToken = default)
    {
        return cacheService.GetAsync<PendingCheckoutState>(
            BuildPendingKey(userId, confirmationToken),
            cancellationToken);
    }

    public Task<PendingCheckoutState?> GetLatestPendingCheckoutAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        return cacheService.GetAsync<PendingCheckoutState>(
            BuildLatestPendingKey(userId),
            cancellationToken);
    }

    public async Task RemovePendingCheckoutAsync(
        Guid userId,
        string confirmationToken,
        CancellationToken cancellationToken = default)
    {
        await cacheService.RemoveAsync(BuildPendingKey(userId, confirmationToken), cancellationToken);
        await cacheService.RemoveAsync(BuildLatestPendingKey(userId), cancellationToken);
    }

    private static string BuildHistoryKey(Guid userId, string sessionId) =>
        $"chat:history:{userId:N}:{sessionId}";

    private static string BuildPendingKey(Guid userId, string token) =>
        $"chat:pending-checkout:{userId:N}:{token}";

    private static string BuildLatestPendingKey(Guid userId) =>
        $"chat:pending-checkout-latest:{userId:N}";
}
