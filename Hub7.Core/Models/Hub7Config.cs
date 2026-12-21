using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Hub7.Core.Models
{
    /// <summary>Корневой объект конфигурации Hub7.</summary>
    [DataContract]
    public class Hub7Config
    {
        /// <summary>Список режимов.</summary>
        [DataMember]
        public List<Mode> Modes { get; set; }

        /// <summary>Список профилей Minecraft.</summary>
        [DataMember]
        public List<McProfile> MinecraftProfiles { get; set; }

        /// <summary>Список сниппетов.</summary>
        [DataMember]
        public List<Snippet> Snippets { get; set; }

        /// <summary>Список конфигураций VPN.</summary>
        [DataMember]
        public List<VpnConfig> VpnConfigs { get; set; }

        /// <summary>Правила подключения VPN при запуске приложений.</summary>
        [DataMember]
        public List<VpnRule> VpnRules { get; set; }

        /// <summary>Список приложений плиток.</summary>
        [DataMember]
        public List<AppEntry> Apps { get; set; }

        /// <summary>Настройки приложения.</summary>
        [DataMember]
        public Hub7Settings Settings { get; set; }

        /// <summary>Создаёт пустой конфиг с заполненными коллекциями.</summary>
        public Hub7Config()
        {
            Modes = new List<Mode>();
            MinecraftProfiles = new List<McProfile>();
            Snippets = new List<Snippet>();
            VpnConfigs = new List<VpnConfig>();
            VpnRules = new List<VpnRule>();
            Apps = new List<AppEntry>();
            Settings = new Hub7Settings();
        }
    }
}
