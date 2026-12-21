namespace Hub7.Core.Models
{
    public sealed class McGitSyncResult
    {
        public bool Success { get; set; }

        public int ExitCode { get; set; }

        public string Output { get; set; }

        public string Error { get; set; }
    }
}
