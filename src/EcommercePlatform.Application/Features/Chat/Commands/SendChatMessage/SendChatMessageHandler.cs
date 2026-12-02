using System.Diagnostics;
using System.Text.RegularExpressions;
using EcommercePlatform.Application.Common.Interfaces;
using EcommercePlatform.Application.Features.Chat.DTOs;
using MediatR;

namespace EcommercePlatform.Application.Features.Chat.Commands.SendChatMessage;

public sealed partial class SendChatMessageHandler(
    ICurrentUser currentUser,
    IChatSessionStore sessionStore,
    ILlmChatClient llmChatClient,
    IMcpToolInvoker mcpToolInvoker,
    IChatTraceBroadcaster? traceBroadcaster = null) : IRequestHandler<SendChatMessageCommand, ChatResponseDto>
{
    private const int MaxToolIterations = 4;
    private const int MaxStoredMessages = 16;

    private const string SystemPrompt = """
        Bạn là trợ lý mua sắm của E-Commerce Platform, luôn trả lời ngắn gọn, trung thực bằng tiếng Việt.
        Bạn dùng MCP Code Mode với tool `run_shop_code(code)` để chạy JavaScript đồng bộ (KHÔNG dùng async/await) trong Jint Sandbox.
        Object `shop` có sẵn các hàm sau:
        - `shop.searchProducts({ search?, minPrice?, maxPrice?, page?, size? })` -> trả về mảng `{ id, name, sku, price, stockQuantity, categoryName }`.
        - `shop.getProductRating(productId)` -> `{ productId, averageRating, totalReviews }`.
        - `shop.getCart()` -> `{ items: [{ cartItemId, productId, productName, unitPrice, quantity, lineTotal }], totalItems, subTotal, discountAmount, totalAmount }`.
        - `shop.addToCart(productId, quantity)` -> truyền đúng 2 tham số `(string productId, number quantity)` -> `{ totalItems, subTotal, totalAmount }`.
        - `shop.updateCartItem(cartItemId, quantity)` -> truyền `(string cartItemId, number quantity)`.
        - `shop.applyCoupon(code)` -> `{ subTotal, discountAmount, totalAmount }`.
        - `shop.prepareCheckout({ recipientName, phone, address, notes? })` -> tạo bản nháp đơn hàng `{ confirmationToken, totalAmount, expiresInSeconds, summary }`.

        VÍ DỤ CHUẨN khi tìm món rẻ nhất còn hàng và thêm 2 cái vào giỏ:
        ```js
        const items = shop.searchProducts({ size: 50 }).filter(p => p.stockQuantity >= 2).sort((a, b) => a.price - b.price);
        if (items.length === 0) return { found: false };
        const best = items[0];
        const cart = shop.addToCart(best.id, 2);
        return { added: best.name, unitPrice: best.price, cartTotal: cart.totalAmount };
        ```

        QUY TẮC BẮT BUỘC:
        1. Luôn kết thúc script trong `run_shop_code` bằng `return ...;`.
        2. Nếu `run_shop_code` trả về `success: false`, hãy đọc `error`, sửa lại JS và gọi `run_shop_code` lại; tuyệt đối KHÔNG tự bịa kết quả giả!
        3. Khi khách muốn đặt hàng, thu thập đủ tên, SĐT, địa chỉ rồi gọi `shop.prepareCheckout(...)` và mời khách bấm xác nhận.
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

        var traceId = Guid.NewGuid().ToString("N")[..8];
        var sw = Stopwatch.StartNew();

        void Emit(int step, string stage, string status, string title, string? detail = null)
        {
            traceBroadcaster?.Publish(new ChatTraceEvent(
                TraceId: traceId,
                SessionId: sessionId,
                Step: step,
                Stage: stage,
                Status: status,
                Title: title,
                Detail: detail,
                ElapsedMs: sw.ElapsedMilliseconds,
                Timestamp: DateTimeOffset.UtcNow));
        }

        Emit(1, "REQUEST", "active", "Nhận yêu cầu từ API (Swagger / FE)", request.Message.Trim());

        var persistedHistory = await sessionStore.GetHistoryAsync(userId, sessionId, cancellationToken);
        Emit(1, "REQUEST", "done", $"Đã nạp Redis Memory ({persistedHistory.Count} tin nhắn cũ)", request.Message.Trim());

        Emit(2, "MCP_DISCOVER", "active", "MCP Client đang gọi ListToolsAsync tới /mcp...");
        var mcpTools = await mcpToolInvoker.ListToolsAsync(cancellationToken);
        Emit(2, "MCP_DISCOVER", "done", $"MCP Server trả về {mcpTools.Count} tools", string.Join(", ", mcpTools.Select(t => t.Name)));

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
            var turnNum = iteration + 1;
            Emit(3, "LLM_CALL", "active", $"Đang gọi Ollama (Lượt #{turnNum})...", $"Gửi {workingMessages.Count} messages + {mcpTools.Count} MCP tools");

            var llmResponse = await llmChatClient.CompleteAsync(workingMessages, mcpTools, cancellationToken);

            if (llmResponse.ToolCalls.Count == 0)
            {
                finalReply = CleanModelReply(llmResponse.Content);
                Emit(3, "LLM_CALL", "done", $"Ollama hoàn tất trả lời (Lượt #{turnNum})");
                break;
            }

            Emit(3, "LLM_CALL", "done", $"Ollama quyết định gọi {llmResponse.ToolCalls.Count} MCP tool (Lượt #{turnNum})",
                string.Join(", ", llmResponse.ToolCalls.Select(c => c.Name)));

            workingMessages.Add(new(
                Role: "assistant",
                Content: llmResponse.Content ?? string.Empty,
                ToolCalls: llmResponse.ToolCalls));

            foreach (var toolCall in llmResponse.ToolCalls)
            {
                executedTools.Add(toolCall.Name);
                Emit(4, "MCP_SANDBOX", "active", $"Đang chạy MCP Tool: {toolCall.Name}", toolCall.ArgumentsJson);

                string toolResult;
                var toolSw = Stopwatch.StartNew();
                try
                {
                    toolResult = await mcpToolInvoker.CallToolAsync(
                        toolCall.Name,
                        toolCall.ArgumentsJson,
                        cancellationToken);
                    toolSw.Stop();
                    Emit(4, "MCP_SANDBOX", "done", $"MCP Tool {toolCall.Name} xong trong {toolSw.ElapsedMilliseconds}ms", toolResult);
                }
                catch (Exception ex)
                {
                    toolSw.Stop();
                    toolResult = $"{{\"error\":\"{ex.Message.Replace("\"", "'")}\"}}";
                    Emit(4, "MCP_SANDBOX", "error", $"MCP Tool {toolCall.Name} lỗi ({toolSw.ElapsedMilliseconds}ms)", ex.Message);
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

        var updatedHistory = TrimHistoryPreservingToolPairs(
            workingMessages
                .Skip(1) // exclude system prompt
                .Append(new ChatConversationMessage("assistant", finalReply))
                .ToList(),
            MaxStoredMessages);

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

        Emit(5, "COMPLETED", "done", $"Hoàn tất toàn bộ pipeline ({sw.ElapsedMilliseconds}ms)", finalReply);

        return new ChatResponseDto(sessionId, finalReply, pendingDto, executedTools);
    }

    private static List<ChatConversationMessage> TrimHistoryPreservingToolPairs(
        List<ChatConversationMessage> messages,
        int maxCount)
    {
        const int maxToolContentLength = 800;

        var normalized = messages.Select(m =>
            m.Role == "tool" && m.Content.Length > maxToolContentLength
                ? m with { Content = m.Content[..maxToolContentLength] + "..." }
                : m).ToList();

        var startIndex = Math.Max(0, normalized.Count - maxCount);

        // Always start saved history on a `user` turn so tool_calls/tool messages are never orphaned
        while (startIndex < normalized.Count && normalized[startIndex].Role != "user")
        {
            startIndex++;
        }

        return normalized.Skip(startIndex).ToList();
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
