// Models/RunStep1Options.cs
namespace TreeCrowns.Models
{
    public enum ReturnPolicy
    {
        All,
        LastOnly,
        FirstOrOnly
    }

    public class RunStep1Options
    {
        public bool MakeDTM { get; set; } = true;
        public bool MakeDSM { get; set; } = true;
        public bool MakeCount { get; set; } = true;
        public bool MakeNDSM { get; set; } = true;
        public bool MakeSlope { get; set; } = true;
        public bool BuildMosaics { get; set; } = true;

        public ReturnPolicy ReturnPolicy { get; set; } = ReturnPolicy.All; // <-- NEW
    }
}
