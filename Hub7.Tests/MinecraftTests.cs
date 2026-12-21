using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Services;
using Hub7.Integrations.Minecraft;
using Xunit;

namespace Hub7.Tests
{
    public class MinecraftTests
    {
        [Fact]
        public void McProfileService_SavesLoadsDeletesAndRejectsMissingExecutable()
        {
            string root = CreateTempDirectory();
            try
            {
                ConfigService configStore = new ConfigService(Path.Combine(root, "config.json"));
                Hub7Config config = new Hub7Config();
                FakeProcessService process = new FakeProcessService();
                McProfileService service = new McProfileService(config, configStore, process, new NullLogger());
                McProfile profile = new McProfile
                {
                    Id = "survival",
                    Name = "Survival",
                    Directory = root,
                    JavaPath = Path.Combine(root, "missing-javaw.exe")
                };

                service.Save(profile);

                Assert.Equal(profile, service.Load(profile.Id));
                Assert.False(service.LaunchProfile(profile, CancellationToken.None).GetAwaiter().GetResult());
                Assert.False(process.StartCalled);
                Assert.True(service.Delete(profile.Id));
                Assert.Null(service.Load(profile.Id));
            }

            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public async Task ModeService_LaunchActionStartsReferencedMinecraftProfile()
        {
            string root = CreateTempDirectory();
            try
            {
                string executable = Path.Combine(root, "javaw.exe");
                File.WriteAllText(executable, "placeholder");
                Hub7Config config = new Hub7Config();
                McProfile profile = new McProfile
                {
                    Id = "survival",
                    Name = "Survival",
                    Directory = root,
                    JavaPath = executable,
                    JvmArgs = "-Xmx2G",
                    JavaArgs = "-jar game.jar"
                };
                config.MinecraftProfiles.Add(profile);
                FakeProcessService process = new FakeProcessService();
                McProfileService profiles = new McProfileService(
                    config,
                    new ConfigService(Path.Combine(root, "config.json")),
                    process,
                    new NullLogger());
                ModeService modes = new ModeService(
                    config,
                    process,
                    new NullVpnProvider(new NullLogger()),
                    new NullMediaService(new NullLogger()),
                    new NullDndService(new NullLogger()),
                    new NullLogger(),
                    profiles);
                Mode mode = new Mode
                {
                    Id = "launch",
                    Name = "Launch",
                    Actions = new List<ModeAction>
                    {
                        new ModeAction { Type = ActionType.Launch, ProfileId = profile.Id }
                    }
                };

                ModeExecutionResult result = await modes.ExecuteAsync(mode, CancellationToken.None);

                Assert.True(result.Success);
                Assert.True(result.Actions[0].Success);
                Assert.True(process.StartCalled);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Fact]
        public void McBackupService_CreatesListsAndRestoresWorldFiles()
        {
            string root = CreateTempDirectory();
            try
            {
                string minecraft = Path.Combine(root, "minecraft");
                string saves = Path.Combine(minecraft, "saves", "World");
                Directory.CreateDirectory(saves);
                string worldFile = Path.Combine(saves, "level.dat");
                File.WriteAllText(worldFile, "before");
                McProfile profile = new McProfile { Id = "world", Directory = minecraft };
                McBackupService service = new McBackupService(Path.Combine(root, "backups"));

                string archive = service.CreateBackup(profile, 5);
                File.WriteAllText(worldFile, "after");
                service.RestoreBackup(profile, archive);

                Assert.Single(service.ListBackups(profile.Id));
                Assert.Equal("before", File.ReadAllText(worldFile));
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        [Theory]
        [InlineData("java.lang.OutOfMemoryError: Java heap space", "Недостаточно памяти Java.")]
        [InlineData("Missing mandatory dependencies: example", "Отсутствует обязательная зависимость мода.")]
        [InlineData("Mod loading failed", "Ошибка загрузки мода.")]
        public void McCrashParser_IdentifiesCommonFailures(string input, string expected)
        {
            CrashReport report = new McCrashParser().Parse(input);
            Assert.Equal(expected, report.Summary);
            Assert.NotEmpty(report.Suggestions);
        }

        [Fact]
        public async Task McGitSyncService_WhenGitExecutableIsMissing_ReturnsFailure()
        {
            string root = CreateTempDirectory();
            try
            {
                McGitSyncService service = new McGitSyncService(Path.Combine(root, "no-git.exe"));
                McGitSyncResult result = await service.StatusAsync(root, CancellationToken.None);
                Assert.False(result.Success);
                Assert.Contains("git.exe", result.Error, StringComparison.OrdinalIgnoreCase);
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        private static string CreateTempDirectory()
        {
            string path = Path.Combine(Path.GetTempPath(), "Hub7-Minecraft-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private sealed class FakeProcessService : IProcessService
        {
            public bool StartCalled { get; private set; }

            public ProcessInfo GetStatus(AppEntry app) { return new ProcessInfo(); }

            public bool Start(AppEntry app)
            {
                StartCalled = true;
                return true;
            }

            public bool Stop(AppEntry app) { return false; }

            public IReadOnlyList<ProcessInfo> GetAll(IEnumerable<AppEntry> apps)
            {
                return new List<ProcessInfo>();
            }
        }
    }
}
