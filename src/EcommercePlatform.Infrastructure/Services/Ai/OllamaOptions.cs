namespace EcommercePlatform.Infrastructure.Services.Ai;

public sealed class OllamaOptions
{
    public const string SectionName = "Ollama";

    public string BaseUrl { get; set; } = "http://127.0.0.1:11434";
    public string Model { get; set; } = "qwen3:4b";
    public int TimeoutSeconds { get; set; } = 120;
    public string? ApiKey { get; set; }
    public string? McpServerUrl { get; set; }
}
