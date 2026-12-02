namespace EcommercePlatform.Application.Common.Interfaces;

public sealed record ChatConversationMessage(
    string Role,
    string Content,
    string? ToolCallId = null,
    string? ToolName = null,
    IReadOnlyList<LlmToolCall>? ToolCalls = null);

public sealed record PendingCheckoutState(
    string ConfirmationToken,
    Guid UserId,
    string ShippingRecipientName,
    string ShippingPhone,
    string ShippingAddress,
    string? Notes,
    decimal TotalAmount,
    string Summary,
    DateTimeOffset ExpiresAt);

public interface IChatSessionStore
{
    Task<IReadOnlyList<ChatConversationMessage>> GetHistoryAsync(
        Guid userId,
        string sessionId,
        CancellationToken cancellationToken = default);

    Task SaveHistoryAsync(
        Guid userId,
        string sessionId,
        IReadOnlyList<ChatConversationMessage> messages,
        CancellationToken cancellationToken = default);

    Task ClearHistoryAsync(
        Guid userId,
        string sessionId,
        CancellationToken cancellationToken = default);

    Task SavePendingCheckoutAsync(
        PendingCheckoutState pendingCheckout,
        CancellationToken cancellationToken = default);

    Task<PendingCheckoutState?> GetPendingCheckoutAsync(
        Guid userId,
        string confirmationToken,
        CancellationToken cancellationToken = default);

    Task<PendingCheckoutState?> GetLatestPendingCheckoutAsync(
        Guid userId,
        CancellationToken cancellationToken = default);

    Task RemovePendingCheckoutAsync(
        Guid userId,
        string confirmationToken,
        CancellationToken cancellationToken = default);
}
