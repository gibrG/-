using System.Runtime.Serialization;

namespace Hub7.Core.Models
{
    /// <summary>Тип содержимого буфера обмена.</summary>
    [DataContract]
    public enum ClipboardEntryKind
    {
        [EnumMember]
        Text,

        [EnumMember]
        Code,

        [EnumMember]
        Url,

        [EnumMember]
        Unknown
    }
}
