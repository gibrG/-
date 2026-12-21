using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;

namespace Hub7.Core.Services
{
    public sealed class McProfileService
    {
        private readonly ConfigService configService;
        private readonly IProcessService processService;
        private readonly ILogger logger;
        private Hub7Config config;

        public McProfileService(
            Hub7Config config,
            ConfigService configService,
            IProcessService processService,
            ILogger logger)
        {
            this.config = config ?? throw new ArgumentNullException("config");
            this.configService = configService ?? throw new ArgumentNullException("configService");
            this.processService = processService ?? throw new ArgumentNullException("processService");
            this.logger = logger ?? new NullLogger();
        }

        public IReadOnlyList<McProfile> List()
        {
            return (config.MinecraftProfiles ?? new List<McProfile>())
                .Where(profile => profile != null)
                .ToList()
                .AsReadOnly();
        }

        public void UpdateConfig(Hub7Config updatedConfig)
        {
            config = updatedConfig ?? throw new ArgumentNullException("updatedConfig");
        }

        public McProfile Load(string id)
        {
            return (config.MinecraftProfiles ?? new List<McProfile>())
                .FirstOrDefault(profile => profile != null &&
                    string.Equals(profile.Id, id, StringComparison.OrdinalIgnoreCase));
        }

        public void Save(McProfile profile)
        {
            if (profile == null) throw new ArgumentNullException("profile");
            if (string.IsNullOrWhiteSpace(profile.Id) || string.IsNullOrWhiteSpace(profile.Name))
                throw new ArgumentException("Для профиля необходимы Id и имя.", "profile");

            List<McProfile> profiles = config.MinecraftProfiles ?? new List<McProfile>();
            McProfile existing = profiles.FirstOrDefault(item => item != null &&
                string.Equals(item.Id, profile.Id, StringComparison.OrdinalIgnoreCase));
            if (existing == null)
                profiles.Add(profile);
            else
            {
                int index = profiles.IndexOf(existing);
                profiles[index] = profile;
            }

            config.MinecraftProfiles = profiles;
            configService.Save(config);
        }

        public bool Delete(string id)
        {
            McProfile profile = Load(id);
            if (profile == null) return false;
            config.MinecraftProfiles.Remove(profile);
            configService.Save(config);
            return true;
        }

        public Task<bool> LaunchProfile(McProfile profile, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (profile == null) throw new ArgumentNullException("profile");

            bool useLauncher = !string.IsNullOrWhiteSpace(profile.LauncherPath);
            string executable = Environment.ExpandEnvironmentVariables(
                useLauncher ? profile.LauncherPath : profile.JavaPath ?? string.Empty);
            string arguments = useLauncher
                ? profile.LauncherArgs
                : ((profile.JvmArgs ?? string.Empty) + " " + (profile.JavaArgs ?? string.Empty)).Trim();
            string workingDirectory = Environment.ExpandEnvironmentVariables(profile.Directory ?? string.Empty);
            if (string.IsNullOrWhiteSpace(executable) || !File.Exists(executable))
            {
                string message = useLauncher
                    ? "Путь к Legacy Launcher не найден."
                    : "Не найден javaw.exe. Настройте JavaPath или LauncherPath у профиля.";
                logger.Warn("Не удалось запустить Minecraft \"" + profile.Name + "\": " + message);
                return Task.FromResult(false);
            }

            if (!useLauncher && string.IsNullOrWhiteSpace(profile.JavaArgs))
            {
                logger.Warn("Не удалось запустить Minecraft \"" + profile.Name +
                            "\": для прямого запуска задайте JavaArgs с classpath и главным классом игры.");
                return Task.FromResult(false);
            }

            if (!string.IsNullOrWhiteSpace(workingDirectory) && !Directory.Exists(workingDirectory))
            {
                logger.Warn("Не удалось запустить Minecraft \"" + profile.Name +
                            "\": папка профиля не найдена: " + workingDirectory);
                return Task.FromResult(false);
            }

            bool started = processService.Start(new AppEntry
            {
                Id = "minecraft-" + profile.Id,
                Name = profile.Name,
                Path = executable,
                Args = arguments ?? string.Empty,
                WorkingDirectory = workingDirectory
            });
            if (!started)
                logger.Warn("Процесс запуска Minecraft не стартовал для профиля \"" + profile.Id + "\".");
            return Task.FromResult(started);
        }
    }
}
