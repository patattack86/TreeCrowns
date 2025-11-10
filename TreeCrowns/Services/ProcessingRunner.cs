using Microsoft.Extensions.Configuration;
using System.Diagnostics;
using System.Globalization;
using TreeCrowns.Models;

namespace TreeCrowns.Services
{
    public class ProcessingRunner
    {
        private readonly IConfiguration _cfg;
        public ProcessingRunner(IConfiguration cfg) => _cfg = cfg;

        // NEW: Map UI radio to a PDAL filters.expression string
        private static string MapReturnPolicyToExpression(ReturnPolicy policy)
        {
            return policy switch
            {
                // Last or Only OR Ground
                ReturnPolicy.LastOnly => "(ReturnNumber == NumberOfReturns) || (Classification == 2)",
                ReturnPolicy.FirstOrOnly => "(ReturnNumber == 1) || (NumberOfReturns == 1)",
                _ => "1 == 1" // All
            };
        }

        public async Task RunStep1Async(CancellationToken ct, RunStep1Options? opts = null)
        {
            opts ??= new RunStep1Options();

            var p = _cfg.GetSection("Processing");
            string inDir = p["InputDir"]!;
            string outDir = p["OutputDir"]!;
            string python = p["PythonPath"]!;
            string pdal = p["PdalPath"]!;
            string gdalCalc = p["GdalCalc"]!;
            string gdalBuildVrt = p["GdalBuildVrt"]!;
            string gdalTranslate = p["GdalTranslate"]!;
            string gdalAddo = p["GdalAddo"]!;
            string gdalDem = p["GdalDem"]!;
            string crs = p["TargetCRS"]!;
            double cell = double.Parse(p["CellSize"]!, CultureInfo.InvariantCulture);

            // Slope options
            var slopeSec = p.GetSection("Slope");
            bool slopePercent = string.Equals(slopeSec["Units"], "percent", StringComparison.OrdinalIgnoreCase);
            bool slopeUseZT = string.Equals(slopeSec["Algorithm"], "ZevenbergenThorne", StringComparison.OrdinalIgnoreCase);
            bool slopeComputeEdges = bool.TryParse(slopeSec["ComputeEdges"], out var ce) ? ce : true;
            double slopeScale = double.Parse(slopeSec["Scale"] ?? "1.0", CultureInfo.InvariantCulture);

            // NEW: compute the returns expression once per run
            string returnsExpr = MapReturnPolicyToExpression(opts.ReturnPolicy);

            Directory.CreateDirectory(outDir);

            var lasFiles = Directory.EnumerateFiles(inDir, "*.la?", SearchOption.TopDirectoryOnly).ToList();
            if (!lasFiles.Any())
                throw new InvalidOperationException($"No LAS/LAZ in {inDir}");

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
                var slp = Path.Combine(tileOut, "slope.tif");

                // DTM
                if (opts.MakeDTM)
                    await RunPdalPipelineAsync(pdal, "Pipelines/dtm.json", las, crs, dtm, cell, tileOut, ct, returnsExpr); // CHANGED

                // DSM
                if (opts.MakeDSM)
                    await RunPdalPipelineAsync(pdal, "Pipelines/dsm.json", las, crs, dsm, cell, tileOut, ct, returnsExpr); // CHANGED

                // COUNT (point density)
                if (opts.MakeCount)
                    await RunPdalPipelineAsync(pdal, "Pipelines/count.json", las, crs, cnt, cell, tileOut, ct, returnsExpr); // CHANGED

                // nDSM = DSM - DTM
                if (opts.MakeNDSM)
                {
                    if (!File.Exists(dsm) || !File.Exists(dtm))
                        throw new InvalidOperationException("nDSM requested but DSM/DTM not present. Enable DSM and DTM.");
                    var ndsmArgs = $"-A \"{dsm}\" -B \"{dtm}\" --outfile=\"{nds}\" --calc=\"A-B\" --NoDataValue=-9999";
                    await RunToolAsync(gdalCalc, python, ndsmArgs, tileOut, ct);
                }

                // Slope from nDSM
                if (opts.MakeSlope)
                {
                    if (!File.Exists(nds))
                        throw new InvalidOperationException("Slope requested but nDSM not present. Enable nDSM.");
                    var slopeArgs =
                        $"slope \"{nds}\" \"{slp}\" " +
                        (slopePercent ? "-p " : "") +
                        $"-s {slopeScale.ToString(CultureInfo.InvariantCulture)} " +
                        (slopeComputeEdges ? "-compute_edges " : "") +
                        (slopeUseZT ? "-alg ZevenbergenThorne" : "");
                    await RunToolAsync(gdalDem, python, slopeArgs, tileOut, ct);
                }
            }

