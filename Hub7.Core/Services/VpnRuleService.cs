using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;

namespace Hub7.Core.Services
{
    /// <summary>Применяет настроенное состояние VPN при запуске приложения.</summary>
    public sealed class VpnRuleService
    {
        private readonly IVpnProvider vpnProvider;
        private readonly ILogger logger;
        private volatile Hub7Config config;

        public VpnRuleService(Hub7Config config, IVpnProvider vpnProvider, ILogger logger)
        {
            this.config = config ?? throw new ArgumentNullException("config");
            this.vpnProvider = vpnProvider ?? throw new ArgumentNullException("vpnProvider");
            this.logger = logger ?? new NullLogger();
        }

        public void UpdateConfig(Hub7Config updatedConfig)
        {
            config = updatedConfig ?? throw new ArgumentNullException("updatedConfig");
        }

        public async Task<bool> ApplyForAppStartAsync(AppEntry app, CancellationToken cancellationToken)
        {
            if (app == null || string.IsNullOrWhiteSpace(app.Id))
            {
                return true;
            }

            Hub7Config currentConfig = config;
            IEnumerable<VpnRule> rules = currentConfig.VpnRules == null
                ? Enumerable.Empty<VpnRule>()
                : currentConfig.VpnRules;
            VpnRule rule = rules
                .FirstOrDefault(candidate => candidate != null &&
                    string.Equals(candidate.AppId, app.Id, StringComparison.OrdinalIgnoreCase));
            if (rule == null)
            {
                return true;
            }

            try
            {
                bool succeeded;
                if (!rule.Enabled)
                {
                    succeeded = await vpnProvider.DisconnectAsync(cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    IEnumerable<VpnConfig> vpnConfigs = currentConfig.VpnConfigs == null
                        ? Enumerable.Empty<VpnConfig>()
                        : currentConfig.VpnConfigs;
                    VpnConfig vpnConfig = vpnConfigs
                        .FirstOrDefault(candidate => candidate != null &&
                            string.Equals(
                                candidate.Id,
                                rule.VpnConfigId,
                                StringComparison.OrdinalIgnoreCase));
                    if (vpnConfig == null)
                    {
                        logger.Warn("Для правила запуска \"" + app.Id +
                                    "\" не найдена VPN-конфигурация.");
                        return false;
                    }

                    succeeded = await vpnProvider.ConnectAsync(vpnConfig, cancellationToken)
                        .ConfigureAwait(false);
                }

                if (!succeeded)
                {
                    logger.Warn("VPN-правило для приложения \"" + app.Id + "\" не выполнено.");
                }

                return succeeded;
            }
            catch (Exception ex)
            {
                logger.Error("Ошибка VPN-правила для приложения \"" + app.Id + "\": " + ex.Message);
                return false;
            }
        }
    }
}
