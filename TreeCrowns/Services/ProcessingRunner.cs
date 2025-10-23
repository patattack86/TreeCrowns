using Microsoft.Extensions.Configuration;
using System.Diagnostics;

namespace TreeCrowns.Services
{
    public class ProcessingRunner
    {
        private readonly IConfiguration _cfg;
        public ProcessingRunner(IConfiguration cfg) => _cfg = cfg;

        public async Task RunStep1Async(CancellationToken ct)
        {
            var p = _cfg.GetSection("Processing");
            string inDir = p["InputDir"]!, outDir = p["OutputDir"]!;
            string python = p["PythonPath"]!, pdal = p["PdalPath"]!;
            string gdalCalc = p["GdalCalc"]!, gdalBuildVrt = p["GdalBuildVrt"]!;
            string gdalTranslate = p["GdalTranslate"]!, gdalAddo = p["GdalAddo"]!;
            string crs = p["TargetCRS"]!;
            double cell = double.Parse(p["CellSize"]!, System.Globalization.CultureInfo.InvariantCulture);

            Directory.CreateDirectory(outDir);

            var lasFiles = Directory.EnumerateFiles(inDir, "*.la?", SearchOption.TopDirectoryOnly).ToList();
            if (!lasFiles.Any()) throw new InvalidOperationException($"No LAS/LAZ in {inDir}");

            foreach (var las in lasFiles)
            {
                ct.ThrowIfCancellationRequested();

                var name = Path.GetFileNameWithoutExtension(las);
                var tileOut = Path.Combine(outDir, name);
                Directory.CreateDirectory(tileOut);

                var dtm = Path.Combine(tileOut, "dtm.tif");
                var dsm = Path.Combine(tileOut, "dsm.tif");
                var cnt = Path.Combine(tileOut, "numberofpoints.tif");
                var nds = Path.Combine(tileOut, "ndsm.tif");

                await RunPdalPipelineAsync(pdal, "Pipelines/dtm.json", las, crs, dtm, cell, tileOut, ct);
                await RunPdalPipelineAsync(pdal, "Pipelines/dsm.json", las, crs, dsm, cell, tileOut, ct);
                await RunPdalPipelineAsync(pdal, "Pipelines/count.json", las, crs, cnt, cell, tileOut, ct);

                // nDSM = DSM - DTM
                var args = $"\"{gdalCalc}\" -A \"{dsm}\" -B \"{dtm}\" --outfile=\"{nds}\" --calc=\"A-B\" --NoDataValue=-9999";
                await RunProcessAsync(python, args, tileOut, ct);
            }

            // Build VRTs
            await RunProcessAsync(python, $"\"{gdalBuildVrt}\" dsm.vrt  \"{Path.Combine(outDir, "*", "dsm.tif")}\"", outDir, ct);
            await RunProcessAsync(python, $"\"{gdalBuildVrt}\" dtm.vrt  \"{Path.Combine(outDir, "*", "dtm.tif")}\"", outDir, ct);
            await RunProcessAsync(python, $"\"{gdalBuildVrt}\" ndsm.vrt \"{Path.Combine(outDir, "*", "ndsm.tif")}\"", outDir, ct);
            await RunProcessAsync(python, $"\"{gdalBuildVrt}\" count.vrt \"{Path.Combine(outDir, "*", "numberofpoints.tif")}\"", outDir, ct);

            // await RunProcessAsync(gdalTranslate, "dsm.vrt dsm_mosaic.tif -co TILED=YES -co COMPRESS=LZW -co BIGTIFF=YES", outDir, ct);
            // await RunProcessAsync(gdalAddo, "dsm_mosaic.tif 2 4 8 16", outDir, ct);
        }

        private async Task RunPdalPipelineAsync(string pdalExe, string templateRelPath, string las, string crs, string outTif, double cell, string workingDir, CancellationToken ct)
        {
            var tpl = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, templateRelPath), ct);
            tpl = tpl.Replace("${LAS}", las.Replace("\\", "/"))
                     .Replace("${CRS}", crs)
                     .Replace("${OUT}", outTif.Replace("\\", "/"))
                     .Replace("${CELL}", cell.ToString(System.Globalization.CultureInfo.InvariantCulture));

            var tmpJson = Path.ChangeExtension(outTif, ".json");
            await File.WriteAllTextAsync(tmpJson, tpl, ct);

            await RunProcessAsync(pdalExe, $"pipeline \"{tmpJson}\"", workingDir, ct);
        }

        private static async Task RunProcessAsync(string fileName, string args, string workingDir, CancellationToken ct)
        {
            var psi = new ProcessStartInfo(fileName, args)
            {
                WorkingDirectory = workingDir,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            using var proc = new Process { StartInfo = psi };
            proc.Start();
            var stdout = await proc.StandardOutput.ReadToEndAsync();
            var stderr = await proc.StandardError.ReadToEndAsync();
            await proc.WaitForExitAsync(ct);
            if (proc.ExitCode != 0)
                throw new Exception($"{Path.GetFileName(fileName)} failed ({proc.ExitCode})\n{stderr}\n{stdout}");
        }
    }
}
