using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Plugins;

namespace Hub7.Core.Services
{
    /// <summary>Последовательно выполняет действия режима и формирует отчёт.</summary>
    public sealed class ModeService : IModeService
    {
        private readonly IProcessService processService;
        private readonly IVpnProvider vpnProvider;
        private readonly IMediaService mediaService;
        private readonly IDndService dndService;
        private readonly ILogger logger;
        private readonly McProfileService mcProfileService;
        private readonly PluginManager pluginManager;
        private Hub7Config config;

        public ModeService(
            Hub7Config config,
            IProcessService processService,
            IVpnProvider vpnProvider,
            IMediaService mediaService,
            IDndService dndService,
            ILogger logger,
            McProfileService mcProfileService = null,
            PluginManager pluginManager = null)
        {
            this.config = config ?? throw new ArgumentNullException("config");
            this.processService = processService ?? throw new ArgumentNullException("processService");
            this.vpnProvider = vpnProvider ?? throw new ArgumentNullException("vpnProvider");
            this.mediaService = mediaService ?? throw new ArgumentNullException("mediaService");
            this.dndService = dndService ?? throw new ArgumentNullException("dndService");
            this.logger = logger ?? new NullLogger();
            this.mcProfileService = mcProfileService;
            this.pluginManager = pluginManager;
        }

        public void UpdateConfig(Hub7Config updatedConfig)
        {
            config = updatedConfig ?? throw new ArgumentNullException("updatedConfig");
        }

        public async Task<ModeExecutionResult> ExecuteAsync(Mode mode, CancellationToken cancellationToken)
        {
            if (mode == null)
            {
                throw new ArgumentNullException("mode");
            }

            ModeExecutionResult result = new ModeExecutionResult
            {
                ModeId = mode.Id,
                Success = true
            };

            IEnumerable<ModeAction> actions = mode.Actions == null
                ? Enumerable.Empty<ModeAction>()
                : mode.Actions;
            foreach (ModeAction action in actions)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    result.Actions.Add(new ActionReport
                    {
                        ActionType = action == null ? default(ActionType) : action.Type,
                        Success = false,
                        Message = "Выполнение отменено."
                    });
                    result.Success = false;
                    continue;
                }

                if (action == null)
                {
                    result.Actions.Add(new ActionReport
                    {
                        Success = false,
                        Message = "Действие не задано."
                    });
                    result.Success = false;
                    continue;
                }

