using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Services;
using Hub7.UI.ViewModels;
using Xunit;

namespace Hub7.Tests
{
    public class MainViewModelTests
    {
        [Fact]
        public void ExecuteModeCommand_InvokesModeService()
        {
            FakeModeService modeService = new FakeModeService();
            FakeHotkeyService hotkeyService = new FakeHotkeyService();
            Hub7Config config = new Hub7Config();
            config.Modes.Add(new Mode
            {
                Id = "work",
                Name = "Work",
                Hotkey = "Ctrl+Alt+1"
            });
            string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "config.json");
            MainViewModel viewModel = new MainViewModel(
                config,
                new FakeProcessService(),
                new IconService(),
                modeService,
                hotkeyService,
                new ConfigService(path),
                new NullLogger());

            try
            {
                viewModel.ExecuteModeCommand.Execute(viewModel.Modes[0]);

                Assert.Equal(1, modeService.ExecuteCount);
                Assert.Equal("work", modeService.LastMode.Id);
                Assert.Equal(1, hotkeyService.RegisterCount);
            }
            finally
            {
                viewModel.Dispose();
            }
        }

        [Fact]
        public void ReloadModes_PreservesHotkeysRegisteredByOtherFeatures()
        {
            FakeModeService modeService = new FakeModeService();
            FakeHotkeyService hotkeyService = new FakeHotkeyService();
            Hub7Config config = new Hub7Config();
            config.Modes.Add(new Mode
            {
                Id = "work",
                Name = "Work",
                Hotkey = "Ctrl+Alt+1"
            });
            MainViewModel viewModel = new MainViewModel(
                config,
                new FakeProcessService(),
                new IconService(),
                modeService,
                hotkeyService,
                new ConfigService(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "config.json")),
                new NullLogger());

            try
            {
                hotkeyService.Register("global-search", "Ctrl+Space", delegate { });
                Hub7Config updatedConfig = new Hub7Config();
                updatedConfig.Modes.Add(new Mode
                {
                    Id = "play",
                    Name = "Play",
                    Hotkey = "Ctrl+Alt+2"
                });

                viewModel.ReloadModes(updatedConfig);

                Assert.Contains("global-search", hotkeyService.RegisteredIds);
                Assert.Contains("play", hotkeyService.RegisteredIds);
                Assert.DoesNotContain("work", hotkeyService.RegisteredIds);
            }
            finally
            {
                viewModel.Dispose();
            }
        }

        private sealed class FakeModeService : IModeService
        {
            public int ExecuteCount { get; private set; }

            public Mode LastMode { get; private set; }

            public Task<ModeExecutionResult> ExecuteAsync(Mode mode, CancellationToken cancellationToken)
            {
                ExecuteCount++;
                LastMode = mode;
                return Task.FromResult(new ModeExecutionResult { ModeId = mode.Id, Success = true });
            }

            public void UpdateConfig(Hub7Config config)
            {
            }
        }

        private sealed class FakeHotkeyService : IHotkeyService
        {
            private readonly HashSet<string> registeredIds =
                new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            public int RegisterCount { get; private set; }

            public IEnumerable<string> RegisteredIds
            {
                get { return registeredIds; }
            }

            public bool Register(string id, string gesture, Action callback)
            {
                RegisterCount++;
                registeredIds.Add(id);
                return true;
            }

            public void Unregister(string id)
            {
                registeredIds.Remove(id);
            }

            public void UnregisterAll()
            {
                registeredIds.Clear();
            }

            public void Dispose()
            {
            }
        }

        private sealed class FakeProcessService : IProcessService
        {
            public ProcessInfo GetStatus(AppEntry app)
            {
                return new ProcessInfo();
            }

            public bool Start(AppEntry app)
            {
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
    }
}
