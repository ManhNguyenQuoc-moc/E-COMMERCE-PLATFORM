namespace EcommercePlatform.Application.Common.Interfaces;

public sealed record SandboxExecutionResult(
    bool Success,
    string OutputJson,
    string? ErrorMessage = null);

public interface ICodeSandboxExecutor
{
    Task<SandboxExecutionResult> ExecuteAsync(
        string javascriptCode,
        CancellationToken cancellationToken = default);
}
