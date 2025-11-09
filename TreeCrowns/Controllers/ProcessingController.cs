using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System.Text.Json;
using TreeCrowns.Models;
using TreeCrowns.Services;

namespace TreeCrowns.Controllers
{
    public class ProcessingController : Controller
    {
        private readonly ProcessingQueue _queue;
        private readonly ILogger<ProcessingController> _log;

        public ProcessingController(ProcessingQueue queue, ILogger<ProcessingController> log)
        {
            _queue = queue;
            _log = log;
        }

        [HttpGet]
        public IActionResult Index()
        {
            // Default model when first loading the page
            var model = new RunStep1Options
            {
                MakeDTM = true,
                MakeDSM = true,
                MakeCount = true,
                MakeNDSM = true,
                MakeSlope = true,
                BuildMosaics = true
            };

            // Restore last selections after PRG redirect
            if (TempData.TryGetValue("LastOptsJson", out var jsonObj) && jsonObj is string json)
            {
                try
                {
                    var restored = JsonSerializer.Deserialize<RunStep1Options>(json);
                    if (restored is not null) model = restored;
                }
                catch (Exception ex)
                {
                    _log.LogWarning(ex, "Failed to deserialize LastOptsJson; using defaults.");
                }
            }

            return View(model); // pass model to the view
        }

        // Binds checkbox values into RunStep1Options and enqueues as payload
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RunStep1(RunStep1Options opts)
        {
            // Persist choices so the redirected GET can re-check the same boxes
            TempData["LastOptsJson"] = JsonSerializer.Serialize(opts);

            if (!ModelState.IsValid)
            {
                _log.LogWarning("RunStep1 received invalid model state.");
                TempData["msg"] = "Invalid options submitted. Please try again.";
                return RedirectToAction(nameof(Index));
            }

            try
            {
                _log.LogInformation("Queuing Step1_AllTiles with options: {@opts}", opts);
                // NOTE: ProcessingQueue should accept a payload; ensure your queue signature supports this.
                await _queue.EnqueueAsync("Step1_AllTiles", opts, HttpContext.RequestAborted);
                TempData["msg"] = "Step 1 queued with your selected outputs.";
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Failed to enqueue Step1 job.");
                TempData["msg"] = "Failed to queue Step 1 job. Check logs for details.";
            }

            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RunSegmentation()
        {
            try
            {
                _log.LogInformation("Queuing job: Segmentation");
                await _queue.EnqueueAsync("Segmentation", null, HttpContext.RequestAborted);
                TempData["msg"] = "Segmentation queued. It will read ndsm.vrt + count.vrt (+ slope.vrt) and write GeoJSON outputs.";
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Failed to enqueue Segmentation job.");
                TempData["msg"] = "Failed to queue Segmentation. Check logs for details.";
            }

            return RedirectToAction(nameof(Index));
        }
    }
}
