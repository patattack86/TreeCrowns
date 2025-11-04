using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace TreeCrowns.Services
{
    public class ProcessingWorker : BackgroundService
    {
        private readonly ILogger<ProcessingWorker> _log;
        private readonly ProcessingQueue _queue;
        private readonly ProcessingRunner _runner;

        public ProcessingWorker(ILogger<ProcessingWorker> log, ProcessingQueue queue, ProcessingRunner runner)
        {
            _log = log;
            _queue = queue;
            _runner = runner;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            await foreach (var job in _queue.DequeueAllAsync(stoppingToken))
            {
                if (stoppingToken.IsCancellationRequested) break;

                try
                {
                    _log.LogInformation("Starting job {Job}", job);

                    switch (job)
                    {
                        case "Step1_AllTiles":
                            await _runner.RunStep1Async(stoppingToken);
                            break;

                        case "Segmentation":
                            await _runner.RunSegmentationAsync(stoppingToken);
                            break;

                        default:
                            _log.LogWarning("Unknown job '{Job}'. Skipping.", job);
                            break;
                    }

                    _log.LogInformation("Completed job {Job}", job);
                }
                catch (OperationCanceledException)
                {
                    _log.LogWarning("Job {Job} canceled.", job);
                }
                catch (Exception ex)
                {
                    _log.LogError(ex, "Job {Job} failed", job);
                }
            }
        }
    }
}