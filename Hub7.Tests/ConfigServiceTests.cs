using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Services;
using Xunit;

namespace Hub7.Tests
{
    public class ConfigServiceTests : IDisposable
    {
        private readonly string tempDirectory;

        public ConfigServiceTests()
        {
            tempDirectory = Path.Combine(
                Path.GetTempPath(),
                "Hub7.Tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDirectory);
        }

        [Fact]
        public void RoundTrip_SavesAndLoadsFullConfig()
        {
            string path = GetConfigPath();
            ConfigService service = new ConfigService(path);
            Hub7Config config = ConfigService.CreateDefault();

            config.Apps.Add(new AppEntry
            {
                Id = "app-steam",
                Name = "Steam",
                Path = @"C:\Games\Steam.exe",
                Args = "-silent",
                IconPath = @"C:\Games\steam.ico"
            });

            service.Save(config);
            Hub7Config loaded = service.Load();

            Assert.True(service.Validate(loaded).IsValid);
            Assert.Equal("Играть", loaded.Modes[0].Name);
            Assert.Equal("Minecraft 1.20.1", loaded.MinecraftProfiles[0].Name);
            Assert.Equal("Git status", loaded.Snippets[0].Title);
            Assert.Equal("Основной VPN", loaded.VpnConfigs[0].Name);
            Assert.Equal("Steam", loaded.Apps[0].Name);
        }

        [Fact]
        public void Load_WhenFileDoesNotExist_CreatesValidDefaultConfig()
        {
            string path = GetConfigPath();
            ConfigService service = new ConfigService(path);

            Hub7Config loaded = service.Load();

            Assert.True(File.Exists(path));
            Assert.True(service.Validate(loaded).IsValid);
            Assert.Equal("Играть", loaded.Modes[0].Name);
        }

        [Fact]
        public void Load_WhenJsonIsBroken_ReturnsDefaultAndLogsError()
        {
            string path = GetConfigPath();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, "{ broken json", Encoding.UTF8);
            TestLogger logger = new TestLogger();
            ConfigService service = new ConfigService(path, logger);

            Hub7Config loaded = service.Load();

            Assert.NotNull(loaded);
            Assert.True(service.Validate(loaded).IsValid);
            Assert.True(logger.ErrorCount > 0);
        }

        [Fact]
        public void Validate_DetectsDuplicateIdMissingProfileEmptyModeNameAndUnknownAction()
        {
            string path = GetConfigPath();
            ConfigService service = new ConfigService(path);
            Hub7Config config = ConfigService.CreateDefault();

            config.Modes.Add(new Mode
            {
                Id = config.Modes[0].Id,
                Name = "",
                Hotkey = "Ctrl+Alt+2"
            });
            config.MinecraftProfiles.Add(new McProfile
            {
                Id = config.MinecraftProfiles[0].Id,
                Name = "Duplicate",
                Directory = "",
                Version = "",
                JvmArgs = ""
            });

            config.Modes[0].Actions.Add(new ModeAction
            {
                Type = ActionType.Launch,
                ProfileId = "missing-profile"
            });
            config.Modes[0].Actions.Add(new ModeAction
            {
                Type = (ActionType)999
            });

            ValidationResult result = service.Validate(config);

            Assert.False(result.IsValid);
            Assert.Contains(result.Errors, error => error.Contains("Дублирующийся Id"));
            Assert.Contains(result.Errors, error => error.Contains("missing-profile"));
            Assert.Contains(result.Errors, error => error.Contains("Пустое имя"));
            Assert.Contains(result.Errors, error => error.Contains("Неизвестный тип"));
        }

        [Fact]
        public void Load_WhenJsonContainsUnknownActionType_ReturnsDefaultConfig()
        {
            string path = GetConfigPath();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(
                path,
                "{\"Modes\":[{\"Id\":\"mode\",\"Name\":\"Test\",\"Hotkey\":\"Ctrl+Alt+1\",\"Actions\":[{\"Type\":\"Unknown\"}]}],\"MinecraftProfiles\":[],\"Snippets\":[],\"VpnConfigs\":[],\"Apps\":[],\"Settings\":{\"SearchHotkey\":\"Ctrl+Space\",\"ModeHotkeyPrefix\":\"Ctrl+Alt+\"}}",
                Encoding.UTF8);
            ConfigService service = new ConfigService(path);

            Hub7Config loaded = service.Load();

            Assert.NotNull(loaded);
            Assert.True(service.Validate(loaded).IsValid);
            Assert.Equal("Играть", loaded.Modes[0].Name);
        }

        [Fact]
        public void Save_CreatesReadableConfigFile()
        {
            string path = GetConfigPath();
            ConfigService service = new ConfigService(path);
            Hub7Config config = ConfigService.CreateDefault();

            service.Save(config);

            Assert.True(File.Exists(path));
            Assert.True(new FileInfo(path).Length > 0);

            Hub7Config loaded = service.Load();
            Assert.True(service.Validate(loaded).IsValid);
        }

        private string GetConfigPath()
        {
            return Path.Combine(tempDirectory, "Hub7", "config.json");
        }

        public void Dispose()
        {
            if (Directory.Exists(tempDirectory))
            {
                Directory.Delete(tempDirectory, true);
            }
        }

        private sealed class TestLogger : ILogger
        {
            public int ErrorCount { get; private set; }

            public void Info(string message)
            {
            }

            public void Warn(string message)
            {
            }

            public void Error(string message)
            {
                ErrorCount++;
            }
        }
    }
}
