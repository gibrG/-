namespace Hub7.Core.Models
{
    /// <summary>Тип VPN-клиента.</summary>
    public enum VpnType
    {
        /// <summary>WireGuard.</summary>
        WireGuard,

        /// <summary>OpenVPN.</summary>
        OpenVpn,

        /// <summary>Системное VPN-подключение.</summary>
        System
    }
}
