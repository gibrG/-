using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Plugins;
using Hub7.Core.Services;
using Xunit;

namespace Hub7.Tests
{
    public class PluginTests
    {
        [Fact]
        public async Task PluginManager_LoadsContributionsAndModeServiceExecutesPluginAction()
        {
            string directory = CreateTempDirectory();
            TestPlugin.Reset();
            try
            {
                string assemblyPath = Path.Combine(directory, "Hub7.Tests.dll");
                File.Copy(typeof(TestPlugin).Assembly.Location, assemblyPath);
                PluginManager manager = CreateManager(directory);
                manager.Reload();

                PluginInfo plugin = Assert.Single(manager.Plugins);
                Assert.Equal("Загружен", plugin.Status);
                Assert.Equal(2, plugin.Actions.Count);
                Assert.Single(manager.SearchProviders);
                Assert.Single(manager.TrayItems);

                SearchService search = new SearchService(new ISearchProvider[0], new NullLogger());
                search.SetPluginProviders(manager.SearchProviders);
                IReadOnlyList<SearchResultItem> results =
                    await search.SearchImmediateAsync("plugin:test", CancellationToken.None);
                Assert.Single(results);
                Assert.Equal("plugin:test", results[0].Id);

                Hub7Config config = new Hub7Config();
                ModeService modes = new ModeService(
                    config,
                    new FakeProcessService(),
                    new NullVpnProvider(new NullLogger()),
                    new NullMediaService(new NullLogger()),
                    new NullDndService(new NullLogger()),
                    new NullLogger(),
                    pluginManager: manager);
                ModeExecutionResult result = await modes.ExecuteAsync(new Mode
                {
                    Id = "plugin-mode",
                    Name = "Plugin mode",
                    Actions = new List<ModeAction>
                    {
                        new ModeAction
                        {
                            Type = ActionType.Plugin,
                            Target = "Hub7.Tests:TestPlugin/registered-action"
                        }
                    }
                }, CancellationToken.None);

                Assert.True(result.Success);
                Assert.Equal(1, TestPlugin.ExecutionCount);
                manager.TrayItems[0].OnClick();
                Assert.True(TestPlugin.TrayInvoked);

                manager.Dispose();
                Assert.Equal(1, TestPlugin.DisposeCount);
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        [Fact]
        public void PluginManager_LogsInvalidDllAndContinues()
        {
            string directory = CreateTempDirectory();
            try
            {
                File.WriteAllText(Path.Combine(directory, "broken.dll"), "not a managed assembly");
                PluginManager manager = CreateManager(directory);

                manager.Reload();

                PluginInfo failed = Assert.Single(manager.Plugins);
                Assert.StartsWith("Ошибка:", failed.Status, StringComparison.Ordinal);
                manager.Dispose();
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        private static PluginManager CreateManager(string directory)
        {
            ILogger logger = new NullLogger();
            return new PluginManager(
                new Hub7Config(),
                new FakeProcessService(),
                new NullMediaService(logger),
                new NullVpnProvider(logger),
                new FakeClipboardService(),
                logger,
                directory);
        }

        private static string CreateTempDirectory()
        {
            string path = Path.Combine(Path.GetTempPath(), "Hub7.PluginTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(path);
            return path;
        }

        private sealed class FakeProcessService : IProcessService
        {
            public ProcessInfo GetStatus(AppEntry app) { return new ProcessInfo(); }
            public bool Start(AppEntry app) { return false; }
            public bool Stop(AppEntry app) { return false; }
            public IReadOnlyList<ProcessInfo> GetAll(IEnumerable<AppEntry> apps) { return new ProcessInfo[0]; }
        }

        private sealed class FakeClipboardService : IClipboardService
        {
            private string text;
            public void SetText(string value) { text = value; }
            public string GetText() { return text; }
        }

        public sealed class TestPlugin : IHub7Plugin
        {
            private IPluginHost host;

            public static int ExecutionCount { get; private set; }
            public static int DisposeCount { get; private set; }
            public static bool TrayInvoked { get; private set; }

            public string Name { get { return "TestPlugin"; } }
            public string Version { get { return "1"; } }
            public string Description { get { return "Test plugin"; } }

            public static void Reset()
            {
                ExecutionCount = 0;
                DisposeCount = 0;
                TrayInvoked = false;
            }

            public void Initialize(IPluginHost pluginHost)
            {
                host = pluginHost;
                host.RegisterModeAction(new PluginAction
                {
                    Id = "registered-action",
                    Type = "test",
                    Name = "Registered action",
                    ExecuteAsync = cancellationToken =>
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        ExecutionCount++;
                        return Task.FromResult(true);
                    }
                });
                host.RegisterSearchProvider(new TestSearchProvider());
                host.RegisterTrayItem("Test item", () => TrayInvoked = true);
            }

            public IReadOnlyList<PluginAction> GetActions()
            {
                return new[]
                {
                    new PluginAction
                    {
                        Id = "declared-action",
                        Name = "Declared action",
                        ExecuteAsync = cancellationToken => Task.FromResult(true)
                    }
                };
            }

            public void Dispose()
            {
                DisposeCount++;
                host = null;
            }
        }

        private sealed class TestSearchProvider : ISearchProvider
        {
            public string Name { get { return "Test search"; } }

            public Task<IReadOnlyList<SearchResultItem>> SearchAsync(
                string query,
                CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                IReadOnlyList<SearchResultItem> result =
                    string.Equals(query, "plugin:test", StringComparison.Ordinal)
                        ? new[]
                        {
                            new SearchResultItem
                            {
                                Id = "plugin:test",
                                Title = "Plugin test",
                                Kind = SearchResultKind.Command
                            }
                        }
                        : new SearchResultItem[0];
                return Task.FromResult(result);
            }
        }
    }
}
