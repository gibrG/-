using System.Collections.Generic;

namespace Hub7.Core.Models
{
    public sealed class CrashReport
    {
        public string Summary { get; set; }

        public string Cause { get; set; }

        public List<string> Suggestions { get; private set; }

        public CrashReport()
        {
            Suggestions = new List<string>();
        }
    }
}
