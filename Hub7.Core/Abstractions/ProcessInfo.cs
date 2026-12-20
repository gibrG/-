using System;

namespace Hub7.Core.Abstractions
{
    /// <summary>Информация о состоянии процесса приложения.</summary>
    public sealed class ProcessInfo
    {
        /// <summary>Приложение запущено.</summary>
        public bool IsRunning { get; set; }

        /// <summary>Идентификатор процесса.</summary>
        public int Pid { get; set; }

        /// <summary>Время запуска процесса.</summary>
        public DateTime? StartTime { get; set; }

        /// <summary>Время работы процесса.</summary>
        public TimeSpan Uptime { get; set; }

        /// <summary>Заголовок видимого главного окна.</summary>
        public string MainWindowTitle { get; set; }

        /// <summary>У процесса есть видимое окно.</summary>
        public bool HasVisibleWindow { get; set; }
    }
}
