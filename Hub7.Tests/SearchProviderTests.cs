using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Services;
using Hub7.Integrations.Everything;
using Xunit;

namespace Hub7.Tests
{
    public class SearchProviderTests
    {
        [Fact]
        public async Task AppsProvider_SearchesNameAndPathCaseInsensitively()
        {
            Hub7Config config = new Hub7Config();
            config.Apps.Add(new AppEntry
            {
                Id = "chrome",
                Name = "Google Chrome",
                Path = @"C:\Apps\Chrome.exe"
            });
            FakeProcessService process = new FakeProcessService();
            AppsProvider provider = new AppsProvider(config, process, new NullLogger());

            IReadOnlyList<SearchResultItem> byName =
                await provider.SearchAsync("gOoGlE", CancellationToken.None);
            IReadOnlyList<SearchResultItem> byPath =
                await provider.SearchAsync("CHROME.EXE", CancellationToken.None);
            IReadOnlyList<SearchResultItem> empty =
                await provider.SearchAsync("not-found", CancellationToken.None);

            Assert.Single(byName);
            Assert.Single(byPath);
            Assert.Empty(empty);
            byName[0].Action(byName[0]);
            Assert.Equal("chrome", process.LastStarted.Id);
        }

        [Fact]
        public async Task CommandsProvider_RecognizesVpnMcAndMusicCommands()
        {
            Hub7Config config = new Hub7Config();
            config.VpnConfigs.Add(new VpnConfig { Id = "vpn1", Name = "VPN" });
            config.MinecraftProfiles.Add(new McProfile { Id = "1.20.1", Name = "Minecraft" });
            config.Apps.Add(new AppEntry { Id = "1.20.1", Name = "Minecraft", Path = "minecraft.exe" });
            FakeVpnProvider vpn = new FakeVpnProvider();
            FakeMediaService media = new FakeMediaService();
            FakeProcessService process = new FakeProcessService();
            CommandsProvider provider = new CommandsProvider(
                config, vpn, media, process, new NullLogger());

            IReadOnlyList<SearchResultItem> vpnResult =
                await provider.SearchAsync("> vpn on", CancellationToken.None);
            IReadOnlyList<SearchResultItem> mcResult =
                await provider.SearchAsync("> mc 1.20.1", CancellationToken.None);
            IReadOnlyList<SearchResultItem> musicResult =
                await provider.SearchAsync("> music play", CancellationToken.None);

            Assert.Single(vpnResult);
            Assert.Single(mcResult);
            Assert.Single(musicResult);
            vpnResult[0].Action(vpnResult[0]);
            mcResult[0].Action(mcResult[0]);
            musicResult[0].Action(musicResult[0]);

            Assert.True(vpn.Enabled);
            Assert.Equal("vpn1", vpn.ConfigId);
            Assert.Equal("1.20.1", process.LastStarted.Id);
            Assert.Equal(1, media.PlayCount);
        }

        [Fact]
        public async Task CommandsProvider_UnknownCommandReturnsNoResults()
        {
            CommandsProvider provider = new CommandsProvider(
                new Hub7Config(),
                new FakeVpnProvider(),
                new FakeMediaService(),
                new FakeProcessService(),
                new NullLogger());

            IReadOnlyList<SearchResultItem> results =
                await provider.SearchAsync("> unknown do", CancellationToken.None);

            Assert.Empty(results);
        }

        [Fact]
        public async Task SnippetsProvider_SearchesTagTitleAndTextAndInsertsText()
        {
            Hub7Config config = new Hub7Config();
            config.Settings.SnippetTemplatesSeeded = true;
            config.Snippets.Add(new Snippet
            {
                Id = "git-status",
                Tag = "git",
                Title = "Repository status",
                Text = "git status --short"
            });
            FakeClipboardService clipboard = new FakeClipboardService();
            FakeTextInsertionService insertion = new FakeTextInsertionService();
            SnippetService snippetService = new SnippetService(
                config,
                new ConfigService(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "config.json")),
                clipboard,
                insertion,
                new NullLogger());
            SnippetsProvider provider = new SnippetsProvider(snippetService);

            IReadOnlyList<SearchResultItem> byTag =
                await provider.SearchAsync("GIT", CancellationToken.None);
            IReadOnlyList<SearchResultItem> byTitle =
                await provider.SearchAsync("repository", CancellationToken.None);
            IReadOnlyList<SearchResultItem> byText =
                await provider.SearchAsync("--short", CancellationToken.None);

            Assert.Single(byTag);
            Assert.Single(byTitle);
            Assert.Single(byText);
            byText[0].Action(byText[0]);
            Assert.Equal("git status --short", clipboard.Text);
            Assert.Equal(1, insertion.PasteCount);
        }

