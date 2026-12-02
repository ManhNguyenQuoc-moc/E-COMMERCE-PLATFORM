namespace EcommercePlatform.Application.Features.Chat.DTOs;

public sealed record PendingCheckoutDto(
    string ConfirmationToken,
    decimal TotalAmount,
    string ShippingRecipientName,
    string ShippingPhone,
    string ShippingAddress,
    string Summary,
    DateTimeOffset ExpiresAt);

public sealed record ChatResponseDto(
    string SessionId,
    string Reply,
    PendingCheckoutDto? PendingCheckout,
    IReadOnlyList<string> ExecutedTools);
