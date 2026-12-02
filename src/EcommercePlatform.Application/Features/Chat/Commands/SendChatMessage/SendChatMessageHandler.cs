using System.Text.RegularExpressions;
using EcommercePlatform.Application.Common.Interfaces;
using EcommercePlatform.Application.Features.Chat.DTOs;
using MediatR;

namespace EcommercePlatform.Application.Features.Chat.Commands.SendChatMessage;

public sealed partial class SendChatMessageHandler(
    ICurrentUser currentUser,
    IChatSessionStore sessionStore,
    ILlmChatClient llmChatClient,
    IMcpToolInvoker mcpToolInvoker) : IRequestHandler<SendChatMessageCommand, ChatResponseDto>
{
    private const int MaxToolIterations = 4;
    private const int MaxStoredMessages = 16;

    private const string SystemPrompt = """
        Bạn là trợ lý mua sắm thông minh của nền tảng E-Commerce Platform, luôn trả lời ngắn gọn, lịch sự bằng tiếng Việt.
        Bạn kết nối với cửa hàng thông qua giao thức MCP Code Mode gồm 2 công cụ:
        - `get_shop_api_docs`: xem tài liệu các hàm JavaScript `shop.*` có sẵn.
        - `run_shop_code`: viết và chạy 1 đoạn JavaScript ngắn trong Sandbox để tìm kiếm, lọc sản phẩm, kiểm tra đánh giá, thêm giỏ hàng, áp mã giảm giá hoặc chuẩn bị bản nháp đơn hàng (`shop.prepareCheckout(...)`).

        QUY TẮC BẮT BUỘC:
        1. Khi cần dữ liệu cửa hàng hoặc thao tác giỏ hàng/đặt hàng, hãy viết 1 đoạn JS gọn trong `run_shop_code` xử lý nhiều bước cùng lúc và chỉ `return` kết quả gọn nhẹ.
        2. Nếu `run_shop_code` báo lỗi cú pháp/runtime, hãy đọc lỗi và tự sửa lại đoạn JS rồi gọi lại 1 lần nữa.
        3. KHÔNG BAO GIỜ tự bịa thông tin sản phẩm, giá tiền hay mã đơn hàng.
        4. Khi khách muốn đặt hàng, hãy thu thập đủ tên người nhận, số điện thoại và địa chỉ giao hàng, sau đó gọi `shop.prepareCheckout(...)` để tạo bản nháp đơn hàng và mời khách bấm xác nhận (KHÔNG tự chốt đơn thật).
        """;

    public async Task<ChatResponseDto> Handle(
        SendChatMessageCommand request,
        CancellationToken cancellationToken)
    {
        var userId = currentUser.UserGuid
            ?? throw new UnauthorizedAccessException("Authenticated user context is required.");

        var sessionId = string.IsNullOrWhiteSpace(request.SessionId)
            ? Guid.NewGuid().ToString("N")
            : request.SessionId.Trim();

        var persistedHistory = await sessionStore.GetHistoryAsync(userId, sessionId, cancellationToken);
        var mcpTools = await mcpToolInvoker.ListToolsAsync(cancellationToken);

        var workingMessages = new List<ChatConversationMessage>
        {
            new("system", SystemPrompt)
        };
        workingMessages.AddRange(persistedHistory);
        workingMessages.Add(new("user", request.Message.Trim()));

        var executedTools = new List<string>();
        string finalReply = string.Empty;

        for (var iteration = 0; iteration < MaxToolIterations; iteration++)
        {
            var llmResponse = await llmChatClient.CompleteAsync(workingMessages, mcpTools, cancellationToken);

            if (llmResponse.ToolCalls.Count == 0)
            {
                finalReply = CleanModelReply(llmResponse.Content);
                break;
            }

            workingMessages.Add(new(
                Role: "assistant",
                Content: llmResponse.Content ?? string.Empty,
                ToolCalls: llmResponse.ToolCalls));

            foreach (var toolCall in llmResponse.ToolCalls)
            {
                executedTools.Add(toolCall.Name);
                string toolResult;
                try
                {
                    toolResult = await mcpToolInvoker.CallToolAsync(
                        toolCall.Name,
                        toolCall.ArgumentsJson,
                        cancellationToken);
                }
                catch (Exception ex)
                {
                    toolResult = $"{{\"error\":\"{ex.Message.Replace("\"", "'")}\"}}";
                }

                workingMessages.Add(new(
                    Role: "tool",
                    Content: toolResult,
                    ToolCallId: toolCall.Id,
                    ToolName: toolCall.Name));
            }
        }

        if (string.IsNullOrWhiteSpace(finalReply))
        {
            finalReply = "Tôi đã xử lý yêu cầu của bạn nhưng chưa tạo được câu trả lời hoàn chỉnh. Bạn vui lòng thử lại giúp tôi nhé.";
        }

        var updatedHistory = persistedHistory
            .Append(new ChatConversationMessage("user", request.Message.Trim()))
            .Append(new ChatConversationMessage("assistant", finalReply))
            .TakeLast(MaxStoredMessages)
            .ToList();

        await sessionStore.SaveHistoryAsync(userId, sessionId, updatedHistory, cancellationToken);

        var latestPending = await sessionStore.GetLatestPendingCheckoutAsync(userId, cancellationToken);
        PendingCheckoutDto? pendingDto = latestPending is not null && latestPending.ExpiresAt > DateTimeOffset.UtcNow
            ? new PendingCheckoutDto(
                latestPending.ConfirmationToken,
                latestPending.TotalAmount,
                latestPending.ShippingRecipientName,
                latestPending.ShippingPhone,
                latestPending.ShippingAddress,
                latestPending.Summary,
                latestPending.ExpiresAt)
            : null;

        return new ChatResponseDto(sessionId, finalReply, pendingDto, executedTools);
    }

    private static string CleanModelReply(string? rawContent)
    {
        if (string.IsNullOrWhiteSpace(rawContent))
        {
            return string.Empty;
        }

        var cleaned = ThinkBlockRegex().Replace(rawContent, string.Empty).Trim();
        return cleaned;
    }

    [GeneratedRegex(@"<think>[\s\S]*?</think>", RegexOptions.IgnoreCase)]
    private static partial Regex ThinkBlockRegex();
}
