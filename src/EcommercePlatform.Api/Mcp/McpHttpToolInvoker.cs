using System.Text.Json;
using EcommercePlatform.Application.Common.Interfaces;
using EcommercePlatform.Infrastructure.Services.Ai;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace EcommercePlatform.Api.Mcp;

/// <summary>
/// Real MCP Client using ModelContextProtocol.Client over Streamable HTTP (/mcp),
/// forwarding the authenticated user's Bearer JWT token to the MCP Server.
/// </summary>
public sealed class McpHttpToolInvoker(
    IHttpContextAccessor httpContextAccessor,
    IOptions<OllamaOptions> options) : IMcpToolInvoker
{
    private readonly OllamaOptions _options = options.Value;

    public async Task<IReadOnlyList<LlmToolDefinition>> ListToolsAsync(
        CancellationToken cancellationToken = default)
    {
        await using var client = await CreateClientAsync(cancellationToken);
        var tools = await client.ListToolsAsync(cancellationToken: cancellationToken);

        return tools.Select(t => new LlmToolDefinition(
            Name: t.Name,
            Description: t.Description ?? string.Empty,
            ParametersJsonSchema: t.JsonSchema.ValueKind == JsonValueKind.Undefined
                ? """{"type":"object","properties":{}}"""
                : t.JsonSchema.GetRawText()))
            .ToList();
    }

    public async Task<string> CallToolAsync(
        string toolName,
        string argumentsJson,
        CancellationToken cancellationToken = default)
    {
        await using var client = await CreateClientAsync(cancellationToken);

        var args = ParseArguments(argumentsJson);
        var result = await client.CallToolAsync(
            toolName,
            args,
            cancellationToken: cancellationToken);

        var textParts = result.Content
            .OfType<TextContentBlock>()
            .Select(c => c.Text)
            .Where(t => !string.IsNullOrWhiteSpace(t));

        return string.Join("\n", textParts);
    }

    private async Task<McpClient> CreateClientAsync(CancellationToken cancellationToken)
    {
        var endpoint = ResolveMcpEndpoint();
        var headers = new Dictionary<string, string>();

        var authHeader = httpContextAccessor.HttpContext?.Request.Headers.Authorization.ToString();
        if (!string.IsNullOrWhiteSpace(authHeader))
        {
            headers["Authorization"] = authHeader;
        }

        var transport = new HttpClientTransport(new HttpClientTransportOptions
        {
            Endpoint = endpoint,
            AdditionalHeaders = headers
        });

        return await McpClient.CreateAsync(transport, cancellationToken: cancellationToken);
    }

    private Uri ResolveMcpEndpoint()
    {
        if (!string.IsNullOrWhiteSpace(_options.McpServerUrl))
        {
            return new Uri(_options.McpServerUrl);
        }

        // Inside containers (e.g. Docker mapping host 5080 -> container 8080),
        // Request.Host carries the external port (5080), while Kestrel listens on ASPNETCORE_HTTP_PORTS (8080).
        var httpPorts = Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS");
        if (!string.IsNullOrWhiteSpace(httpPorts))
        {
            var firstPort = httpPorts.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
            if (int.TryParse(firstPort, out var containerPort))
            {
                return new Uri($"http://127.0.0.1:{containerPort}/mcp");
            }
        }

        var req = httpContextAccessor.HttpContext?.Request;
        if (req is not null && req.Host.HasValue)
        {
            var scheme = req.Scheme;
            var host = req.Host.Host is "localhost" or "127.0.0.1"
                ? $"127.0.0.1:{req.Host.Port ?? (scheme == "https" ? 443 : 80)}"
                : req.Host.Value;
            return new Uri($"{scheme}://{host}/mcp");
        }

        return new Uri("http://127.0.0.1:5185/mcp");
    }

    private static Dictionary<string, object?> ParseArguments(string argumentsJson)
    {
        var dict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(argumentsJson))
        {
            return dict;
        }

        using var doc = JsonDocument.Parse(argumentsJson);
        if (doc.RootElement.ValueKind != JsonValueKind.Object)
        {
            return dict;
        }

        foreach (var prop in doc.RootElement.EnumerateObject())
        {
            dict[prop.Name] = prop.Value.ValueKind switch
            {
                JsonValueKind.String => prop.Value.GetString(),
                JsonValueKind.Number when prop.Value.TryGetInt64(out var l) => l,
                JsonValueKind.Number => prop.Value.GetDouble(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Null => null,
                _ => prop.Value.GetRawText()
            };
        }

        return dict;
    }
}