            // Build VRT mosaics (only for selected products)
            if (opts.BuildMosaics)
            {
                if (opts.MakeDSM) await BuildVrtAsync("dsm", outDir, gdalBuildVrt, python, ct);
                if (opts.MakeDTM) await BuildVrtAsync("dtm", outDir, gdalBuildVrt, python, ct);
                if (opts.MakeNDSM) await BuildVrtAsync("ndsm", outDir, gdalBuildVrt, python, ct);
                if (opts.MakeCount) await BuildVrtAsync("numberofpoints", outDir, gdalBuildVrt, python, ct);
                if (opts.MakeSlope) await BuildVrtAsync("slope", outDir, gdalBuildVrt, python, ct);
            }

            // Optional: translate + pyramids...
        }

        // CHANGED: added returnsExpr param + placeholder replacement
        private async Task RunPdalPipelineAsync(
            string pdalExe,
            string templateRelPath,
            string las,
            string crs,
            string outTif,
            double cell,
            string workingDir,
            CancellationToken ct,
            string returnsExpr) // NEW
        {
            var tplPath = Path.Combine(AppContext.BaseDirectory, templateRelPath);
            var tpl = await File.ReadAllTextAsync(tplPath, ct);

            tpl = tpl.Replace("${LAS}", las.Replace("\\", "/"))
                     .Replace("${CRS}", crs)
                     .Replace("${OUT}", outTif.Replace("\\", "/"))
                     .Replace("${CELL}", cell.ToString(CultureInfo.InvariantCulture))
                     .Replace("${RETURNS_EXPR}", returnsExpr); // NEW

            var tmpJson = Path.ChangeExtension(outTif, ".json");
            await File.WriteAllTextAsync(tmpJson, tpl, ct);

            await RunProcessAsync(pdalExe, $"pipeline \"{tmpJson}\"", workingDir, ct);
        }

        /// Runs a tool that may be a .py or a native .exe.
        private async Task RunToolAsync(string toolPath, string pythonPath, string args, string workingDir, CancellationToken ct)
        {
            if (toolPath.EndsWith(".py", StringComparison.OrdinalIgnoreCase))
            {
                await RunProcessAsync(pythonPath, $"\"{toolPath}\" {args}", workingDir, ct);
            }
            else
            {
                await RunProcessAsync(toolPath, args, workingDir, ct);
            }
        }

        /// Builds a VRT for all per-tile TIFFs of a given surface name using -input_file_list.
        private async Task BuildVrtAsync(string surfaceName, string outDir, string gdalBuildVrt, string pythonPath, CancellationToken ct)
        {
            var tifs = Directory.EnumerateFiles(outDir, $"{surfaceName}.tif", SearchOption.AllDirectories).ToList();
            if (!tifs.Any()) return;

            var listPath = Path.Combine(outDir, $"{surfaceName}_list.txt");
            await File.WriteAllLinesAsync(listPath, tifs, ct);

            var args = $"-input_file_list \"{listPath}\" \"{surfaceName}.vrt\"";
            await RunToolAsync(gdalBuildVrt, pythonPath, args, outDir, ct);
        }

