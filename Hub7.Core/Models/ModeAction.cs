using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Hub7.Core.Models
{
    /// <summary>Действие внутри режима.</summary>
    [DataContract]
    public class ModeAction
    {
        /// <summary>Тип действия.</summary>
        [DataMember]
        public ActionType Type { get; set; }

        /// <summary>Цель действия: приложение, процесс или команда.</summary>
        [DataMember]
        public string Target { get; set; }

        /// <summary>Идентификатор профиля Minecraft.</summary>
        [DataMember]
        public string ProfileId { get; set; }

        /// <summary>Идентификатор конфигурации VPN.</summary>
        [DataMember]
        public string VpnConfigId { get; set; }

        /// <summary>Требуемое состояние VPN.</summary>
        [DataMember]
        public bool VpnState { get; set; }

        /// <summary>Название плейлиста или медиаклипа.</summary>
        [DataMember]
        public string Playlist { get; set; }

        /// <summary>Список URL-адресов для открытия.</summary>
        [DataMember]
        public List<string> Urls { get; set; }

        /// <summary>Дополнительные аргументы запуска.</summary>
        [DataMember]
        public string Args { get; set; }

        /// <summary>Создаёт действие с пустым списком URL.</summary>
        public ModeAction()
        {
            Urls = new List<string>();
        }
    }
}
