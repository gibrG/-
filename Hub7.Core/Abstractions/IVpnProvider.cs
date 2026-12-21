using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Models;

namespace Hub7.Core.Abstractions
{
    /// <summary>Управление VPN-подключением.</summary>
    public interface IVpnProvider
    {
        Task<bool> ConnectAsync(VpnConfig config, CancellationToken cancellationToken);

        Task<bool> DisconnectAsync(CancellationToken cancellationToken);

        VpnStatus GetStatus();

        Task<int?> PingAsync(string host, CancellationToken cancellationToken);

        /// <summary>Обратная совместимость для команд «VPN on/off».</summary>
        Task<bool> SetStateAsync(string configId, bool enabled, CancellationToken cancellationToken);
    }
}
