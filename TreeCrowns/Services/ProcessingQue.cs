using System.Threading.Channels;

namespace TreeCrowns.Services
{
    public class ProcessingQueue
    {
        private readonly Channel<string> _channel = Channel.CreateUnbounded<string>();
        public ValueTask EnqueueAsync(string jobName, CancellationToken ct) => _channel.Writer.WriteAsync(jobName, ct);
        public IAsyncEnumerable<string> DequeueAllAsync(CancellationToken ct) => _channel.Reader.ReadAllAsync(ct);
    }
}
