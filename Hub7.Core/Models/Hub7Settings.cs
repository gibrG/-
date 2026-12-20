using System.Runtime.Serialization;

namespace Hub7.Core.Models
{
    /// <summary>Общие настройки приложения.</summary>
    [DataContract]
    public class Hub7Settings
    {
        /// <summary>Запускать Hub7 вместе с Windows.</summary>
        [DataMember]
        public bool StartWithWindows { get; set; }

        /// <summary>Сворачивать главное окно в трей.</summary>
        [DataMember]
        public bool MinimizeToTray { get; set; }

        /// <summary>Хоткей глобального поиска.</summary>
        [DataMember]
        public string SearchHotkey { get; set; }

        /// <summary>Префикс хоткеев режимов.</summary>
        [DataMember]
        public string ModeHotkeyPrefix { get; set; }

        /// <summary>Уровень логирования.</summary>
        [DataMember]
        public string LogLevel { get; set; }

        /// <summary>Создаёт настройки со значениями по умолчанию.</summary>
        public Hub7Settings()
        {
            StartWithWindows = false;
            MinimizeToTray = true;
            SearchHotkey = "Ctrl+Space";
            ModeHotkeyPrefix = "Ctrl+Alt+";
            LogLevel = "Info";
        }
    }
}
