using System.Text.Json;
using EcommercePlatform.Application.Common.Interfaces;
using Jint;
using Jint.Runtime;
using MediatR;

namespace EcommercePlatform.Infrastructure.Services.Ai;

public sealed class JintSandboxExecutor(
    ISender sender,
    ICurrentUser currentUser,
    IChatSessionStore sessionStore) : ICodeSandboxExecutor
{
    private const long MaxMemoryBytes = 4_000_000;
    private const int MaxStatements = 1_000;
    private const int MaxRecursionDepth = 32;
    private static readonly TimeSpan ExecutionTimeout = TimeSpan.FromSeconds(3);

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

            var outputJson = JsonSerializer.Serialize(clrValue ?? new { status = "ok" });
            return Task.FromResult(new SandboxExecutionResult(
                Success: true,
                OutputJson: outputJson));
        }
        catch (TimeoutException)
        {
            return Task.FromResult(new SandboxExecutionResult(
                Success: false,
                OutputJson: "{}",
                ErrorMessage: "Sandbox execution timed out (limit: 3s). Avoid infinite loops."));
        }
        catch (MemoryLimitExceededException)
        {
            return Task.FromResult(new SandboxExecutionResult(
                Success: false,
                OutputJson: "{}",
                ErrorMessage: "Sandbox memory limit exceeded (limit: 4MB)."));
        }
        catch (StatementsCountOverflowException)
        {
            return Task.FromResult(new SandboxExecutionResult(
                Success: false,
                OutputJson: "{}",
                ErrorMessage: "Sandbox statement limit exceeded (limit: 1000 statements)."));
        }
        catch (JavaScriptException jsEx)
        {
            return Task.FromResult(new SandboxExecutionResult(
                Success: false,
                OutputJson: "{}",
                ErrorMessage: $"JavaScript runtime error: {jsEx.Message}"));
        }
        catch (Exception ex)
        {
            return Task.FromResult(new SandboxExecutionResult(
                Success: false,
                OutputJson: "{}",
                ErrorMessage: $"Sandbox error: {ex.Message}"));
        }
    }
}
