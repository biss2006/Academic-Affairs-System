using System.Threading.Channels;
using Jiaowu.Api.Domain.System;

namespace Jiaowu.Api.Infrastructure.BackgroundJobs;

public sealed record BackgroundJobEnvelope(
    Guid OutboxMessageId,
    BackgroundJobKind JobKind,
    Guid JobId);

public interface IBackgroundJobTransport
{
    bool IsDurable { get; }

    ValueTask PublishAsync(
        BackgroundJobEnvelope message,
        CancellationToken cancellationToken);

    Task<bool> CheckHealthAsync(CancellationToken cancellationToken);
}

public sealed class InMemoryBackgroundJobTransport : IBackgroundJobTransport
{
    private readonly Channel<BackgroundJobEnvelope> _channel =
        Channel.CreateBounded<BackgroundJobEnvelope>(
            new BoundedChannelOptions(256)
            {
                FullMode = BoundedChannelFullMode.Wait,
                SingleReader = true,
                SingleWriter = false
            });

    public bool IsDurable => false;

    public ValueTask PublishAsync(
        BackgroundJobEnvelope message,
        CancellationToken cancellationToken) =>
        _channel.Writer.WriteAsync(message, cancellationToken);

    public Task<bool> CheckHealthAsync(CancellationToken cancellationToken) =>
        Task.FromResult(true);

    public IAsyncEnumerable<BackgroundJobEnvelope> ReadAllAsync(
        CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);
}
