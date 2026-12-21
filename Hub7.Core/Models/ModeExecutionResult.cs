using System.Collections.Generic;

namespace Hub7.Core.Models
{
    /// <summary>Отчёт о выполнении режима.</summary>
    public sealed class ModeExecutionResult
    {
        public string ModeId { get; set; }

        public bool Success { get; set; }

        public List<ActionReport> Actions { get; set; }

        public ModeExecutionResult()
        {
            Actions = new List<ActionReport>();
        }
    }
}
