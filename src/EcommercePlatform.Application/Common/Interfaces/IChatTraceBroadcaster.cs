namespace EcommercePlatform.Application.Common.Interfaces;

public sealed record ChatTraceEvent(
    string TraceId,
    string SessionId,
    int Step,
    string Stage,
    string Status,
    string Title,
    string? Detail,
    long ElapsedMs,
    DateTimeOffset Timestamp);

public interface IChatTraceBroadcaster
{
    void Publish(ChatTraceEvent traceEvent);
    IReadOnlyList<ChatTraceEvent> GetRecentEvents();
    IAsyncEnumerable<ChatTraceEvent> SubscribeAsync(CancellationToken cancellationToken);
}
