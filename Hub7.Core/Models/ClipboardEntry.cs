using System;
using System.Runtime.Serialization;

namespace Hub7.Core.Models
{
    /// <summary>Запись истории буфера обмена.</summary>
    [DataContract]
    public sealed class ClipboardEntry
    {
        [DataMember]
        public string Id { get; set; }

        [DataMember]
        public string Text { get; set; }

        [DataMember]
        public string Preview { get; set; }

        [DataMember]
        public DateTime Timestamp { get; set; }

        [DataMember]
        public bool IsPinned { get; set; }

        [DataMember]
        public ClipboardEntryKind Kind { get; set; }
    }
}
