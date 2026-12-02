using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using EcommercePlatform.Application.Common.Interfaces;
using Microsoft.Extensions.Options;

namespace EcommercePlatform.Infrastructure.Services.Ai;

public sealed class OllamaChatClient(
    HttpClient httpClient,
    IOptions<OllamaOptions> options) : ILlmChatClient
{
    private readonly OllamaOptions _options = options.Value;

    public async Task<LlmChatResponse> CompleteAsync(
        IReadOnlyList<ChatConversationMessage> messages,
        IReadOnlyList<LlmToolDefinition> tools,
        CancellationToken cancellationToken = default)
    {
        var payload = new JsonObject
        {
            ["model"] = _options.Model,
            ["stream"] = false,
            ["temperature"] = 0.2
        };

        var messagesArray = new JsonArray();
        foreach (var msg in messages)
        {
            var msgObj = new JsonObject
            {
                ["role"] = msg.Role,
                ["content"] = msg.Content
            };

            if (!string.IsNullOrWhiteSpace(msg.ToolCallId))
            {
                msgObj["tool_call_id"] = msg.ToolCallId;
            }

            if (msg.ToolCalls is { Count: > 0 })
            {
                var toolCallsArray = new JsonArray();
                foreach (var call in msg.ToolCalls)
                {
                    toolCallsArray.Add(new JsonObject
                    {
                        ["id"] = call.Id,
                        ["type"] = "function",
                        ["function"] = new JsonObject
                        {
                            ["name"] = call.Name,
                            ["arguments"] = call.ArgumentsJson
                        }
                    });
                }
                msgObj["tool_calls"] = toolCallsArray;
            }

            messagesArray.Add(msgObj);
        }
        payload["messages"] = messagesArray;

        if (tools.Count > 0)
        {
            var toolsArray = new JsonArray();
            foreach (var tool in tools)
            {
                JsonNode? paramsNode;
                try
                {
                    paramsNode = JsonNode.Parse(tool.ParametersJsonSchema);
                }
                catch
                {
                    paramsNode = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() };
                }

                toolsArray.Add(new JsonObject
                {
                    ["type"] = "function",
                    ["function"] = new JsonObject
                    {
                        ["name"] = tool.Name,
                        ["description"] = tool.Description,
                        ["parameters"] = paramsNode
                    }
                });
            }
            payload["tools"] = toolsArray;
        }

        var completionsUri = ResolveCompletionsUri(_options.BaseUrl);
        using var request = new HttpRequestMessage(HttpMethod.Post, completionsUri)
        {
            Content = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json")
        };

        if (!string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);
        }

        using var response = await httpClient.SendAsync(request, cancellationToken);
        var responseText = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException(
                $"Ollama request failed with HTTP {(int)response.StatusCode}: {responseText}");
        }

        using var doc = JsonDocument.Parse(responseText);
        var messageNode = doc.RootElement
            .GetProperty("choices")[0]
            .GetProperty("message");

        var content = messageNode.TryGetProperty("content", out var contentProp) && contentProp.ValueKind == JsonValueKind.String
            ? contentProp.GetString()
            : null;

        var toolCalls = new List<LlmToolCall>();
        if (messageNode.TryGetProperty("tool_calls", out var toolCallsProp) && toolCallsProp.ValueKind == JsonValueKind.Array)
        {
            var index = 0;
            foreach (var callEl in toolCallsProp.EnumerateArray())
            {
                var id = callEl.TryGetProperty("id", out var idProp) && idProp.ValueKind == JsonValueKind.String
                    ? idProp.GetString() ?? $"call_{index}"
                    : $"call_{index}";

                var fnEl = callEl.GetProperty("function");
                var name = fnEl.GetProperty("name").GetString() ?? string.Empty;
                var argsRaw = fnEl.TryGetProperty("arguments", out var argsProp)
                    ? (argsProp.ValueKind == JsonValueKind.String ? argsProp.GetString() ?? "{}" : argsProp.GetRawText())
                    : "{}";

                if (!string.IsNullOrWhiteSpace(name))
                {
                    toolCalls.Add(new LlmToolCall(id, name, argsRaw));
                }

                index++;
            }
        }

        return new LlmChatResponse(content, toolCalls);
    }

    internal static Uri ResolveCompletionsUri(string baseUrl)
    {
        var trimmed = baseUrl.Trim().TrimEnd('/');
        if (trimmed.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
        {
            return new Uri(trimmed);
        }

        if (trimmed.EndsWith("/v1", StringComparison.OrdinalIgnoreCase) ||
            trimmed.EndsWith("/openai", StringComparison.OrdinalIgnoreCase))
        {
            return new Uri($"{trimmed}/chat/completions");
        }

        return new Uri($"{trimmed}/v1/chat/completions");
    }
}