                try
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    string message = await ExecuteActionAsync(action, cancellationToken).ConfigureAwait(false);
                    result.Actions.Add(new ActionReport
                    {
                        ActionType = action.Type,
                        Success = true,
                        Message = message
                    });
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    result.Actions.Add(new ActionReport
                    {
                        ActionType = action.Type,
                        Success = false,
                        Message = "Выполнение отменено."
                    });
                    result.Success = false;
                }
                catch (Exception ex)
                {
                    logger.Error("Ошибка действия " + action.Type + " режима \"" + mode.Name + "\": " + ex.Message);
                    result.Actions.Add(new ActionReport
                    {
                        ActionType = action.Type,
                        Success = false,
                        Message = ex.Message
                    });
                    result.Success = false;
                }
            }

            return result;
        }

        private async Task<string> ExecuteActionAsync(ModeAction action, CancellationToken cancellationToken)
        {
            switch (action.Type)
            {
                case ActionType.Launch:
                {
                    if (!string.IsNullOrWhiteSpace(action.ProfileId))
                    {
                        McProfile profile = (config.MinecraftProfiles ?? new List<McProfile>())
                            .FirstOrDefault(candidate => candidate != null &&
                                string.Equals(candidate.Id, action.ProfileId, StringComparison.OrdinalIgnoreCase));
                        if (profile == null)
                            throw new InvalidOperationException("Профиль Minecraft не найден: " + action.ProfileId);
                        if (mcProfileService == null)
                            throw new InvalidOperationException("Сервис запуска профилей Minecraft не настроен.");
                        bool launched = await mcProfileService.LaunchProfile(profile, cancellationToken)
                            .ConfigureAwait(false);
                        if (!launched)
                            throw new InvalidOperationException("Не удалось запустить профиль Minecraft \"" +
                                                                profile.Name + "\".");
                        return "Профиль Minecraft запущен.";
                    }

                    AppEntry app = CreateAppEntry(action);
                    if (!processService.Start(app))
                    {
                        throw new InvalidOperationException("Не удалось запустить \"" + app.Name + "\".");
                    }

                    return "Приложение запущено.";
                }
                case ActionType.Close:
                {
                    AppEntry app = CreateAppEntry(action);
                    if (!processService.Stop(app))
                    {
                        throw new InvalidOperationException("Не удалось остановить \"" + app.Name + "\".");
                    }

                    return "Приложение остановлено.";
                }
                case ActionType.Plugin:
                {
                    if (pluginManager == null)
                        throw new InvalidOperationException("Менеджер плагинов не настроен.");
                    bool succeeded = await pluginManager.ExecuteActionAsync(action.Target, cancellationToken)
                        .ConfigureAwait(false);
                    if (!succeeded)
                        throw new InvalidOperationException("Действие плагина \"" + action.Target + "\" завершилось ошибкой.");
                    return "Действие плагина выполнено.";
                }
                case ActionType.Vpn:
                {
                    bool succeeded;
                    if (!action.VpnState)
                    {
                        succeeded = await vpnProvider.DisconnectAsync(cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        VpnConfig vpnConfig = (config.VpnConfigs ?? new List<VpnConfig>())
                            .FirstOrDefault(candidate => candidate != null &&
                                string.Equals(
                                    candidate.Id,
                                    action.VpnConfigId,
                                    StringComparison.OrdinalIgnoreCase));
                        if (vpnConfig == null && string.IsNullOrWhiteSpace(action.VpnConfigId))
                        {
                            vpnConfig = (config.VpnConfigs ?? new List<VpnConfig>())
                                .FirstOrDefault(candidate => candidate != null);
                        }

                        if (vpnConfig == null)
                        {
                            throw new InvalidOperationException("VPN-конфигурация для действия не найдена.");
                        }

                        succeeded = await vpnProvider.ConnectAsync(vpnConfig, cancellationToken)
                            .ConfigureAwait(false);
                    }

                    if (!succeeded)
                    {
                        VpnStatus vpnStatus = vpnProvider.GetStatus();
                        throw new InvalidOperationException(
                            vpnStatus == null || string.IsNullOrWhiteSpace(vpnStatus.ErrorMessage)
                                ? "Не удалось изменить состояние VPN."
                                : vpnStatus.ErrorMessage);
                    }

                    return "VPN: выполнено.";
                }
                case ActionType.Music:
                {
                    string command = (action.Target ?? string.Empty).Trim();
                    bool succeeded;
                    if (string.Equals(command, "pause", StringComparison.OrdinalIgnoreCase))
                    {
                        succeeded = await mediaService.PauseAsync(cancellationToken).ConfigureAwait(false);
                    }
                    else if (string.Equals(command, "next", StringComparison.OrdinalIgnoreCase))
                    {
                        succeeded = await mediaService.NextAsync(cancellationToken).ConfigureAwait(false);
                    }
                    else if (string.Equals(command, "prev", StringComparison.OrdinalIgnoreCase))
                    {
                        succeeded = await mediaService.PrevAsync(cancellationToken).ConfigureAwait(false);
                    }
                    else if (string.Equals(command, "playlist", StringComparison.OrdinalIgnoreCase) ||
                             !string.IsNullOrWhiteSpace(action.Playlist))
                    {
                        succeeded = await mediaService.PlayPlaylistAsync(
                            action.Playlist,
                            cancellationToken).ConfigureAwait(false);
                    }
                    else
                    {
                        succeeded = await mediaService.PlayAsync(cancellationToken).ConfigureAwait(false);
                    }

                    if (!succeeded)
                    {
                        MediaState state = await mediaService.GetStateAsync(cancellationToken)
                            .ConfigureAwait(false);
                        throw new InvalidOperationException(
                            state == null || string.IsNullOrWhiteSpace(state.StatusMessage)
                                ? "Не удалось выполнить команду музыки."
                                : state.StatusMessage);
                    }

                    return "Музыка: выполнено.";
                }
                case ActionType.Dnd:
                    return await dndService.SetEnabledAsync(action.VpnState, cancellationToken)
                        .ConfigureAwait(false)
                        ? "DND: выполнено."
                        : "DND: пропущено — не реализовано.";
                case ActionType.OpenUrls:
                    OpenUrls(action);
                    return "URL-адреса открыты.";
                default:
                    throw new InvalidOperationException("Неизвестный тип действия: " + action.Type + ".");
            }
        }

        private AppEntry CreateAppEntry(ModeAction action)
        {
            AppEntry app = config.Apps.FirstOrDefault(candidate =>
                candidate != null &&
                (!string.IsNullOrWhiteSpace(action.Target) &&
                 (string.Equals(candidate.Id, action.Target, StringComparison.OrdinalIgnoreCase) ||
                  string.Equals(candidate.Name, action.Target, StringComparison.OrdinalIgnoreCase) ||
                  string.Equals(candidate.Path, action.Target, StringComparison.OrdinalIgnoreCase))));

            if (app != null)
            {
                return new AppEntry
                {
                    Id = app.Id,
                    Name = app.Name,
                    Path = app.Path,
                    Args = string.IsNullOrWhiteSpace(action.Args) ? app.Args : action.Args,
                    IconPath = app.IconPath
                };
            }

            if (string.IsNullOrWhiteSpace(action.Target))
            {
                throw new InvalidOperationException("Цель приложения не задана.");
            }

            return new AppEntry
            {
                Id = action.Target,
                Name = action.Target,
                Path = action.Target,
                Args = action.Args
            };
        }

        private static void OpenUrls(ModeAction action)
        {
            if (action.Urls == null || action.Urls.Count == 0)
            {
                throw new InvalidOperationException("Список URL-адресов пуст.");
            }

            foreach (string url in action.Urls)
            {
                Uri parsed;
                if (!Uri.TryCreate(url, UriKind.Absolute, out parsed) ||
                    (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps))
                {
                    throw new InvalidOperationException("Разрешены только абсолютные HTTP(S) URL.");
                }

                using (Process process = Process.Start(new ProcessStartInfo(url)
                {
                    UseShellExecute = true
                }))
                {
                    if (process == null)
                    {
                        throw new InvalidOperationException("Не удалось открыть URL: " + url);
                    }
                }
            }
        }
    }
}
