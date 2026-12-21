using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;

namespace Hub7.Integrations.Vpn
{
    /// <summary>Управляет туннелями WireGuard for Windows через tunnel service.</summary>
    public sealed class WireGuardVpnProvider : IVpnProvider
    {
        private readonly SemaphoreSlim operationLock = new SemaphoreSlim(1, 1);
        private readonly ILogger logger;
        private readonly string scPath;
        private volatile IList<VpnConfig> configs;
        private volatile string wireGuardExePath;
        private VpnStatus status = new VpnStatus { State = VpnConnectionState.Disconnected };

        public WireGuardVpnProvider(
            IEnumerable<VpnConfig> configs,
            string wireGuardExePath,
            ILogger logger)
        {
            this.configs = (configs ?? Enumerable.Empty<VpnConfig>())
                .Where(config => config != null)
                .ToList();
            this.wireGuardExePath = Environment.ExpandEnvironmentVariables(wireGuardExePath ?? string.Empty);
            this.logger = logger ?? throw new ArgumentNullException("logger");
            scPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "sc.exe");

            if (Environment.OSVersion.Version.Major < 10)
            {
                this.logger.Warn(
                    "Текущий WireGuard for Windows официально рассчитан на Windows 10 и новее; " +
                    "совместимость установленной версии с этой ОС не гарантируется.");
            }
        }

        public void UpdateConfigs(IEnumerable<VpnConfig> updatedConfigs, string executablePath)
        {
            configs = (updatedConfigs ?? Enumerable.Empty<VpnConfig>())
                .Where(config => config != null)
                .ToList();
            if (!string.IsNullOrWhiteSpace(executablePath))
            {
                wireGuardExePath = Environment.ExpandEnvironmentVariables(executablePath);
            }
        }

        public async Task<bool> ConnectAsync(VpnConfig config, CancellationToken cancellationToken)
        {
            if (config == null)
            {
                return SetError("Конфигурация VPN не выбрана.");
            }

            await operationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                status = new VpnStatus
                {
                    State = VpnConnectionState.Connecting,
                    ConfigId = config.Id,
                    ConfigName = config.Name
                };
                cancellationToken.ThrowIfCancellationRequested();

                if (config.Type != VpnType.WireGuard)
                {
                    return SetError("Поддерживаются только конфигурации WireGuard.");
                }

                if (string.IsNullOrWhiteSpace(wireGuardExePath) || !File.Exists(wireGuardExePath))
                {
                    return SetError("Не найден wireguard.exe. Проверьте путь в настройках Hub7.");
                }

                if (string.IsNullOrWhiteSpace(config.FilePath) || !File.Exists(config.FilePath))
                {
                    return SetError("Не найден файл .conf выбранного VPN.");
                }

                string serviceName = GetServiceName(config);
                ServiceState current = await QueryServiceAsync(serviceName, cancellationToken).ConfigureAwait(false);
                if (current == ServiceState.Running)
                {
                    return SetConnected(config);
                }

                ProcessResult command;
                if (current == ServiceState.Stopped)
                {
                    command = await RunProcessAsync(
                        scPath,
                        "start " + QuoteArgument(serviceName),
                        true,
                        cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    command = await RunProcessAsync(
                        wireGuardExePath,
                        "/installtunnelservice " + QuoteArgument(config.FilePath),
                        true,
                        cancellationToken).ConfigureAwait(false);
                }

                cancellationToken.ThrowIfCancellationRequested();
                current = await QueryServiceAsync(serviceName, cancellationToken).ConfigureAwait(false);
                if (current == ServiceState.Running)
                {
                    return SetConnected(config);
                }

                return SetError(command.ExitCode != 0
                    ? "WireGuard не смог запустить tunnel service (код " + command.ExitCode +
                      "). Проверьте права администратора и совместимость версии."
                    : "Tunnel service WireGuard не перешёл в состояние RUNNING.");
            }
            catch (OperationCanceledException)
            {
                status = new VpnStatus { State = VpnConnectionState.Disconnected };
                throw;
            }
            catch (Exception ex)
            {
                return SetError("Не удалось подключить WireGuard: " + ex.Message);
            }
            finally
            {
                operationLock.Release();
            }
        }

