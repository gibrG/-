using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;

namespace Hub7.Core.Services
{
    /// <summary>Загружает, сохраняет и проверяет конфигурацию Hub7.</summary>
    public sealed class ConfigService
    {
        private readonly string configPath;
        private readonly ILogger logger;
        private readonly DataContractJsonSerializer serializer;

        /// <summary>Создаёт сервис для стандартного файла конфигурации.</summary>
        public ConfigService()
            : this(GetDefaultConfigPath(), new NullLogger())
        {
        }

        /// <summary>Создаёт сервис с указанным логгером и стандартным файлом.</summary>
        public ConfigService(ILogger logger)
            : this(GetDefaultConfigPath(), logger)
        {
        }

        /// <summary>Создаёт сервис для указанного файла конфигурации.</summary>
        public ConfigService(string path)
            : this(path, new NullLogger())
        {
        }

        /// <summary>Создаёт сервис для указанного файла конфигурации и логгера.</summary>
        public ConfigService(string path, ILogger logger)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("Путь к конфигурации не задан.", "path");
            }

            configPath = path;
            this.logger = logger ?? new NullLogger();
            serializer = new DataContractJsonSerializer(typeof(Hub7Config));
        }

        /// <summary>Загружает конфигурацию или создаёт конфиг по умолчанию.</summary>
        public Hub7Config Load()
        {
            if (!File.Exists(configPath))
            {
                Hub7Config defaultConfig = CreateDefault();
                Save(defaultConfig);
                logger.Info("Создан конфиг по умолчанию: " + configPath);
                return defaultConfig;
            }

            try
            {
                using (FileStream stream = File.OpenRead(configPath))
                {
                    Hub7Config config = (Hub7Config)serializer.ReadObject(stream);
                    if (config == null)
                    {
                        throw new SerializationException("JSON не содержит объект конфигурации.");
                    }

                    Normalize(config);
                    return config;
                }
            }
            catch (Exception ex)
            {
                if (ex is IOException ||
                    ex is UnauthorizedAccessException ||
                    ex is SerializationException)
                {
                    logger.Error("Не удалось загрузить конфиг \"" + configPath + "\": " + ex.Message);
                    Hub7Config defaultConfig = CreateDefault();
                    Save(defaultConfig);
                    return defaultConfig;
                }

                throw;
            }
        }

        /// <summary>Атомарно сохраняет конфигурацию.</summary>
        public void Save(Hub7Config config)
        {
            if (config == null)
            {
                throw new ArgumentNullException("config");
            }

            string directory = Path.GetDirectoryName(configPath);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempPath = configPath + "." + Guid.NewGuid().ToString("N") + ".tmp";

            try
            {
                using (FileStream stream = new FileStream(
                    tempPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None))
                {
                    serializer.WriteObject(stream, config);
                }

                ReplaceFile(tempPath);
            }
            catch (Exception ex)
            {
                logger.Error("Не удалось сохранить конфиг \"" + configPath + "\": " + ex.Message);
                throw;
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    try
                    {
                        File.Delete(tempPath);
                    }
                    catch (IOException)
                    {
                    }
                }
            }
        }

        /// <summary>Проверяет ссылки и данные конфигурации.</summary>
        public ValidationResult Validate(Hub7Config config)
        {
            List<string> errors = new List<string>();
            if (config == null)
            {
                errors.Add("Конфиг не задан.");
                return new ValidationResult(errors);
            }

            Normalize(config);

            ValidateUniqueIds("Modes", config.Modes, mode => mode.Id, mode => mode.Name, errors);
            ValidateUniqueIds("MinecraftProfiles", config.MinecraftProfiles, profile => profile.Id, profile => profile.Name, errors);
            ValidateUniqueIds("Snippets", config.Snippets, snippet => snippet.Id, snippet => snippet.Title, errors);
            ValidateUniqueIds("VpnConfigs", config.VpnConfigs, vpn => vpn.Id, vpn => vpn.Name, errors);
            ValidateUniqueIds("Apps", config.Apps, app => app.Id, app => app.Name, errors);

            HashSet<string> profileIds = BuildIdSet(config.MinecraftProfiles, profile => profile.Id);
            HashSet<string> vpnIds = BuildIdSet(config.VpnConfigs, vpn => vpn.Id);
            HashSet<string> appIds = BuildIdSet(config.Apps, app => app.Id);
            HashSet<string> modeHotkeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (VpnRule rule in config.VpnRules)
            {
                if (rule == null)
                {
                    errors.Add("Пустое VPN-правило.");
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(rule.VpnConfigId) &&
                    !vpnIds.Contains(rule.VpnConfigId))
                {
                    errors.Add("VPN-правило ссылается на отсутствующую конфигурацию \"" +
                               rule.VpnConfigId + "\".");
                }

                if (string.IsNullOrWhiteSpace(rule.AppId))
                {
                    errors.Add("В VPN-правиле не задан Id приложения.");
                }
                else if (!appIds.Contains(rule.AppId))
                {
                    errors.Add("VPN-правило ссылается на отсутствующее приложение \"" +
                               rule.AppId + "\".");
                }
            }

            foreach (Mode mode in config.Modes)
            {
                if (string.IsNullOrWhiteSpace(mode.Name))
                {
                    errors.Add("Имя режима не заполнено.");
                }

                uint modifiers;
                uint virtualKey;
                if (!HotkeyParser.TryParse(mode.Hotkey, out modifiers, out virtualKey))
                {
                    errors.Add("Некорректный хоткей режима \"" + mode.Name + "\".");
                }
                else if (!modeHotkeys.Add(modifiers + ":" + virtualKey))
                {
                    errors.Add("Хоткей режима \"" + mode.Name + "\" уже используется.");
                }

                foreach (ModeAction action in mode.Actions)
                {
                    if (!IsValidActionType(action.Type))
                    {
                        errors.Add("Неизвестный тип действия в режиме \"" + mode.Name + "\".");
                    }

                    if (action.Type == ActionType.Plugin && string.IsNullOrWhiteSpace(action.Target))
                    {
                        errors.Add("В действии плагина режима \"" + mode.Name + "\" не задан ID действия.");
                    }

                    if (!string.IsNullOrWhiteSpace(action.ProfileId) &&
                        !profileIds.Contains(action.ProfileId))
                    {
                        errors.Add("Действие режима \"" + mode.Name +
                                   "\" ссылается на отсутствующий профиль Minecraft \"" +
                                   action.ProfileId + "\".");
                    }

                    if (!string.IsNullOrWhiteSpace(action.VpnConfigId) &&
                        !vpnIds.Contains(action.VpnConfigId))
                    {
                        errors.Add("Действие режима \"" + mode.Name +
                                   "\" ссылается на отсутствующий VPN-конфиг \"" +
                                   action.VpnConfigId + "\".");
                    }
                }
            }

            if (config.Settings != null)
            {
                if (!IsValidHotkey(config.Settings.SearchHotkey))
                {
                    errors.Add("Некорректный хоткей глобального поиска.");
                }

                if (!IsValidHotkey(config.Settings.MainWindowHotkey))
                {
                    errors.Add("Некорректный хоткей главного окна.");
                }

                if (!IsValidModeHotkeyPrefix(config.Settings.ModeHotkeyPrefix))
                {
                    errors.Add("Некорректный префикс хоткеев режимов.");
                }
            }

            return new ValidationResult(errors);
        }

        /// <summary>Создаёт стандартную конфигурацию при первом запуске.</summary>
        public static Hub7Config CreateDefault()
        {
            Hub7Config config = new Hub7Config();
            AddDefaultApps(config);
            config.MinecraftProfiles.Add(new McProfile
            {
                Id = "mc-1",
                Name = "Minecraft 1.20.1",
                Directory = "%APPDATA%\\.minecraft",
                Version = "1.20.1",
                JvmArgs = "-Xmx4G",
                LauncherPath = @"C:\Users\Admin\AppData\Roaming\.tlauncher\legacy\Minecraft\LL.exe"
            });

            config.Snippets.Add(new Snippet
            {
                Id = "snippet-git-status",
                Tag = "git",
                Title = "Git status",
                Text = "git status"
            });
            config.Snippets.Add(new Snippet
            {
                Id = "snippet-deepseek-review",
                Tag = "deepseek",
                Title = "DeepSeek: code review",
                Text = "Review the following code for correctness, edge cases, and maintainability. Explain findings and suggest focused fixes:\n\n{code}"
            });
            config.Snippets.Add(new Snippet
            {
                Id = "snippet-git-check",
                Tag = "git",
                Title = "Git: safe review commands",
                Text = "git status --short\ngit diff --check\ngit diff"
            });

            config.VpnConfigs.Add(new VpnConfig
            {
                Id = "vpn-main",
                Name = "Основной VPN",
                Type = VpnType.WireGuard,
                FilePath = ""
            });

            Mode playMode = new Mode
            {
                Id = "mode-play",
                Name = "Играть",
                Hotkey = "Ctrl+Alt+1"
            };

            playMode.Actions.Add(new ModeAction
            {
                Type = ActionType.Launch,
                Target = "steam://rungameid/0"
            });
            playMode.Actions.Add(new ModeAction
            {
                Type = ActionType.Launch,
                ProfileId = "mc-1"
            });
            playMode.Actions.Add(new ModeAction
            {
                Type = ActionType.Vpn,
                VpnConfigId = "vpn-main",
                VpnState = true
            });
            playMode.Actions.Add(new ModeAction
            {
                Type = ActionType.Music,
                Target = "play"
            });
            playMode.Actions.Add(new ModeAction
            {
                Type = ActionType.Dnd,
                VpnState = true
            });

            config.Modes.Add(playMode);
            return config;
        }

        private static void AddDefaultApps(Hub7Config config)
        {
            if (config.Apps.Count > 0)
            {
                return;
            }

            config.Apps.AddRange(new[]
            {
                new AppEntry
                {
                    Id = "default-steam",
                    Name = "Steam",
                    Path = @"%ProgramFiles(x86)%\Steam\steam.exe"
                },
                new AppEntry
                {
                    Id = "vesktop",
                    Name = "Vesktop",
                    Path = @"C:\Users\Admin\AppData\Local\vesktop\vesktop.exe"
                },
                new AppEntry
                {
                    Id = "legacy-launcher",
                    Name = "Legacy Launcher",
                    Path = @"C:\Users\Admin\AppData\Roaming\.tlauncher\legacy\Minecraft\LL.exe"
                },
                new AppEntry
                {
                    Id = "default-browser",
                    Name = "Браузер",
                    Path = @"%ProgramFiles%\Internet Explorer\iexplore.exe"
                }
            });
        }

        private static void MigrateLegacyApps(Hub7Config config)
        {
            MigrateSeededAppPath(
                config,
                "vesktop",
                new[]
                {
                    @"%LOCALAPPDATA%\Programs\Vesktop\vesktop.exe",
                    @"%LOCALAPPDATA%\Discord\Update.exe"
                },
                @"C:\Users\Admin\AppData\Local\vesktop\vesktop.exe");
            MigrateSeededAppPath(
                config,
                "legacy-launcher",
                new[]
                {
                    @"%APPDATA%\.minecraft\LegacyLauncher\LegacyLauncher.exe"
                },
                @"C:\Users\Admin\AppData\Roaming\.tlauncher\legacy\Minecraft\LL.exe");
            MigrateLegacyApp(
                config,
                "discord",
                "vesktop",
                new[] { "Discord" },
                "Vesktop",
                @"%LOCALAPPDATA%\Discord\Update.exe",
                @"C:\Users\Admin\AppData\Local\vesktop\vesktop.exe",
                "--processStart Discord.exe",
                string.Empty);
            MigrateLegacyApp(
                config,
                "default-discord",
                "vesktop",
                new[] { "Discord" },
                "Vesktop",
                @"%LOCALAPPDATA%\Discord\Update.exe",
                @"C:\Users\Admin\AppData\Local\vesktop\vesktop.exe",
                "--processStart Discord.exe",
                string.Empty);
            MigrateLegacyApp(
                config,
                "minecraft",
                "legacy-launcher",
                new[] { "Minecraft", "Minecraft Launcher" },
                "Legacy Launcher",
                @"%ProgramFiles(x86)%\Minecraft Launcher\MinecraftLauncher.exe",
                @"C:\Users\Admin\AppData\Roaming\.tlauncher\legacy\Minecraft\LL.exe",
                string.Empty,
                string.Empty);
            MigrateLegacyApp(
                config,
                "default-minecraft",
                "legacy-launcher",
                new[] { "Minecraft Launcher" },
                "Legacy Launcher",
                @"%ProgramFiles(x86)%\Minecraft Launcher\MinecraftLauncher.exe",
                @"C:\Users\Admin\AppData\Roaming\.tlauncher\legacy\Minecraft\LL.exe",
                string.Empty,
                string.Empty);
        }

        private static void MigrateSeededAppPath(
            Hub7Config config,
            string appId,
            string[] oldPaths,
            string newPath)
        {
            foreach (AppEntry app in config.Apps)
            {
                if (app == null || !string.Equals(app.Id, appId, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                foreach (string oldPath in oldPaths)
                {
                    if (string.Equals(app.Path, oldPath, StringComparison.OrdinalIgnoreCase))
                    {
                        app.Path = newPath;
                        break;
                    }
                }
            }
        }

        private static void MigrateLegacyApp(
            Hub7Config config,
            string oldId,
            string newId,
            string[] oldNames,
            string newName,
            string oldDefaultPath,
            string newDefaultPath,
            string oldDefaultArgs,
            string newDefaultArgs)
        {
            AppEntry legacyEntry = null;
            foreach (AppEntry app in config.Apps)
            {
                if (app != null && string.Equals(app.Id, oldId, StringComparison.OrdinalIgnoreCase))
                {
                    legacyEntry = app;
                    break;
                }
            }

            if (legacyEntry == null)
            {
                return;
            }

            foreach (AppEntry app in config.Apps)
            {
                if (app != null &&
                    !ReferenceEquals(app, legacyEntry) &&
                    string.Equals(app.Id, newId, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }

            legacyEntry.Id = newId;
            if (string.IsNullOrWhiteSpace(legacyEntry.Name) || ContainsName(oldNames, legacyEntry.Name))
            {
                legacyEntry.Name = newName;
            }

            if (string.IsNullOrWhiteSpace(legacyEntry.Path) ||
                string.Equals(legacyEntry.Path, oldDefaultPath, StringComparison.OrdinalIgnoreCase))
            {
                legacyEntry.Path = newDefaultPath;
            }

            if (string.IsNullOrWhiteSpace(legacyEntry.Args) ||
                string.Equals(legacyEntry.Args, oldDefaultArgs, StringComparison.Ordinal))
            {
                legacyEntry.Args = newDefaultArgs;
            }
        }

        private static bool ContainsName(string[] names, string name)
        {
            foreach (string candidate in names)
            {
                if (string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static string GetDefaultConfigPath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "Hub7", "config.json");
        }

        private static void Normalize(Hub7Config config)
        {
            if (config.Modes == null)
            {
                config.Modes = new List<Mode>();
            }

            if (config.MinecraftProfiles == null)
            {
                config.MinecraftProfiles = new List<McProfile>();
            }

            if (config.Snippets == null)
            {
                config.Snippets = new List<Snippet>();
            }

            if (config.VpnConfigs == null)
            {
                config.VpnConfigs = new List<VpnConfig>();
            }

            if (config.VpnRules == null)
            {
                config.VpnRules = new List<VpnRule>();
            }

            if (config.Apps == null)
            {
                config.Apps = new List<AppEntry>();
            }

            MigrateLegacyApps(config);
            AddDefaultApps(config);

            if (config.Settings == null)
            {
                config.Settings = new Hub7Settings();
            }
            else if (string.IsNullOrWhiteSpace(config.Settings.MainWindowHotkey))
            {
                config.Settings.MainWindowHotkey = "Ctrl+Alt+0";
            }

            if (string.IsNullOrWhiteSpace(config.Settings.WireGuardExePath))
            {
                config.Settings.WireGuardExePath = @"C:\Program Files\WireGuard\wireguard.exe";
            }

            if (config.Settings.YandexClientId == null)
            {
                config.Settings.YandexClientId = string.Empty;
            }

            if (config.Settings.YandexDefaultPlaylist == null)
            {
                config.Settings.YandexDefaultPlaylist = string.Empty;
            }

            foreach (Mode mode in config.Modes)
            {
                if (mode != null && mode.Actions == null)
                {
                    mode.Actions = new List<ModeAction>();
                }

                if (mode != null)
                {
                    foreach (ModeAction action in mode.Actions)
                    {
                        if (action != null && action.Urls == null)
                        {
                            action.Urls = new List<string>();
                        }
                    }
                }
            }
        }

        private static void ValidateUniqueIds<T>(
            string collectionName,
            IEnumerable<T> items,
            Func<T, string> idSelector,
            Func<T, string> nameSelector,
            List<string> errors)
        {
            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (T item in items)
            {
                if (item == null)
                {
                    continue;
                }

                string id = idSelector(item);
                string name = nameSelector(item);

                if (string.IsNullOrWhiteSpace(id))
                {
                    errors.Add("Пустой Id в коллекции " + collectionName + ".");
                }
                else if (!ids.Add(id))
                {
                    errors.Add("Дублирующийся Id \"" + id + "\" в коллекции " + collectionName + ".");
                }

                if (string.IsNullOrWhiteSpace(name))
                {
                    errors.Add("Пустое имя в коллекции " + collectionName + ".");
                }
            }
        }

        private static HashSet<string> BuildIdSet<T>(
            IEnumerable<T> items,
            Func<T, string> idSelector)
        {
            HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (T item in items)
            {
                if (item != null)
                {
                    string id = idSelector(item);
                    if (!string.IsNullOrWhiteSpace(id))
                    {
                        ids.Add(id);
                    }
                }
            }

            return ids;
        }

        private static bool IsValidActionType(ActionType type)
        {
            return type == ActionType.Launch ||
                   type == ActionType.Close ||
                   type == ActionType.Vpn ||
                   type == ActionType.Music ||
                   type == ActionType.Dnd ||
                   type == ActionType.OpenUrls ||
                   type == ActionType.Plugin;
        }

        private static bool IsValidHotkey(string hotkey)
        {
            if (string.IsNullOrWhiteSpace(hotkey))
            {
                return false;
            }

            string[] parts = hotkey.Split('+');
            if (parts.Length < 2)
            {
                return false;
            }

            foreach (string part in parts)
            {
                if (string.IsNullOrWhiteSpace(part))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool IsValidModeHotkeyPrefix(string prefix)
        {
            if (string.IsNullOrWhiteSpace(prefix))
            {
                return false;
            }

            return prefix.EndsWith("+", StringComparison.Ordinal);
        }

        private void ReplaceFile(string tempPath)
        {
            if (!File.Exists(configPath))
            {
                File.Move(tempPath, configPath);
                return;
            }

            try
            {
                File.Replace(tempPath, configPath, null);
            }
            catch (PlatformNotSupportedException)
            {
                File.Copy(tempPath, configPath, true);
                File.Delete(tempPath);
            }
            catch (IOException)
            {
                File.Copy(tempPath, configPath, true);
                File.Delete(tempPath);
            }
        }
    }
}
