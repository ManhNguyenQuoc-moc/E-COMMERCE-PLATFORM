namespace EcommercePlatform.Application.Common.Interfaces;

public interface IMcpToolInvoker
{
    Task<IReadOnlyList<LlmToolDefinition>> ListToolsAsync(
        CancellationToken cancellationToken = default);

    Task<string> CallToolAsync(
        string toolName,
        string argumentsJson,
        CancellationToken cancellationToken = default);
}
