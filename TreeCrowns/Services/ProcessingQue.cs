using System.Threading.Channels;

namespace TreeCrowns.Services
{
    public class ProcessingQueue
    {
        // Queue now carries a ProcessingJob envelope (Kind + Payload)
        private readonly Channel<ProcessingJob> _channel = Channel.CreateUnbounded<ProcessingJob>();

        // New: enqueue with kind + payload
        public ValueTask EnqueueAsync(string kind, object? payload, CancellationToken ct = default)
            => _channel.Writer.WriteAsync(new ProcessingJob(kind, payload), ct);

        // Back-compat: allow enqueuing by kind only (payload = null)
        public ValueTask EnqueueAsync(string kind, CancellationToken ct)
            => _channel.Writer.WriteAsync(new ProcessingJob(kind, null), ct);

        // Dequeue jobs (Kind + Payload)
        public IAsyncEnumerable<ProcessingJob> DequeueAllAsync(CancellationToken ct = default)
            => _channel.Reader.ReadAllAsync(ct);
    }

    // Tiny envelope type for jobs in the queue
    //public record ProcessingJob(string Kind, object? Payload);
}
