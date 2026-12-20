using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Hub7.Core.Models
{
    /// <summary>Режим работы с набором действий.</summary>
    [DataContract]
    public class Mode
    {
        /// <summary>Уникальный идентификатор режима.</summary>
        [DataMember]
        public string Id { get; set; }

        /// <summary>Отображаемое имя режима.</summary>
        [DataMember]
        public string Name { get; set; }

        /// <summary>Строковое описание хоткея режима.</summary>
        [DataMember]
        public string Hotkey { get; set; }

        /// <summary>Действия, выполняемые при активации режима.</summary>
        [DataMember]
        public List<ModeAction> Actions { get; set; }

        /// <summary>Создаёт режим с пустым списком действий.</summary>
        public Mode()
        {
            Actions = new List<ModeAction>();
        }
    }
}
