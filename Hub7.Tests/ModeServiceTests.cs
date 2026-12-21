using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Services;
using Xunit;

namespace Hub7.Tests
{
    public class ModeServiceTests
    {
        [Fact]
        public async Task ExecuteAsync_ExecutesActionsInOrderAndReportsEach()
        {
            List<string> calls = new List<string>();
            FakeProcessService process = new FakeProcessService(calls);
            FakeVpnProvider vpn = new FakeVpnProvider(calls);
            FakeMediaService media = new FakeMediaService(calls);
            ModeService service = CreateService(process, vpn, media, new FakeDndService(calls));
            Mode mode = new Mode
            {
                Id = "work",
                Name = "Work",
                Actions = new List<ModeAction>
                {
                    new ModeAction { Type = ActionType.Launch, Target = "app-id" },
                    new ModeAction { Type = ActionType.Vpn, VpnConfigId = "vpn-id", VpnState = true },
                    new ModeAction { Type = ActionType.Music, Playlist = "Focus" }
                }
            };

            ModeExecutionResult result = await service.ExecuteAsync(mode, CancellationToken.None);

            Assert.True(result.Success);
            Assert.Equal("work", result.ModeId);
            Assert.Equal(3, result.Actions.Count);
            Assert.All(result.Actions, report => Assert.True(report.Success));
            Assert.Equal(new[] { "launch", "vpn", "music" }, calls);
            Assert.Equal("vpn-id", vpn.ConfigId);
            Assert.Equal("Focus", media.Playlist);
        }

        [Fact]
        public async Task ExecuteAsync_WhenCancelled_BeforeFirstAction_ReportsCancellation()
        {
            List<string> calls = new List<string>();
            ModeService service = CreateService(
                new FakeProcessService(calls),
                new FakeVpnProvider(calls),
                new FakeMediaService(calls),
                new FakeDndService(calls));
            CancellationTokenSource cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            Mode mode = new Mode
            {
                Id = "cancel",
                Name = "Cancel",
                Actions = new List<ModeAction>
                {
                    new ModeAction { Type = ActionType.Launch, Target = "app-id" },
                    new ModeAction { Type = ActionType.Vpn }
                }
            };

            ModeExecutionResult result = await service.ExecuteAsync(mode, cancellation.Token);

            Assert.False(result.Success);
            Assert.Equal(2, result.Actions.Count);
            Assert.False(result.Actions[0].Success);
            Assert.Contains("отменено", result.Actions[0].Message, StringComparison.OrdinalIgnoreCase);
            Assert.False(result.Actions[1].Success);
            Assert.Empty(calls);
        }

        [Fact]
        public async Task ExecuteAsync_WhenActionFails_ReportsFailureAndContinues()
        {
            List<string> calls = new List<string>();
            FakeProcessService process = new FakeProcessService(calls) { StartResult = false };
            ModeService service = CreateService(
                process,
                new FakeVpnProvider(calls),
                new FakeMediaService(calls),
                new FakeDndService(calls));
            Mode mode = new Mode
            {
                Id = "partial",
                Name = "Partial",
                Actions = new List<ModeAction>
                {
                    new ModeAction { Type = ActionType.Launch, Target = "app-id" },
                    new ModeAction { Type = ActionType.Vpn }
                }
            };

            ModeExecutionResult result = await service.ExecuteAsync(mode, CancellationToken.None);

            Assert.False(result.Success);
            Assert.Equal(2, result.Actions.Count);
            Assert.False(result.Actions[0].Success);
            Assert.True(result.Actions[1].Success);
            Assert.Equal(new[] { "launch", "vpn" }, calls);
        }

        [Fact]
        public async Task ExecuteAsync_VpnOffUsesDisconnectAndReportsProviderFailure()
        {
            List<string> calls = new List<string>();
            FakeVpnProvider vpn = new FakeVpnProvider(calls) { DisconnectResult = false };
            ModeService service = CreateService(
                new FakeProcessService(calls),
                vpn,
                new FakeMediaService(calls),
                new FakeDndService(calls));
            Mode mode = new Mode
            {
                Id = "vpn-off",
                Name = "VPN off",
                Actions = new List<ModeAction>
                {
                    new ModeAction { Type = ActionType.Vpn, VpnState = false }
                }
            };

            ModeExecutionResult result = await service.ExecuteAsync(mode, CancellationToken.None);

            Assert.False(result.Success);
            Assert.False(result.Actions[0].Success);
            Assert.Contains("VPN", result.Actions[0].Message);
            Assert.Equal(new[] { "vpn-off" }, calls);
        }

        [Fact]
        public async Task ExecuteAsync_MusicActionsDispatchPlayPauseNextPreviousAndPlaylist()
        {
            List<string> calls = new List<string>();
            FakeMediaService media = new FakeMediaService(calls);
            ModeService service = CreateService(
                new FakeProcessService(calls),
                new FakeVpnProvider(calls),
                media,
                new FakeDndService(calls));
            Mode mode = new Mode
            {
                Id = "music",
                Name = "Music",
                Actions = new List<ModeAction>
                {
                    new ModeAction { Type = ActionType.Music, Target = "play" },
                    new ModeAction { Type = ActionType.Music, Target = "pause" },
                    new ModeAction { Type = ActionType.Music, Target = "next" },
                    new ModeAction { Type = ActionType.Music, Target = "prev" },
                    new ModeAction { Type = ActionType.Music, Target = "playlist", Playlist = "42" }
                }
            };

            ModeExecutionResult result = await service.ExecuteAsync(mode, CancellationToken.None);

            Assert.True(result.Success);
            Assert.Equal(
                new[] { "music-play", "music-pause", "music-next", "music-prev", "music" },
                calls);
            Assert.Equal("42", media.Playlist);
        }

