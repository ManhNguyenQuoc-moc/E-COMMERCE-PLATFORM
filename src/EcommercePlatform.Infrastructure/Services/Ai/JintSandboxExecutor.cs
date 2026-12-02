using System.Text.Encodings.Web;
using System.Text.Json;
using EcommercePlatform.Application.Common.Interfaces;
using Jint;
using Jint.Runtime;
using MediatR;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace EcommercePlatform.Infrastructure.Services.Ai;

public sealed class JintSandboxExecutor(
    ISender sender,
    ICurrentUser currentUser,
    IChatSessionStore sessionStore,
    ILogger<JintSandboxExecutor>? logger = null) : ICodeSandboxExecutor
{
    private readonly ILogger<JintSandboxExecutor> _logger = logger ?? NullLogger<JintSandboxExecutor>.Instance;
    private const long MaxMemoryBytes = 4_000_000;
    private const int MaxStatements = 1_000;
    private const int MaxRecursionDepth = 32;
    private static readonly TimeSpan ExecutionTimeout = TimeSpan.FromSeconds(3);
    private static readonly JsonSerializerOptions OutputJsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public Task<SandboxExecutionResult> ExecuteAsync(
        string javascriptCode,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(javascriptCode))
        {
            return Task.FromResult(new SandboxExecutionResult(
                Success: false,
                OutputJson: "{}",
                ErrorMessage: "JavaScript code cannot be empty."));
        }

        try
        {
            var bridge = new ShopSandboxBridge(sender, currentUser, sessionStore, cancellationToken);

            var engine = new Engine(options =>
            {
                options.Strict(true);
                options.LimitMemory(MaxMemoryBytes);
                options.TimeoutInterval(ExecutionTimeout);
                options.MaxStatements(MaxStatements);
                options.LimitRecursion(MaxRecursionDepth);
                options.CancellationToken(cancellationToken);
                // Explicitly do NOT call AllowClr(): blocks filesystem, network, reflection, and environment access.
            });

            engine.SetValue("shop", bridge);

            // Wrap in an IIFE so top-level `return ...;` works naturally for LLM-generated scripts
            var wrappedCode = $"(function() {{\n{javascriptCode}\n}})();";
            var jsResult = engine.Evaluate(wrappedCode);
            var clrValue = jsResult.ToObject();

            var outputJson = JsonSerializer.Serialize(clrValue ?? new { status = "ok" }, OutputJsonOptions);
            _logger.LogInformation("JintSandbox succeeded. Code: {Code} | Output: {Output}", javascriptCode, outputJson);
            return Task.FromResult(new SandboxExecutionResult(
                Success: true,
                OutputJson: outputJson));
        }
        catch (TimeoutException)
        {
            _logger.LogWarning("JintSandbox timed out. Code: {Code}", javascriptCode);
            return Task.FromResult(new SandboxExecutionResult(
                Success: false,
                OutputJson: "{}",
                ErrorMessage: "Sandbox execution timed out (limit: 3s). Avoid infinite loops."));
        }
        catch (MemoryLimitExceededException)
        {
            _logger.LogWarning("JintSandbox memory limit exceeded. Code: {Code}", javascriptCode);
            return Task.FromResult(new SandboxExecutionResult(
                Success: false,
                OutputJson: "{}",
                ErrorMessage: "Sandbox memory limit exceeded (limit: 4MB)."));
        }
        catch (StatementsCountOverflowException)
        {
            _logger.LogWarning("JintSandbox statement limit exceeded. Code: {Code}", javascriptCode);
            return Task.FromResult(new SandboxExecutionResult(
                Success: false,
                OutputJson: "{}",
                ErrorMessage: "Sandbox statement limit exceeded (limit: 1000 statements)."));
        }
        catch (JavaScriptException jsEx)
        {
            _logger.LogWarning("JintSandbox JS runtime error: {Error} | Code: {Code}", jsEx.Message, javascriptCode);
            return Task.FromResult(new SandboxExecutionResult(
                Success: false,
                OutputJson: "{}",
                ErrorMessage: $"JavaScript runtime error: {jsEx.Message}"));
        }
        catch (Exception ex)
        {
            _logger.LogWarning("JintSandbox error: {Error} | Code: {Code}", ex.Message, javascriptCode);
            return Task.FromResult(new SandboxExecutionResult(
                Success: false,
                OutputJson: "{}",
                ErrorMessage: $"Sandbox error: {ex.Message}"));
        }
    }
}
