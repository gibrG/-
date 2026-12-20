using System.Collections.Generic;
using Hub7.Core.Models;

namespace Hub7.Core.Abstractions
{
    /// <summary>Управление приложениями Hub7.</summary>
    public interface IProcessService
    {
        /// <summary>Возвращает текущее состояние приложения.</summary>
        ProcessInfo GetStatus(AppEntry app);

        /// <summary>Запускает приложение, если оно ещё не запущено.</summary>
        bool Start(AppEntry app);

        /// <summary>Останавливает запущенное приложение.</summary>
        bool Stop(AppEntry app);

        /// <summary>Возвращает состояние всех указанных приложений.</summary>
        IReadOnlyList<ProcessInfo> GetAll(IEnumerable<AppEntry> apps);
    }
}
