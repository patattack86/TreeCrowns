using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Threading.Tasks;
using TreeCrowns.Models;     // <-- NEW: for RunStep1Options
using TreeCrowns.Services;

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
                if (stoppingToken.IsCancellationRequested)
                    break;

                try
                {
                    _log.LogInformation("Dequeued job Kind={Kind}", job.Kind);

                    switch (job.Kind)
                    {
                        case "Step1_AllTiles":
                            {
                                var opts = job.Payload as RunStep1Options ?? new RunStep1Options();
                                _log.LogInformation("Starting Step1 with options: {@opts}", opts);
                                await _runner.RunStep1Async(stoppingToken, opts);
                                _log.LogInformation("Finished Step1");
                                break;
                            }

                        case "Segmentation":
                            {
                                _log.LogInformation("Starting Segmentation");
                                await _runner.RunSegmentationAsync(stoppingToken);
                                _log.LogInformation("Finished Segmentation");
                                break;
                            }

                        default:
                            _log.LogWarning("Unknown job kind '{Kind}'. Skipping.", job.Kind);
                            break;
                    }
                }
                catch (OperationCanceledException)
                {
                    _log.LogWarning("Job {Kind} canceled.", job.Kind);
                }
                catch (Exception ex)
                {
                    _log.LogError(ex, "Job {Kind} failed", job.Kind);
                }
            }
        }
    }
}