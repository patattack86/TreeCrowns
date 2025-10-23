namespace TreeCrowns.Models
{
    public class ProcessingOptions
    {
        public string PythonPath { get; set; } = "";
        public string PdalPath { get; set; } = "";
        public string WorkDir { get; set; } = "";
        public string OutputDir { get; set; } = "";
        public string ScratchDir { get; set; } = "";
        public double CellSize { get; set; } = 1.0;
        public string Crs { get; set; } = "EPSG:3857";
    }
}
