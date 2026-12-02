using EcommercePlatform.Application.Common.Interfaces;
using EcommercePlatform.Application.Features.Chat.Commands.SendChatMessage;
using Moq;

namespace EcommercePlatform.UnitTests.Features.Chat;

public sealed class SendChatMessageHandlerTests
{
    private readonly Mock<ICurrentUser> _currentUserMock = new();
    private readonly Mock<IChatSessionStore> _sessionStoreMock = new();
    private readonly Mock<ILlmChatClient> _llmMock = new();
    private readonly Mock<IMcpToolInvoker> _mcpMock = new();

    [Fact]
    public async Task Handle_ShouldExecuteMcpToolLoop_StripThinkTags_AndPersistHistory()
    {
        var userId = Guid.NewGuid();
        _currentUserMock.Setup(x => x.UserGuid).Returns(userId);
        _sessionStoreMock
            .Setup(x => x.GetHistoryAsync(userId, "sess-1", It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _sessionStoreMock
            .Setup(x => x.GetLatestPendingCheckoutAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((PendingCheckoutState?)null);

        _mcpMock
            .Setup(x => x.ListToolsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new LlmToolDefinition("run_shop_code", "Run JS in sandbox", """{"type":"object","properties":{"code":{"type":"string"}}}""")
            ]);

        _mcpMock
            .Setup(x => x.CallToolAsync("run_shop_code", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("""{"count":1,"cheapestName":"Serum Vitamin C"}""");

        _llmMock
            .SetupSequence(x => x.CompleteAsync(
                It.IsAny<IReadOnlyList<ChatConversationMessage>>(),
                It.IsAny<IReadOnlyList<LlmToolDefinition>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new LlmChatResponse(
                Content: null,
                ToolCalls: [new LlmToolCall("call_1", "run_shop_code", """{"code":"return shop.searchProducts();"}""")]))
            .ReturnsAsync(new LlmChatResponse(
                Content: "<think>checking result</think>Tôi tìm thấy sản phẩm Serum Vitamin C giá 250.000 VNĐ ạ!",
                ToolCalls: []));

        var handler = new SendChatMessageHandler(
            _currentUserMock.Object,
            _sessionStoreMock.Object,
            _llmMock.Object,
            _mcpMock.Object);

        var response = await handler.Handle(new SendChatMessageCommand("Tìm giúp tôi serum dưới 500k", "sess-1"), CancellationToken.None);

        Assert.Equal("sess-1", response.SessionId);
        Assert.Equal("Tôi tìm thấy sản phẩm Serum Vitamin C giá 250.000 VNĐ ạ!", response.Reply);
        Assert.Single(response.ExecutedTools);
        Assert.Equal("run_shop_code", response.ExecutedTools[0]);
        Assert.Null(response.PendingCheckout);

        _sessionStoreMock.Verify(
            x => x.SaveHistoryAsync(
                userId,
                "sess-1",
                It.Is<IReadOnlyList<ChatConversationMessage>>(h =>
                    h.Count == 4 &&
                    h[0].Role == "user" &&
                    h[1].Role == "assistant" && h[1].ToolCalls != null && h[1].ToolCalls!.Count == 1 &&
                    h[2].Role == "tool" &&
                    h[3].Role == "assistant"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Handle_ShouldThrowUnauthorized_WhenUserNotAuthenticated()
    {
        _currentUserMock.Setup(x => x.UserGuid).Returns((Guid?)null);

        var handler = new SendChatMessageHandler(
            _currentUserMock.Object,
            _sessionStoreMock.Object,
            _llmMock.Object,
            _mcpMock.Object);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            handler.Handle(new SendChatMessageCommand("Xin chào"), CancellationToken.None));
    }
}