        [Fact]
        public async Task ExecuteAsync_MusicFailureIsReported()
        {
            List<string> calls = new List<string>();
            FakeMediaService media = new FakeMediaService(calls) { Result = false };
            ModeService service = CreateService(
                new FakeProcessService(calls),
                new FakeVpnProvider(calls),
                media,
                new FakeDndService(calls));
            Mode mode = new Mode
            {
                Id = "music-failure",
                Name = "Music failure",
                Actions = new List<ModeAction>
                {
                    new ModeAction { Type = ActionType.Music, Target = "next" }
                }
            };

            ModeExecutionResult result = await service.ExecuteAsync(mode, CancellationToken.None);

            Assert.False(result.Success);
            Assert.False(result.Actions[0].Success);
            Assert.Contains("Test media error", result.Actions[0].Message);
        }

        private static ModeService CreateService(
            IProcessService process,
            IVpnProvider vpn,
            IMediaService media,
            IDndService dnd)
        {
            Hub7Config config = new Hub7Config();
            config.VpnConfigs.Add(new VpnConfig { Id = "vpn-id", Name = "Test VPN" });
            return new ModeService(config, process, vpn, media, dnd, new NullLogger());
        }

        private sealed class FakeProcessService : IProcessService
        {
            private readonly IList<string> calls;

            public FakeProcessService(IList<string> calls)
            {
                this.calls = calls;
                StartResult = true;
            }

            public bool StartResult { get; set; }

            public ProcessInfo GetStatus(AppEntry app)
            {
                return new ProcessInfo();
            }

            public bool Start(AppEntry app)
            {
                calls.Add("launch");
                return StartResult;
            }

            public bool Stop(AppEntry app)
            {
                calls.Add("close");
                return true;
            }

            public IReadOnlyList<ProcessInfo> GetAll(IEnumerable<AppEntry> apps)
            {
                return new List<ProcessInfo>();
            }
        }

        private sealed class FakeVpnProvider : IVpnProvider
        {
            private readonly IList<string> calls;

            public FakeVpnProvider(IList<string> calls)
            {
                this.calls = calls;
                ConnectResult = true;
                DisconnectResult = true;
            }

            public string ConfigId { get; private set; }
            public bool ConnectResult { get; set; }
            public bool DisconnectResult { get; set; }

            public Task<bool> ConnectAsync(VpnConfig config, CancellationToken cancellationToken)
            {
                calls.Add("vpn");
                ConfigId = config == null ? null : config.Id;
                return Task.FromResult(ConnectResult);
            }

            public Task<bool> DisconnectAsync(CancellationToken cancellationToken)
            {
                calls.Add("vpn-off");
                ConfigId = null;
                return Task.FromResult(DisconnectResult);
            }

            public VpnStatus GetStatus()
            {
                return new VpnStatus
                {
                    State = VpnConnectionState.Error,
                    ErrorMessage = "Test VPN error"
                };
            }

            public Task<int?> PingAsync(string host, CancellationToken cancellationToken)
            {
                return Task.FromResult<int?>(null);
            }

            public Task<bool> SetStateAsync(string configId, bool enabled, CancellationToken cancellationToken)
            {
                calls.Add("vpn");
                ConfigId = configId;
                return Task.FromResult(true);
            }
        }

        private sealed class FakeMediaService : IMediaService
        {
            private readonly IList<string> calls;

            public FakeMediaService(IList<string> calls)
            {
                this.calls = calls;
            }

            public string Playlist { get; private set; }

            public bool Result { get; set; } = true;

            public bool IsAuthorized
            {
                get { return true; }
            }

            public Task<bool> PlayAsync(CancellationToken cancellationToken)
            {
                calls.Add("music-play");
                return Task.FromResult(Result);
            }

            public Task<bool> PauseAsync(CancellationToken cancellationToken)
            {
                calls.Add("music-pause");
                return Task.FromResult(Result);
            }

            public Task<bool> NextAsync(CancellationToken cancellationToken)
            {
                calls.Add("music-next");
                return Task.FromResult(Result);
            }

            public Task<bool> PrevAsync(CancellationToken cancellationToken)
            {
                calls.Add("music-prev");
                return Task.FromResult(Result);
            }

            public Task<bool> PlayPlaylistAsync(string playlistUrlOrId, CancellationToken cancellationToken)
            {
                calls.Add("music");
                Playlist = playlistUrlOrId;
                return Task.FromResult(Result);
            }

            public Task<MediaState> GetStateAsync(CancellationToken cancellationToken)
            {
                return Task.FromResult(new MediaState { StatusMessage = "Test media error" });
            }

            public Task<bool> PlayAsync(string playlist, CancellationToken cancellationToken)
            {
                calls.Add("music");
                Playlist = playlist;
                return Task.FromResult(Result);
            }

            public Task<bool> ExecuteCommandAsync(string command, CancellationToken cancellationToken)
            {
                calls.Add("music-" + command);
                return Task.FromResult(Result);
            }
        }

        private sealed class FakeDndService : IDndService
        {
            private readonly IList<string> calls;

            public FakeDndService(IList<string> calls)
            {
                this.calls = calls;
            }

            public Task<bool> SetEnabledAsync(bool enabled, CancellationToken cancellationToken)
            {
                calls.Add("dnd");
                return Task.FromResult(true);
            }
        }
    }
}
