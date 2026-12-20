using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Services;
using Xunit;

namespace Hub7.Tests
{
    public class ProcessServiceTests
    {
        [Fact]
        public void GetStatus_ForMissingProcess_ReturnsNotRunning()
        {
            ProcessService service = new ProcessService(new TestLogger());
            AppEntry app = new AppEntry
            {
                Id = "missing",
                Name = "Missing",
                Path = Path.Combine(Path.GetTempPath(), "hub7-process-that-does-not-exist.exe")
            };

            ProcessInfo status = service.GetStatus(app);

            Assert.False(status.IsRunning);
            Assert.Equal(0, status.Pid);
        }

        [Fact]
        public void StartAndGetStatus_ForRunningProcess_ReturnsRunningInfo()
        {
            ProcessService service = new ProcessService(new TestLogger());
            AppEntry app = CreateLongRunningApp();
            Process process = null;

            try
            {
                Assert.True(service.Start(app));
                Process[] processes = Process.GetProcessesByName(
                    Path.GetFileNameWithoutExtension(app.Path));

                if (processes.Length > 0)
                {
                    process = processes[0];
                }

                ProcessInfo status = service.GetStatus(app);
                Assert.True(status.IsRunning);
                Assert.True(status.Pid > 0);
                Assert.True(status.StartTime.HasValue);
            }
            finally
            {
                if (process != null)
                {
                    try
                    {
                        if (!process.HasExited)
                        {
                            process.Kill();
                            process.WaitForExit(3000);
                        }
                    }
                    catch (InvalidOperationException)
                    {
                    }
                    finally
                    {
                        process.Dispose();
                    }
                }

                service.Stop(app);
            }
        }

        [Fact]
        public void Start_WithMissingPath_ReturnsFalseAndLogsError()
        {
            TestLogger logger = new TestLogger();
            ProcessService service = new ProcessService(logger);
            AppEntry app = new AppEntry
            {
                Id = "missing",
                Name = "Missing",
                Path = Path.Combine(Path.GetTempPath(), "missing-hub7-app.exe")
            };

            bool started = service.Start(app);

            Assert.False(started);
            Assert.True(logger.ErrorCount > 0);
        }

        [Fact]
        public void Stop_WhenProcessIsNotRunning_ReturnsFalse()
        {
            ProcessService service = new ProcessService(new TestLogger());
            AppEntry app = new AppEntry
            {
                Id = "missing",
                Name = "Missing",
                Path = Path.Combine(Path.GetTempPath(), "missing-hub7-app.exe")
            };

            Assert.False(service.Stop(app));
        }

        [Fact]
        public void GetAll_ReturnsOneStatusPerApp()
        {
            ProcessService service = new ProcessService(new TestLogger());
            List<AppEntry> apps = new List<AppEntry>
            {
                new AppEntry
                {
                    Id = "one",
                    Name = "Missing one",
                    Path = Path.Combine(Path.GetTempPath(), "missing-one.exe")
                },
                new AppEntry
                {
                    Id = "two",
                    Name = "Missing two",
                    Path = Path.Combine(Path.GetTempPath(), "missing-two.exe")
                }
            };

            IReadOnlyList<ProcessInfo> statuses = service.GetAll(apps);

            Assert.Equal(2, statuses.Count);
            Assert.False(statuses[0].IsRunning);
            Assert.False(statuses[1].IsRunning);
        }

        private static AppEntry CreateLongRunningApp()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                string systemDirectory = Environment.GetFolderPath(
                    Environment.SpecialFolder.System);
                return new AppEntry
                {
                    Id = "test-timeout",
                    Name = "Timeout",
                    Path = Path.Combine(systemDirectory, "timeout.exe"),
                    Args = "5"
                };
            }

            return new AppEntry
            {
                Id = "test-sleep",
                Name = "Sleep",
                Path = "/bin/sleep",
                Args = "5"
            };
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
