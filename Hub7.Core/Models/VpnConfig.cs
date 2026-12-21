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

        /// <summary>Путь к отдельному файлу WireGuard.</summary>
        [DataMember]
        public string FilePath { get; set; }

        [DataMember]
        public string InterfaceAddress { get; set; }

        [DataMember]
        public string Dns { get; set; }

        [DataMember]
        public string Endpoint { get; set; }

        [DataMember]
        public string AllowedIPs { get; set; }

        [DataMember]
        public string PublicKey { get; set; }

        [DataMember]
        public int? PersistentKeepalive { get; set; }
    }
}
