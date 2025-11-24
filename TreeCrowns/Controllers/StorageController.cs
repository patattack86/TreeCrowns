using Azure.Storage.Blobs;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Threading.Tasks;
using TreeCrowns.Services;

namespace TreeCrowns.Controllers
{
    [Route("storage")]
    public class StorageController : Controller
    {
        private readonly BlobFactory _factory;
        private readonly IConfiguration _cfg;

        public StorageController(BlobFactory factory, IConfiguration cfg)
        {
            _factory = factory;
            _cfg = cfg;
        }

        // GET /storage/list?container=inputs&prefix=projects/demo/inputs
        [HttpGet("list")]
        public async Task<IActionResult> List(string? container = null, string? prefix = null)
        {
            var svc = _factory.CreateServiceClient();
            var cont = svc.GetBlobContainerClient(container ?? _cfg["Storage:DefaultContainer"]);
            var items = new List<object>();

            await foreach (var b in cont.GetBlobsAsync(prefix: prefix))
            {
                items.Add(new
                {
                    name = b.Name,
                    size = b.Properties.ContentLength,
                    lastModified = b.Properties.LastModified
                });
            }
            return Json(items);
        }

        // POST /storage/upload  (multipart/form-data)
        [HttpPost("upload")]
        [RequestSizeLimit(long.MaxValue)] // allow large posts (IIS/AppService limits still apply)
        public async Task<IActionResult> Upload(string? container, string? prefix, List<IFormFile> files)
        {
            if (files == null || files.Count == 0)
            {
                TempData["msg"] = "No files selected.";
                return RedirectToAction("Index", "Processing");
            }

            var svc = _factory.CreateServiceClient();
            var cont = svc.GetBlobContainerClient(container ?? _cfg["Storage:DefaultContainer"]);
            await cont.CreateIfNotExistsAsync();

            foreach (var f in files)
            {
                var blobName = string.IsNullOrWhiteSpace(prefix)
                    ? f.FileName
                    : $"{prefix.TrimEnd('/')}/{f.FileName}";

                var blob = cont.GetBlobClient(blobName);
                using var s = f.OpenReadStream();
                await blob.UploadAsync(s, overwrite: true);
            }

            TempData["msg"] = $"Uploaded {files.Count} file(s) to {(container ?? _cfg["Storage:DefaultContainer"])}/{prefix}";
            return RedirectToAction("Index", "Processing");
        }
    }
}
