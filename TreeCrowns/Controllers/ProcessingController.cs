using Microsoft.AspNetCore.Mvc;
using TreeCrowns.Services;

namespace TreeCrowns.Controllers
{
    public class ProcessingController : Controller
    {
        private readonly ProcessingQueue _queue;
        public ProcessingController(ProcessingQueue queue) => _queue = queue;

        [HttpGet]
        public IActionResult Index() => View();

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RunStep1()
        {
            await _queue.EnqueueAsync("Step1_AllTiles", HttpContext.RequestAborted);
            TempData["msg"] = "Step 1 queued. Check logs and the outputs folder.";
            return RedirectToAction(nameof(Index));
        }
    }
}
