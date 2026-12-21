using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;

namespace Hub7.Core.Services
{
    /// <summary>Заглушка VPN до появления платформенной реализации.</summary>
    public sealed class NullVpnProvider : IVpnProvider
    {
        private readonly ILogger logger;

        public NullVpnProvider(ILogger logger)
        {
            this.logger = logger ?? new NullLogger();
        }

        public Task<bool> SetStateAsync(string configId, bool enabled, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            logger.Warn("Управление VPN не реализовано; действие пропущено.");
            return Task.FromResult(false);
        }

        public Task<bool> ConnectAsync(VpnConfig config, CancellationToken cancellationToken)
        {
            return SetStateAsync(config == null ? null : config.Id, true, cancellationToken);
        }

        public Task<bool> DisconnectAsync(CancellationToken cancellationToken)
        {
            return SetStateAsync(null, false, cancellationToken);
        }

        public VpnStatus GetStatus()
        {
            return new VpnStatus
            {
                State = VpnConnectionState.Error,
                ErrorMessage = "VPN-провайдер не настроен."
            };
        }

        public Task<int?> PingAsync(string host, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult<int?>(null);
        }
    }
}
