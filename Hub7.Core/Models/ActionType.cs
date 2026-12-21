namespace Hub7.Core.Models
{
    /// <summary>Тип действия режима.</summary>
    public enum ActionType
    {
        /// <summary>Запустить приложение или профиль.</summary>
        Launch,

        /// <summary>Закрыть приложение или процесс.</summary>
        Close,

        /// <summary>Изменить состояние VPN.</summary>
        Vpn,

        /// <summary>Управлять воспроизведением музыки.</summary>
        Music,

        /// <summary>Включить или выключить режим «Не беспокоить».</summary>
        Dnd,

        /// <summary>Открыть список URL-адресов.</summary>
        OpenUrls,

        /// <summary>Выполнить зарегистрированное действие плагина.</summary>
        Plugin
    }
}
