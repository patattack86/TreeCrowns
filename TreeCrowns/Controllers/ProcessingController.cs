using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging; // ← add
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
        public IActionResult Index() => View();

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RunStep1()
        {
            _log.LogInformation("Queuing job: Step1_AllTiles");
            await _queue.EnqueueAsync("Step1_AllTiles", HttpContext.RequestAborted);
            TempData["msg"] = "Step 1 queued. Check logs and the outputs folder.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RunSegmentation()
        {
            _log.LogInformation("Queuing job: Segmentation");
            await _queue.EnqueueAsync("Segmentation", HttpContext.RequestAborted);
            TempData["msg"] = "Segmentation queued. It will read ndsm.vrt + count.vrt and write segments.geojson.";
            return RedirectToAction(nameof(Index));
        }
    }
}
