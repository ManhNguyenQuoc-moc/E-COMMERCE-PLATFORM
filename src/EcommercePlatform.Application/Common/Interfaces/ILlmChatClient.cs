namespace EcommercePlatform.Application.Common.Interfaces;

public sealed record LlmToolDefinition(
    string Name,
    string Description,
    string ParametersJsonSchema);

public sealed record LlmToolCall(
    string Id,
    string Name,
    string ArgumentsJson);

public sealed record LlmChatResponse(
    string? Content,
    IReadOnlyList<LlmToolCall> ToolCalls);

public interface ILlmChatClient
{
    Task<LlmChatResponse> CompleteAsync(
        IReadOnlyList<ChatConversationMessage> messages,
        IReadOnlyList<LlmToolDefinition> tools,
        CancellationToken cancellationToken = default);
}
