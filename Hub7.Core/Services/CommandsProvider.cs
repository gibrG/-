using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;

namespace Hub7.Core.Services
{
    /// <summary>Разбирает и выполняет команды, начинающиеся с символа &gt;.</summary>
    public sealed class CommandsProvider : ISearchProvider
    {
        private readonly Hub7Config config;
        private readonly IVpnProvider vpnProvider;
        private readonly IMediaService mediaService;
        private readonly IProcessService processService;
        private readonly ILogger logger;
        private readonly McProfileService mcProfileService;

        public CommandsProvider(
            Hub7Config config,
            IVpnProvider vpnProvider,
            IMediaService mediaService,
            IProcessService processService,
            ILogger logger,
            McProfileService mcProfileService = null)
        {
            this.config = config ?? throw new ArgumentNullException("config");
            this.vpnProvider = vpnProvider ?? throw new ArgumentNullException("vpnProvider");
            this.mediaService = mediaService ?? throw new ArgumentNullException("mediaService");
            this.processService = processService ?? throw new ArgumentNullException("processService");
            this.logger = logger ?? new NullLogger();
            this.mcProfileService = mcProfileService;
        }

        public string Name
        {
            get { return "Commands"; }
        }

        public Task<IReadOnlyList<SearchResultItem>> SearchAsync(
            string query,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(query) || !query.TrimStart().StartsWith(">", StringComparison.Ordinal))
            {
                return Task.FromResult<IReadOnlyList<SearchResultItem>>(new List<SearchResultItem>());
            }

            string[] parts = query.Trim().Substring(1)
                .Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 &&
                string.Equals(parts[0], "vpn", StringComparison.OrdinalIgnoreCase) &&
                (Is(parts[1], "on") || Is(parts[1], "off")))
            {
                bool enabled = Is(parts[1], "on");
                return OneResult(
                    "command:vpn:" + parts[1].ToLowerInvariant(),
                    "VPN " + (enabled ? "включить" : "выключить"),
                    "Команда",
                    item => RunProviderOperation(
                        () => vpnProvider.SetStateAsync(null, enabled, CancellationToken.None),
                        item.Title));
            }

            if (parts.Length == 2 && Is(parts[0], "mc"))
            {
                McProfile profile = mcProfileService == null
                    ? (config.MinecraftProfiles ?? new List<McProfile>())
                        .FirstOrDefault(candidate => candidate != null &&
                            string.Equals(candidate.Id, parts[1], StringComparison.OrdinalIgnoreCase))
                    : mcProfileService.Load(parts[1]);
                if (profile != null)
                {
                    return OneResult(
                        "command:mc:" + profile.Id,
                        "Minecraft: " + profile.Name,
                        "Запустить профиль " + profile.Id,
                        _ => StartProfile(profile));
                }
            }

            if (parts.Length >= 2 && Is(parts[0], "music"))
            {
                string command = parts[1].ToLowerInvariant();
                if (!new[] { "play", "pause", "next", "prev", "playlist" }
                    .Any(candidate => Is(command, candidate)))
                {
                    return Task.FromResult<IReadOnlyList<SearchResultItem>>(new List<SearchResultItem>());
                }

                string playlist = parts.Length > 2
                    ? string.Join(" ", parts.Skip(2))
                    : null;
                return OneResult(
                    "command:music:" + command,
                    command == "playlist" && !string.IsNullOrWhiteSpace(playlist)
                        ? "Музыка: плейлист"
                        : "Музыка: " + command,
                    command == "playlist" ? playlist ?? "Плейлист по умолчанию" : "Команда",
                    item => RunProviderOperation(
                        () => command == "play"
                            ? mediaService.PlayAsync(CancellationToken.None)
                            : command == "playlist"
                                ? mediaService.PlayPlaylistAsync(playlist, CancellationToken.None)
                            : mediaService.ExecuteCommandAsync(command, CancellationToken.None),
                        item.Title));
            }

            logger.Warn("Неизвестная команда поиска: " + query);
            return Task.FromResult<IReadOnlyList<SearchResultItem>>(new List<SearchResultItem>());
        }

        private static Task<IReadOnlyList<SearchResultItem>> OneResult(
            string id,
            string title,
            string subtitle,
            Action<SearchResultItem> action)
        {
            return Task.FromResult<IReadOnlyList<SearchResultItem>>(new[]
            {
                new SearchResultItem
                {
                    Id = id,
                    Title = title,
                    Subtitle = subtitle,
                    Kind = SearchResultKind.Command,
                    Score = 120,
                    Action = action
                }
            });
        }

        private void StartProfile(McProfile profile)
        {
            if (mcProfileService != null)
            {
                try
                {
                    Task<bool> launch = mcProfileService.LaunchProfile(profile, CancellationToken.None);
                    launch.ContinueWith(completed =>
                    {
                        if (completed.IsFaulted)
                            logger.Warn("Не удалось запустить профиль Minecraft \"" + profile.Id + "\": " +
                                        completed.Exception.GetBaseException().Message);
                        else if (completed.IsCanceled ||
                                 (completed.Status == TaskStatus.RanToCompletion && !completed.Result))
                            logger.Warn("Не удалось запустить профиль Minecraft \"" + profile.Id + "\".");
                    }, TaskScheduler.Default);
                }
                catch (Exception ex)
                {
                    logger.Error("Ошибка запуска профиля Minecraft \"" + profile.Id + "\": " + ex.Message);
                }
                return;
            }

            AppEntry app = (config.Apps ?? new List<AppEntry>()).FirstOrDefault(candidate =>
                candidate != null &&
                string.Equals(candidate.Id, profile.Id, StringComparison.OrdinalIgnoreCase));
            if (app == null)
            {
                logger.Warn("Для профиля Minecraft \"" + profile.Id + "\" не настроено приложение запуска.");
                return;
            }

            if (!processService.Start(app))
            {
                logger.Warn("Не удалось запустить профиль Minecraft \"" + profile.Id + "\".");
            }
        }

        private void RunProviderOperation(Func<Task<bool>> operation, string description)
        {
            Task<bool> task;
            try
            {
                task = operation();
            }
            catch (Exception ex)
            {
                logger.Error("Команда \"" + description + "\" завершилась с ошибкой: " + ex.Message);
                return;
            }

            if (task == null)
            {
                logger.Error("Команда \"" + description + "\" не вернула задачу выполнения.");
                return;
            }

            task.ContinueWith(completed =>
            {
                if (completed.IsFaulted)
                {
                    logger.Error("Команда \"" + description + "\" завершилась с ошибкой: " +
                                 completed.Exception.GetBaseException().Message);
                }
                else if (completed.Status == TaskStatus.RanToCompletion && !completed.Result)
                {
                    VpnStatus status = description.StartsWith("VPN", StringComparison.OrdinalIgnoreCase)
                        ? vpnProvider.GetStatus()
                        : null;
                    string details = status == null || string.IsNullOrWhiteSpace(status.ErrorMessage)
                        ? "операция не выполнена."
                        : status.ErrorMessage;
                    logger.Warn("Команда \"" + description + "\" не выполнена: " + details);
                }
            }, TaskScheduler.Default);
        }

        private static bool Is(string value, string expected)
        {
            return string.Equals(value, expected, StringComparison.OrdinalIgnoreCase);
        }
    }
}
