using System.Runtime.Serialization;

namespace Hub7.Core.Models
{
    [DataContract]
    public sealed class VpnRule
    {
        [DataMember]
        public string AppId { get; set; }

        [DataMember]
        public string VpnConfigId { get; set; }

        [DataMember]
        public bool Enabled { get; set; }
    }
}
