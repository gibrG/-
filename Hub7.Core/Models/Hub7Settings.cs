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

        /// <summary>Хоткей показа главного окна.</summary>
        [DataMember]
        public string MainWindowHotkey { get; set; }

        /// <summary>Префикс хоткеев режимов.</summary>
        [DataMember]
        public string ModeHotkeyPrefix { get; set; }

        /// <summary>Уровень логирования.</summary>
        [DataMember]
        public string LogLevel { get; set; }

        /// <summary>Путь к Everything64.dll.</summary>
        [DataMember]
        public string EverythingDllPath { get; set; }

        /// <summary>Путь к консольной утилите es.exe.</summary>
        [DataMember]
        public string EverythingCliPath { get; set; }

        /// <summary>Путь к WireGuard for Windows.</summary>
        [DataMember]
        public string WireGuardExePath { get; set; }

        /// <summary>OAuth client_id зарегистрированного приложения Яндекса.</summary>
        [DataMember]
        public string YandexClientId { get; set; }

        /// <summary>Ссылка или ID плейлиста Яндекс.Музыки по умолчанию.</summary>
        [DataMember]
        public string YandexDefaultPlaylist { get; set; }

        /// <summary>Отмечает однократное добавление стандартных сниппетов.</summary>
        [DataMember]
        public bool SnippetTemplatesSeeded { get; set; }

        /// <summary>Создаёт настройки со значениями по умолчанию.</summary>
        public Hub7Settings()
        {
            StartWithWindows = false;
            MinimizeToTray = true;
            SearchHotkey = "Ctrl+Space";
            MainWindowHotkey = "Ctrl+Alt+0";
            ModeHotkeyPrefix = "Ctrl+Alt+";
            LogLevel = "Info";
            EverythingDllPath = "%ProgramFiles%\\Everything\\Everything64.dll";
            EverythingCliPath = "%ProgramFiles%\\Everything\\es.exe";
            WireGuardExePath = @"C:\Program Files\WireGuard\wireguard.exe";
            YandexClientId = string.Empty;
            YandexDefaultPlaylist = string.Empty;
        }
    }
}