        public async Task RunSegmentationAsync(CancellationToken ct)
        {
            var p = _cfg.GetSection("Processing");
            var s = _cfg.GetSection("Segmentation");

            string python = p["PythonPath"]!;
            string segScript = Path.Combine(AppContext.BaseDirectory, "Processors", "segment_superpixels.py");
            if (!File.Exists(segScript))
                throw new FileNotFoundException($"Segmentation script not found at {segScript}");

            string vrtDir = s["UseVrtFolder"] ?? p["OutputDir"]!;
            string ndsmVrt = Path.Combine(vrtDir, "ndsm.vrt");
            string countVrt = File.Exists(Path.Combine(vrtDir, "count.vrt"))
                                ? Path.Combine(vrtDir, "count.vrt")
                                : Path.Combine(vrtDir, "numberofpoints.vrt");
            string slopeVrt = Path.Combine(vrtDir, "slope.vrt");
            if (!File.Exists(slopeVrt))
                throw new FileNotFoundException($"Missing {slopeVrt}. Run Step 1 to build slope first.");

            string outPath = Path.Combine(vrtDir, s["OutName"] ?? "segments.geojson");

            string outSlic = s["SlicOutName"];
            if (string.IsNullOrWhiteSpace(outSlic))
            {
                var baseName = Path.GetFileNameWithoutExtension(outPath);
                outSlic = baseName + "_slic.geojson";
            }
            outSlic = Path.Combine(vrtDir, outSlic);

            if (!File.Exists(ndsmVrt))
                throw new FileNotFoundException($"Missing {ndsmVrt}. Run Step 1 to build VRTs first.");
            if (!File.Exists(countVrt))
                throw new FileNotFoundException($"Missing {countVrt}. Run Step 1 to build VRTs first.");

            var inv = CultureInfo.InvariantCulture;
            int segments = int.Parse(s["Segments"] ?? "8000", inv);
            double compactness = double.Parse(s["Compactness"] ?? "10.0", inv);
            double sigma = double.Parse(s["Sigma"] ?? "1.0", inv);
            double mergeThr = double.Parse(s["MergeThreshold"] ?? "0.08", inv);
            double minArea = double.Parse(s["MinAreaM2"] ?? "4.0", inv);

            var args =
                $"\"{segScript}\" " +
                $"--ndsm \"{ndsmVrt}\" --count \"{countVrt}\" --slope \"{slopeVrt}\" " +
                $"--out \"{outPath}\" --out_slic \"{outSlic}\" " +
                $"--segments {segments} --compactness {compactness} --sigma {sigma} " +
                $"--merge_threshold {mergeThr} --min_area_m2 {minArea}";

            await RunProcessAsync(python, args, vrtDir, ct);
        }

        private async Task TranslateAndPyramidAsync(
            string vrtName, string tifName, string outDir,
            string gdalTranslate, string gdalAddo, CancellationToken ct)
        {
            var translateArgs = $"\"{vrtName}\" \"{tifName}\" -co TILED=YES -co COMPRESS=LZW -co BIGTIFF=YES";
            await RunProcessAsync(gdalTranslate, translateArgs, outDir, ct);

            var addoArgs = $"\"{tifName}\" 2 4 8 16";
            await RunProcessAsync(gdalAddo, addoArgs, outDir, ct);
        }

        private async Task RunProcessAsync(string fileName, string args, string workingDir, CancellationToken ct)
        {
            var psi = new ProcessStartInfo(fileName, args)
            {
                WorkingDirectory = workingDir,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            // Env block (GDAL/PROJ) from config
            var envSection = _cfg.GetSection("Processing").GetSection("Env");
            if (envSection.Exists())
            {
                var prefix = envSection["PATH_PREFIX"];
                if (!string.IsNullOrWhiteSpace(prefix))
                {
                    var currentPath = psi.EnvironmentVariables["PATH"] ?? Environment.GetEnvironmentVariable("PATH") ?? "";
                    psi.EnvironmentVariables["PATH"] = prefix + ";" + currentPath;
                }

                var gdalData = envSection["GDAL_DATA"];
                var projLib = envSection["PROJ_LIB"];
                if (!string.IsNullOrWhiteSpace(gdalData)) psi.EnvironmentVariables["GDAL_DATA"] = gdalData;
                if (!string.IsNullOrWhiteSpace(projLib)) psi.EnvironmentVariables["PROJ_LIB"] = projLib;
            }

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