        [Fact]
        public async Task ClipboardProvider_SearchesHistoryAndCopiesSelectedText()
        {
            string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            try
            {
                ClipboardHistoryService history = new ClipboardHistoryService(
                    Path.Combine(directory, "clipboard.json"),
                    10,
                    new NullLogger());
                history.Add("clipboard search example");
                FakeClipboardService clipboard = new FakeClipboardService();
                ClipboardProvider provider = new ClipboardProvider(history, clipboard);

                IReadOnlyList<SearchResultItem> results =
                    await provider.SearchAsync("search example", CancellationToken.None);

                Assert.Single(results);
                results[0].Action(results[0]);
                Assert.Equal("clipboard search example", clipboard.Text);
            }
            finally
            {
                if (Directory.Exists(directory))
                {
                    Directory.Delete(directory, true);
                }
            }
        }

        [Fact]
        public async Task FilesProvider_WhenEverythingIsUnavailable_ReturnsEmpty()
        {
            Hub7Settings settings = new Hub7Settings
            {
                EverythingDllPath = Path.Combine(Path.GetTempPath(), "missing-Everything64.dll"),
                EverythingCliPath = Path.Combine(Path.GetTempPath(), "missing-es.exe")
            };
            FilesProvider provider = new FilesProvider(settings, new NullLogger());

            IReadOnlyList<SearchResultItem> results =
                await provider.SearchAsync("document", CancellationToken.None);

            Assert.Empty(results);
        }

        private sealed class FakeProcessService : IProcessService
        {
            public AppEntry LastStarted { get; private set; }

            public ProcessInfo GetStatus(AppEntry app)
            {
                return new ProcessInfo();
            }

            public bool Start(AppEntry app)
            {
                LastStarted = app;
                return true;
            }

            public bool Stop(AppEntry app)
            {
                return true;
            }

            public IReadOnlyList<ProcessInfo> GetAll(IEnumerable<AppEntry> apps)
            {
                return new List<ProcessInfo>();
            }
        }

        private sealed class FakeVpnProvider : IVpnProvider
        {
            public bool Enabled { get; private set; }

            public string ConfigId { get; private set; }

            public Task<bool> SetStateAsync(string configId, bool enabled, CancellationToken cancellationToken)
            {
                ConfigId = configId;
                Enabled = enabled;
                return Task.FromResult(true);
            }

            public Task<bool> ConnectAsync(VpnConfig config, CancellationToken cancellationToken)
            {
                return SetStateAsync(config == null ? null : config.Id, true, cancellationToken);
            }

            public Task<bool> DisconnectAsync(CancellationToken cancellationToken)
            {
                return SetStateAsync(ConfigId, false, cancellationToken);
            }

            public VpnStatus GetStatus()
            {
                return new VpnStatus
                {
                    State = Enabled ? VpnConnectionState.Connected : VpnConnectionState.Disconnected,
                    ConfigId = ConfigId
                };
            }

            public Task<int?> PingAsync(string host, CancellationToken cancellationToken)
            {
                return Task.FromResult<int?>(null);
            }
        }

        private sealed class FakeMediaService : IMediaService
        {
            public int PlayCount { get; private set; }

            public bool IsAuthorized
            {
                get { return true; }
            }

            public Task<bool> PlayAsync(CancellationToken cancellationToken)
            {
                PlayCount++;
                return Task.FromResult(true);
            }

            public Task<bool> PauseAsync(CancellationToken cancellationToken)
            {
                return Task.FromResult(true);
            }

            public Task<bool> NextAsync(CancellationToken cancellationToken)
            {
                return Task.FromResult(true);
            }

            public Task<bool> PrevAsync(CancellationToken cancellationToken)
            {
                return Task.FromResult(true);
            }

            public Task<bool> PlayPlaylistAsync(string playlistUrlOrId, CancellationToken cancellationToken)
            {
                return Task.FromResult(true);
            }

            public Task<MediaState> GetStateAsync(CancellationToken cancellationToken)
            {
                return Task.FromResult(new MediaState());
            }

            public Task<bool> PlayAsync(string playlist, CancellationToken cancellationToken)
            {
                PlayCount++;
                return Task.FromResult(true);
            }

            public Task<bool> ExecuteCommandAsync(string command, CancellationToken cancellationToken)
            {
                return Task.FromResult(true);
            }
        }

        private sealed class FakeClipboardService : IClipboardService
        {
            public string Text { get; private set; }

            public void SetText(string text)
            {
                Text = text;
            }

            public string GetText()
            {
                return Text;
            }
        }

        private sealed class FakeTextInsertionService : ITextInsertionService
        {
            public int PasteCount { get; private set; }

            public void CaptureTargetWindow()
            {
            }

            public void PasteToCapturedWindow()
            {
                PasteCount++;
            }
        }
    }
}
