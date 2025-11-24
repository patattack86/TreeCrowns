using System;
using Azure.Identity;
using Azure.Storage.Blobs;
using Microsoft.Extensions.Configuration;

namespace TreeCrowns.Services
{
    public class BlobFactory
    {
        private readonly IConfiguration _cfg;

        public BlobFactory(IConfiguration cfg)
        {
            _cfg = cfg;
        }

        /// <summary>
        /// Creates a BlobServiceClient using Managed Identity (DefaultAzureCredential).
        /// Requires Storage:AccountUrl to be configured (e.g., https://<account>.blob.core.windows.net).
        /// </summary>
        public BlobServiceClient CreateServiceClient()
        {
            var accountUrl = _cfg["Storage:AccountUrl"];
            if (string.IsNullOrWhiteSpace(accountUrl))
                throw new InvalidOperationException("Storage:AccountUrl is not configured.");

            return new BlobServiceClient(new Uri(accountUrl), new DefaultAzureCredential());
        }

        /// <summary>
        /// Convenience: get a container client by name.
        /// </summary>
        public BlobContainerClient GetContainer(string containerName)
        {
            var service = CreateServiceClient();
            return service.GetBlobContainerClient(containerName);
        }
    }
}
