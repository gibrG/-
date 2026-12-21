using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Services;
using Hub7.Integrations.Vpn;
using Xunit;

namespace Hub7.Tests
{
    public class VpnTests : IDisposable
    {
        private const string ValidConfig =
            "[Interface]\n" +
            "PrivateKey = TEST_PRIVATE_KEY_DO_NOT_USE\n" +
            "Address = 10.77.0.2/32\n" +
            "DNS = 1.1.1.1\n" +
            "\n" +
            "[Peer]\n" +
            "PublicKey = TEST_PUBLIC_KEY_DO_NOT_USE\n" +
            "AllowedIPs = 0.0.0.0/0\n" +
            "Endpoint = 192.0.2.1:51820\n" +
            "PersistentKeepalive = 25\n";

        private readonly string tempDirectory;
        private readonly string configPath;

        public VpnTests()
        {
            tempDirectory = Path.Combine(Path.GetTempPath(), "Hub7.VpnTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDirectory);
            configPath = Path.Combine(tempDirectory, "config.json");
        }

        [Fact]
        public void ImportFromText_StoresPrivateKeyOnlyInConfAndExtractsPublicMetadata()
        {
            ConfigService configService = new ConfigService(configPath);
            VpnConfigStore store = new VpnConfigStore(
                configService,
                Path.Combine(tempDirectory, "vpn"),
                new TestLogger());

            VpnConfig imported = store.ImportFromText("Test tunnel", ValidConfig);
            string json = File.ReadAllText(configPath);

            Assert.Equal("Test tunnel", imported.Name);
            Assert.Equal("10.77.0.2/32", imported.InterfaceAddress);
            Assert.Equal("1.1.1.1", imported.Dns);
            Assert.Equal("192.0.2.1:51820", imported.Endpoint);
            Assert.Equal("TEST_PUBLIC_KEY_DO_NOT_USE", imported.PublicKey);
            Assert.Equal(25, imported.PersistentKeepalive);
            Assert.Contains("TEST_PRIVATE_KEY_DO_NOT_USE", File.ReadAllText(imported.FilePath));
            Assert.DoesNotContain("TEST_PRIVATE_KEY_DO_NOT_USE", json);
        }

        [Fact]
        public void ImportFromText_WhenRequiredFieldsAreMissing_DoesNotSave()
        {
            ConfigService configService = new ConfigService(configPath);
            VpnConfigStore store = new VpnConfigStore(
                configService,
                Path.Combine(tempDirectory, "vpn"),
                new TestLogger());

            Assert.Throws<InvalidDataException>(() =>
                store.ImportFromText("Bad tunnel", "[Interface]\nAddress = 10.0.0.2/32"));
            Assert.False(File.Exists(configPath));
        }

        [Fact]
        public void Delete_RemovesMetadataAndConfigFile()
        {
            ConfigService configService = new ConfigService(configPath);
            VpnConfigStore store = new VpnConfigStore(
                configService,
                Path.Combine(tempDirectory, "vpn"),
                new TestLogger());
            VpnConfig imported = store.ImportFromText("Test tunnel", ValidConfig);

            store.Delete(imported.Id);

            Assert.False(File.Exists(imported.FilePath));
            Assert.DoesNotContain(store.List(), item => item.Id == imported.Id);
        }

        [Fact]
        public async Task WireGuardProvider_WhenExecutableIsMissing_ReturnsErrorWithoutThrowing()
        {
            TestLogger logger = new TestLogger();
            WireGuardVpnProvider provider = new WireGuardVpnProvider(
                new List<VpnConfig>(),
                Path.Combine(tempDirectory, "missing-wireguard.exe"),
                logger);

            bool connected = await provider.ConnectAsync(
                new VpnConfig { Id = "missing", Name = "Missing", Type = VpnType.WireGuard },
                CancellationToken.None);

            Assert.False(connected);
            Assert.Equal(VpnConnectionState.Error, provider.GetStatus().State);
            Assert.True(logger.ErrorCount > 0);
        }

        [Fact]
        public void IconService_WhenApplicationFileIsMissing_ReturnsFallbackAndWarnsOnce()
        {
            TestLogger logger = new TestLogger();
            IconService service = new IconService(logger);
            AppEntry app = new AppEntry
            {
                Id = "missing-app",
                Name = "Missing",
                Path = Path.Combine(tempDirectory, "missing.exe")
            };

            Assert.NotNull(service.GetIcon(app));
            Assert.NotNull(service.GetIcon(app));
            Assert.Equal(1, logger.WarningCount);
        }

        [Fact]
        public async Task VpnRuleService_UsesConfiguredAppRuleAndReturnsProviderFailure()
        {
            Hub7Config config = new Hub7Config();
            config.VpnConfigs.Add(new VpnConfig
            {
                Id = "vpn-test",
                Name = "Test",
                Type = VpnType.WireGuard
            });
            config.VpnRules.Add(new VpnRule
            {
                AppId = "vesktop",
                VpnConfigId = "vpn-test",
                Enabled = true
            });
            FakeVpnProvider provider = new FakeVpnProvider { ConnectResult = false };
            VpnRuleService service = new VpnRuleService(config, provider, new TestLogger());

            bool applied = await service.ApplyForAppStartAsync(
                new AppEntry { Id = "vesktop", Name = "Vesktop" },
                CancellationToken.None);

            Assert.False(applied);
            Assert.Equal("vpn-test", provider.ConnectedConfigId);
            Assert.Equal(1, provider.ConnectCount);
        }

        public void Dispose()
        {
            if (Directory.Exists(tempDirectory))
            {
                Directory.Delete(tempDirectory, true);
            }
        }

        private sealed class FakeVpnProvider : IVpnProvider
        {
            public bool ConnectResult { get; set; }
            public int ConnectCount { get; private set; }
            public string ConnectedConfigId { get; private set; }

            public Task<bool> ConnectAsync(VpnConfig config, CancellationToken cancellationToken)
            {
                ConnectCount++;
                ConnectedConfigId = config.Id;
                return Task.FromResult(ConnectResult);
            }

            public Task<bool> DisconnectAsync(CancellationToken cancellationToken)
            {
                return Task.FromResult(true);
            }

            public VpnStatus GetStatus()
            {
                return new VpnStatus
                {
                    State = ConnectResult ? VpnConnectionState.Connected : VpnConnectionState.Error,
                    ErrorMessage = "Test failure"
                };
            }

            public Task<int?> PingAsync(string host, CancellationToken cancellationToken)
            {
                return Task.FromResult<int?>(null);
            }

            public Task<bool> SetStateAsync(string configId, bool enabled, CancellationToken cancellationToken)
            {
                return Task.FromResult(false);
            }
        }

        private sealed class TestLogger : ILogger
        {
            public int ErrorCount { get; private set; }
            public int WarningCount { get; private set; }

            public void Info(string message)
            {
            }

            public void Warn(string message)
            {
                WarningCount++;
            }

            public void Error(string message)
            {
                ErrorCount++;
            }
        }
    }
}
