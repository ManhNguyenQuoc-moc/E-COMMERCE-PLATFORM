using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using EcommercePlatform.Application.Common.Interfaces;

namespace EcommercePlatform.Infrastructure.Services.Ai;

public sealed class InMemoryChatTraceBroadcaster : IChatTraceBroadcaster
{
    private const int MaxRecentEvents = 50;
    private readonly ConcurrentDictionary<Guid, Channel<ChatTraceEvent>> _subscribers = new();
    private readonly ConcurrentQueue<ChatTraceEvent> _recentEvents = new();

    public void Publish(ChatTraceEvent traceEvent)
    {
        _recentEvents.Enqueue(traceEvent);
        while (_recentEvents.Count > MaxRecentEvents)
        {
            _recentEvents.TryDequeue(out _);
        }

        foreach (var (_, channel) in _subscribers)
        {
            channel.Writer.TryWrite(traceEvent);
        }
    }

    public IReadOnlyList<ChatTraceEvent> GetRecentEvents() => _recentEvents.ToArray();

    public async IAsyncEnumerable<ChatTraceEvent> SubscribeAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var id = Guid.NewGuid();
        var channel = Channel.CreateBounded<ChatTraceEvent>(new BoundedChannelOptions(100)
        {
            FullMode = BoundedChannelFullMode.DropOldest
        });

        _subscribers[id] = channel;
        try
        {
            await foreach (var evt in channel.Reader.ReadAllAsync(cancellationToken))
            {
                yield return evt;
            }
        }
        finally
        {
            _subscribers.TryRemove(id, out _);
            channel.Writer.TryComplete();
        }
    }
}
