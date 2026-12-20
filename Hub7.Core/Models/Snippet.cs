using System.Runtime.Serialization;

namespace Hub7.Core.Models
{
    /// <summary>Текстовый сниппет.</summary>
    [DataContract]
    public class Snippet
    {
        /// <summary>Уникальный идентификатор сниппета.</summary>
        [DataMember]
        public string Id { get; set; }

        /// <summary>Тег для поиска и группировки.</summary>
        [DataMember]
        public string Tag { get; set; }

        /// <summary>Заголовок сниппета.</summary>
        [DataMember]
        public string Title { get; set; }

        /// <summary>Текст сниппета.</summary>
        [DataMember]
        public string Text { get; set; }
    }
}
