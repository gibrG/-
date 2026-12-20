using System.Runtime.Serialization;

namespace Hub7.Core.Models
{
    /// <summary>Конфигурация VPN-подключения.</summary>
    [DataContract]
    public class VpnConfig
    {
        /// <summary>Уникальный идентификатор конфигурации.</summary>
        [DataMember]
        public string Id { get; set; }

        /// <summary>Отображаемое имя конфигурации.</summary>
        [DataMember]
        public string Name { get; set; }

        /// <summary>Тип VPN-клиента.</summary>
        [DataMember]
        public VpnType Type { get; set; }

        /// <summary>Путь к конфигурации или исполняемому файлу.</summary>
        [DataMember]
        public string Path { get; set; }
    }
}
