namespace Hub7.Core.Models
{
    /// <summary>Результат выполнения одного действия режима.</summary>
    public sealed class ActionReport
    {
        public ActionType ActionType { get; set; }

        public bool Success { get; set; }

        public string Message { get; set; }
    }
}
