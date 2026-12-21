using System.Runtime.Serialization;

namespace Hub7.Core.Models
{
    /// <summary>Запись приложения для плитки Hub7.</summary>
    [DataContract]
    public class AppEntry
    {
        /// <summary>Уникальный идентификатор приложения.</summary>
        [DataMember]
        public string Id { get; set; }

        /// <summary>Отображаемое имя приложения.</summary>
        [DataMember]
        public string Name { get; set; }

        /// <summary>Путь к исполняемому файлу.</summary>
        [DataMember]
        public string Path { get; set; }

        /// <summary>Аргументы запуска.</summary>
        [DataMember]
        public string Args { get; set; }

        /// <summary>Необязательный путь к пользовательской иконке.</summary>
        [DataMember]
        public string IconPath { get; set; }

        [DataMember]
        public string WorkingDirectory { get; set; }
    }
}
