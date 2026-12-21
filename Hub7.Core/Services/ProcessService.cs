using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Interop;
using Hub7.Core.Models;

namespace Hub7.Core.Services
{
    /// <summary>Сервис запуска, остановки и контроля приложений.</summary>
    public sealed class ProcessService : IProcessService
    {
        private readonly ILogger logger;
        private readonly VpnRuleService vpnRuleService;

        /// <summary>Создаёт сервис с заглушкой логирования.</summary>
        public ProcessService()
            : this(new NullLogger())
        {
        }

        /// <summary>Создаёт сервис с указанным логгером.</summary>
        public ProcessService(ILogger logger)
            : this(logger, null)
        {
        }

        public ProcessService(ILogger logger, VpnRuleService vpnRuleService)
        {
            this.logger = logger ?? new NullLogger();
            this.vpnRuleService = vpnRuleService;
        }

        /// <summary>Возвращает текущее состояние приложения.</summary>
        public ProcessInfo GetStatus(AppEntry app)
        {
            ProcessInfo info = new ProcessInfo
            {
                IsRunning = false,
                Pid = 0,
                StartTime = null,
                Uptime = TimeSpan.Zero,
                MainWindowTitle = string.Empty,
                HasVisibleWindow = false
            };

            if (app == null)
            {
                return info;
            }

            string processName = GetProcessName(app);
            if (string.IsNullOrWhiteSpace(processName))
            {
                return info;
            }

            try
            {
                Process[] processes = Process.GetProcessesByName(processName);
                try
                {
                    for (int i = 0; i < processes.Length; i++)
                    {
                        Process process = processes[i];
                        try
                        {
                            info.Pid = process.Id;
                            info.IsRunning = true;
                        }
                        catch (Win32Exception)
                        {
                            continue;
                        }
                        catch (InvalidOperationException)
                        {
                            continue;
                        }

                        try
                        {
                            DateTime startTime = process.StartTime;
                            info.StartTime = startTime;
                            info.Uptime = DateTime.Now - startTime;
                        }
                        catch (Win32Exception)
                        {
                        }
                        catch (InvalidOperationException)
                        {
                        }

                        break;
                    }
                }
                finally
                {
                    for (int i = 0; i < processes.Length; i++)
                    {
                        processes[i].Dispose();
                    }
                }
            }
            catch (Exception ex)
            {
                logger.Warn("Не удалось получить статус \"" + app.Name + "\": " + ex.Message);
            }

            if (info.IsRunning)
            {
                FillVisibleWindowInfo(info);
            }

            return info;
        }

        /// <summary>Запускает приложение, если оно ещё не запущено.</summary>
        public bool Start(AppEntry app)
        {
            if (app == null || string.IsNullOrWhiteSpace(app.Path))
            {
                logger.Warn("Запуск приложения отменён: путь не задан.");
                return false;
            }

            if (GetStatus(app).IsRunning)
            {
                return false;
            }

            try
            {
                string expandedPath = Environment.ExpandEnvironmentVariables(app.Path);
                ProcessStartInfo startInfo = new ProcessStartInfo(expandedPath)
                {
                    Arguments = app.Args ?? string.Empty,
                    UseShellExecute = true
                };

                string directory = string.IsNullOrWhiteSpace(app.WorkingDirectory)
                    ? Path.GetDirectoryName(expandedPath)
                    : Environment.ExpandEnvironmentVariables(app.WorkingDirectory);
                if (!string.IsNullOrEmpty(directory))
                {
                    startInfo.WorkingDirectory = directory;
                }

                using (Process started = Process.Start(startInfo))
                {
                    if (started == null)
                    {
                        logger.Warn("Process.Start не создал процесс для \"" + app.Name + "\".");
                        return false;
                    }
                }

                logger.Info("Запущено приложение \"" + app.Name + "\".");
                if (vpnRuleService != null)
                {
                    Task.Run(() => ApplyVpnRuleAsync(app));
                }

                return true;
            }
            catch (Exception ex)
            {
                logger.Error("Не удалось запустить \"" + app.Name + "\": " + ex.Message);
                return false;
            }
        }

        /// <summary>Останавливает запущенное приложение.</summary>
        public bool Stop(AppEntry app)
        {
            if (app == null)
            {
                return false;
            }

            string processName = GetProcessName(app);
            if (string.IsNullOrWhiteSpace(processName))
            {
                return false;
            }

            Process[] processes;
            try
            {
                processes = Process.GetProcessesByName(processName);
            }
            catch (Exception ex)
            {
                logger.Error("Не удалось найти процесс приложения \"" + app.Name + "\": " + ex.Message);
                return false;
            }

            if (processes.Length == 0)
            {
                return false;
            }

            bool stopped = false;
            foreach (Process process in processes)
            {
                try
                {
                    if (process.CloseMainWindow())
                    {
                        process.WaitForExit(3000);
                        if (!process.HasExited)
                        {
                            process.Kill();
                            process.WaitForExit(3000);
                        }

                        stopped = true;
                    }
                    else
                    {
                        process.Kill();
                        process.WaitForExit(3000);
                        stopped = true;
                    }
                }
                catch (Exception ex)
                {
                    logger.Error("Не удалось остановить \"" + app.Name + "\": " + ex.Message);
                }
                finally
                {
                    process.Dispose();
                }
            }

            return stopped;
        }

        /// <summary>Возвращает состояние всех указанных приложений.</summary>
        public IReadOnlyList<ProcessInfo> GetAll(IEnumerable<AppEntry> apps)
        {
            List<ProcessInfo> result = new List<ProcessInfo>();
            if (apps == null)
            {
                return result;
            }

            foreach (AppEntry app in apps)
            {
                result.Add(GetStatus(app));
            }

            return result;
        }

        private static string GetProcessName(AppEntry app)
        {
            if (!string.IsNullOrWhiteSpace(app.Path))
            {
                string expandedPath = Environment.ExpandEnvironmentVariables(app.Path);
                string fileName = Path.GetFileName(expandedPath);
                if (!string.IsNullOrEmpty(fileName))
                {
                    return Path.GetFileNameWithoutExtension(fileName);
                }
            }

            return app.Name == null ? string.Empty : app.Name.Trim();
        }

        private async Task ApplyVpnRuleAsync(AppEntry app)
        {
            try
            {
                await vpnRuleService.ApplyForAppStartAsync(app, CancellationToken.None)
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                logger.Error("Не удалось применить VPN-правило для \"" + app.Name + "\": " + ex.Message);
            }
        }

        private static void FillVisibleWindowInfo(ProcessInfo info)
        {
            string title = null;
            bool visible = false;

            NativeMethods.EnumWindows(
                delegate(IntPtr windowHandle, IntPtr lParam)
                {
                    if (!NativeMethods.IsWindowVisible(windowHandle))
                    {
                        return true;
                    }

                    uint windowProcessId;
                    NativeMethods.GetWindowThreadProcessId(windowHandle, out windowProcessId);
                    if ((int)windowProcessId != info.Pid)
                    {
                        return true;
                    }

                    int length = NativeMethods.GetWindowTextLength(windowHandle);
                    char[] buffer = new char[length + 1];
                    if (NativeMethods.GetWindowText(windowHandle, buffer, buffer.Length) > 0)
                    {
                        title = new string(buffer).TrimEnd('\0');
                    }

                    visible = true;
                    return false;
                },
                IntPtr.Zero);

            info.HasVisibleWindow = visible;
            info.MainWindowTitle = title ?? string.Empty;
        }
    }
}