        public async Task<bool> DisconnectAsync(CancellationToken cancellationToken)
        {
            await operationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                VpnConfig active = FindRunningConfig(cancellationToken);
                if (active == null)
                {
                    status = new VpnStatus { State = VpnConnectionState.Disconnected };
                    return true;
                }

                status = new VpnStatus
                {
                    State = VpnConnectionState.Connecting,
                    ConfigId = active.Id,
                    ConfigName = active.Name
                };
                ProcessResult result = await RunProcessAsync(
                    scPath,
                    "stop " + QuoteArgument(GetServiceName(active)),
                    true,
                    cancellationToken).ConfigureAwait(false);

                ServiceState current = await QueryServiceAsync(
                    GetServiceName(active),
                    cancellationToken).ConfigureAwait(false);
                if (current == ServiceState.Stopped || current == ServiceState.Missing)
                {
                    status = new VpnStatus { State = VpnConnectionState.Disconnected };
                    logger.Info("Остановлен tunnel service WireGuard \"" + active.Id + "\".");
                    return true;
                }

                return SetError("Не удалось остановить tunnel service WireGuard (код " +
                                result.ExitCode + "). Запуск требует прав администратора.");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                return SetError("Не удалось отключить WireGuard: " + ex.Message);
            }
            finally
            {
                operationLock.Release();
            }
        }

        public VpnStatus GetStatus()
        {
            try
            {
                VpnConfig active = FindRunningConfig(CancellationToken.None);
                if (active != null)
                {
                    if (status.ConfigId != null &&
                        string.Equals(status.ConfigId, active.Id, StringComparison.OrdinalIgnoreCase) &&
                        status.ConnectedSince.HasValue)
                    {
                        return CopyStatus(status);
                    }

                    status = new VpnStatus
                    {
                        State = VpnConnectionState.Connected,
                        ConfigId = active.Id,
                        ConfigName = active.Name,
                        ConnectedSince = DateTime.Now
                    };
                    return CopyStatus(status);
                }

                if (status.State != VpnConnectionState.Error &&
                    status.State != VpnConnectionState.Connecting)
                {
                    status = new VpnStatus { State = VpnConnectionState.Disconnected };
                }
            }
            catch (Exception ex)
            {
                logger.Warn("Не удалось запросить состояние WireGuard: " + ex.Message);
            }

            return CopyStatus(status);
        }

        public async Task<int?> PingAsync(string host, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(host))
            {
                return null;
            }

            using (Ping ping = new Ping())
            {
                Task<PingReply> pingTask = ping.SendPingAsync(host, 2500);
                Task completed = await Task.WhenAny(
                    pingTask,
                    Task.Delay(Timeout.Infinite, cancellationToken)).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                if (completed != pingTask)
                {
                    return null;
                }

                PingReply reply = await pingTask.ConfigureAwait(false);
                int? milliseconds = reply.Status == IPStatus.Success
                    ? (int?)reply.RoundtripTime
                    : null;
                if (status.State == VpnConnectionState.Connected)
                {
                    status.LastPingMs = milliseconds;
                }

                return milliseconds;
            }
        }

        public async Task<bool> SetStateAsync(
            string configId,
            bool enabled,
            CancellationToken cancellationToken)
        {
            if (!enabled)
            {
                return await DisconnectAsync(cancellationToken).ConfigureAwait(false);
            }

            VpnConfig config = configs.FirstOrDefault(candidate =>
                candidate != null && string.Equals(
                    candidate.Id,
                    configId,
                    StringComparison.OrdinalIgnoreCase));
            if (config == null && string.IsNullOrWhiteSpace(configId))
            {
                config = configs.FirstOrDefault(candidate =>
                    candidate != null && !string.IsNullOrWhiteSpace(candidate.FilePath));
            }

            return await ConnectAsync(config, cancellationToken).ConfigureAwait(false);
        }

        private bool SetConnected(VpnConfig config)
        {
            status = new VpnStatus
            {
                State = VpnConnectionState.Connected,
                ConfigId = config.Id,
                ConfigName = config.Name,
                ConnectedSince = DateTime.Now
            };
            logger.Info("Подключён tunnel service WireGuard \"" + config.Id + "\".");
            return true;
        }

        private bool SetError(string message)
        {
            status = new VpnStatus
            {
                State = VpnConnectionState.Error,
                ErrorMessage = message
            };
            logger.Error(message);
            return false;
        }

        private VpnConfig FindRunningConfig(CancellationToken cancellationToken)
        {
            foreach (VpnConfig config in configs)
            {
                if (config == null || string.IsNullOrWhiteSpace(config.FilePath))
                {
                    continue;
                }

                if (QueryServiceAsync(GetServiceName(config), cancellationToken)
                    .GetAwaiter().GetResult() == ServiceState.Running)
                {
                    return config;
                }
            }

            return null;
        }

        private async Task<ServiceState> QueryServiceAsync(
            string serviceName,
            CancellationToken cancellationToken)
        {
            ProcessResult result = await RunProcessAsync(
                scPath,
                "query " + QuoteArgument(serviceName),
                false,
                cancellationToken).ConfigureAwait(false);
            if (result.ExitCode != 0)
            {
                return ServiceState.Missing;
            }

            if (Regex.IsMatch(result.Output, @":\s*4\b", RegexOptions.IgnoreCase))
            {
                return ServiceState.Running;
            }

            return Regex.IsMatch(result.Output, @":\s*[1235678]\b", RegexOptions.IgnoreCase)
                ? ServiceState.Stopped
                : ServiceState.Missing;
        }

        private static string GetServiceName(VpnConfig config)
        {
            string tunnelName = string.IsNullOrWhiteSpace(config.FilePath)
                ? config.Id
                : Path.GetFileNameWithoutExtension(config.FilePath);
            if (string.IsNullOrWhiteSpace(tunnelName) ||
                tunnelName.Any(character =>
                    !((character >= 'a' && character <= 'z') ||
                      (character >= 'A' && character <= 'Z') ||
                      (character >= '0' && character <= '9') ||
                      character == '-' ||
                      character == '_')))
            {
                throw new InvalidOperationException("Некорректное имя tunnel service.");
            }

            return "WireGuardTunnel$" + tunnelName;
        }

        private static async Task<ProcessResult> RunProcessAsync(
            string fileName,
            string arguments,
            bool elevate,
            CancellationToken cancellationToken)
        {
            return await Task.Run(() =>
            {
                ProcessStartInfo startInfo = new ProcessStartInfo
                {
                    FileName = fileName,
                    Arguments = arguments,
                    UseShellExecute = elevate,
                    CreateNoWindow = true,
                    Verb = elevate ? "runas" : string.Empty,
                    RedirectStandardOutput = !elevate,
                    RedirectStandardError = !elevate
                };
                using (Process process = new Process { StartInfo = startInfo })
                {
                    process.Start();
                    Task<string> standardOutput = null;
                    Task<string> standardError = null;
                    if (!elevate)
                    {
                        standardOutput = process.StandardOutput.ReadToEndAsync();
                        standardError = process.StandardError.ReadToEndAsync();
                    }

                    try
                    {
                        while (!process.WaitForExit(100))
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        if (!process.HasExited)
                        {
                            process.Kill();
                        }

                        throw;
                    }

                    string output = standardOutput == null
                        ? string.Empty
                        : standardOutput.GetAwaiter().GetResult() + standardError.GetAwaiter().GetResult();
                    return new ProcessResult { ExitCode = process.ExitCode, Output = output };
                }
            }, cancellationToken).ConfigureAwait(false);
        }

        private static string QuoteArgument(string value)
        {
            StringBuilder result = new StringBuilder("\"");
            int backslashes = 0;
            foreach (char character in value)
            {
                if (character == '\\')
                {
                    backslashes++;
                }
                else
                {
                    if (character == '"')
                    {
                        result.Append('\\', backslashes * 2 + 1);
                        result.Append('"');
                    }
                    else
                    {
                        result.Append('\\', backslashes);
                        result.Append(character);
                    }

                    backslashes = 0;
                }
            }

            result.Append('\\', backslashes * 2);
            result.Append('"');
            return result.ToString();
        }

        private static VpnStatus CopyStatus(VpnStatus value)
        {
            return new VpnStatus
            {
                State = value.State,
                ConfigId = value.ConfigId,
                ConfigName = value.ConfigName,
                ConnectedSince = value.ConnectedSince,
                LastPingMs = value.LastPingMs,
                ErrorMessage = value.ErrorMessage
            };
        }

        private enum ServiceState
        {
            Missing,
            Stopped,
            Running
        }

        private sealed class ProcessResult
        {
            public int ExitCode { get; set; }
            public string Output { get; set; }
        }
    }
}
