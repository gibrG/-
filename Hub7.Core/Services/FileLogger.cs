using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text;
using Hub7.Core.Abstractions;

namespace Hub7.Core.Services
{
    /// <summary>Пишет сообщения Hub7 в ежедневные файлы журнала.</summary>
    public sealed class FileLogger : ILogger
    {
        private readonly object sync = new object();
        private readonly string logDirectory;
        private readonly int retentionDays;

        public FileLogger()
            : this(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Hub7",
                "logs"))
        {
        }

        public FileLogger(string logDirectory, int retentionDays = 7)
        {
            if (string.IsNullOrWhiteSpace(logDirectory))
            {
                throw new ArgumentException("Каталог журнала не задан.", "logDirectory");
            }

            if (retentionDays < 1)
            {
                throw new ArgumentOutOfRangeException("retentionDays");
            }

            this.logDirectory = logDirectory;
            this.retentionDays = retentionDays;
            RotateOldLogs();
        }

        public string CurrentLogFilePath
        {
            get { return GetLogFilePath(DateTime.Now); }
        }

        public void Info(string message)
        {
            Write("INFO", message);
        }

        public void Warn(string message)
        {
            Write("WARN", message);
        }

        public void Error(string message)
        {
            Write("ERROR", message);
        }

        private void Write(string level, string message)
        {
            string line = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) +
                          "] [" + level + "] " + (message ?? string.Empty);
            lock (sync)
            {
                try
                {
                    Directory.CreateDirectory(logDirectory);
                    File.AppendAllText(
                        GetLogFilePath(DateTime.Now),
                        line + Environment.NewLine,
                        new UTF8Encoding(false));
                }
                catch (Exception ex) when (
                    ex is IOException ||
                    ex is UnauthorizedAccessException ||
                    ex is SecurityException ||
                    ex is ArgumentException ||
                    ex is NotSupportedException)
                {
                    WriteToTrace(line + " [ошибка записи журнала: " + ex.Message + "]");
                }
            }
        }

        private void RotateOldLogs()
        {
            try
            {
                if (!Directory.Exists(logDirectory))
                {
                    return;
                }

                DateTime cutoff = DateTime.Now.AddDays(-retentionDays);
                foreach (string path in Directory.GetFiles(logDirectory, "hub7-*.log"))
                {
                    if (File.GetLastWriteTime(path) < cutoff)
                    {
                        File.Delete(path);
                    }
                }
            }
            catch (Exception ex) when (
                ex is IOException ||
                ex is UnauthorizedAccessException ||
                ex is SecurityException ||
                ex is ArgumentException ||
                ex is NotSupportedException)
            {
                WriteToTrace("Не удалось выполнить ротацию журналов: " + ex.Message);
            }
        }

        private string GetLogFilePath(DateTime date)
        {
            return Path.Combine(logDirectory, "hub7-" + date.ToString("yyyyMMdd", CultureInfo.InvariantCulture) + ".log");
        }

        private static void WriteToTrace(string message)
        {
            try
            {
                Trace.WriteLine(message);
            }
            catch
            {
            }
        }
    }
}
