using System.Diagnostics;

namespace Hub7.Core.Abstractions
{
    /// <summary>Пишет сообщения приложения в диагностический канал .NET.</summary>
    public sealed class TraceLogger : ILogger
    {
        public void Info(string message)
        {
            Trace.WriteLine("[INFO] " + message);
        }

        public void Warn(string message)
        {
            Trace.WriteLine("[WARN] " + message);
        }

        public void Error(string message)
        {
            Trace.WriteLine("[ERROR] " + message);
        }
    }
}
