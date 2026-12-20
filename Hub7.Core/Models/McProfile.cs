using System.Runtime.Serialization;

namespace Hub7.Core.Models
{
    /// <summary>Профиль запуска Minecraft.</summary>
    [DataContract]
    public class McProfile
    {
        /// <summary>Уникальный идентификатор профиля.</summary>
        [DataMember]
        public string Id { get; set; }

        /// <summary>Отображаемое имя профиля.</summary>
        [DataMember]
        public string Name { get; set; }

        /// <summary>Папка с данными или установленной сборкой Minecraft.</summary>
        [DataMember]
        public string Directory { get; set; }

        /// <summary>Версия Minecraft.</summary>
        [DataMember]
        public string Version { get; set; }

        /// <summary>Аргументы JVM.</summary>
        [DataMember]
        public string JvmArgs { get; set; }
    }
}
