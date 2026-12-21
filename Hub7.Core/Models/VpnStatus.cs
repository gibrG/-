using System;

namespace Hub7.Core.Models
{
    public sealed class VpnStatus
    {
        public VpnConnectionState State { get; set; }

        public string ConfigId { get; set; }

        public string ConfigName { get; set; }

        public DateTime? ConnectedSince { get; set; }

        public int? LastPingMs { get; set; }

        public string ErrorMessage { get; set; }

        public bool IsConnected
        {
            get { return State == VpnConnectionState.Connected; }
        }
    }
}
