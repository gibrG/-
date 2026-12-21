using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Models;

namespace Hub7.Integrations.Minecraft
{
    public sealed class McGitSyncService
    {
        private readonly string gitPath;

        public McGitSyncService(string gitPath = null)
        {
            this.gitPath = string.IsNullOrWhiteSpace(gitPath) ? "git.exe" : gitPath;
        }

        public Task<McGitSyncResult> StatusAsync(string repository, CancellationToken cancellationToken)
        {
            return RunAsync(repository, "status --short --branch", cancellationToken);
        }

        public Task<McGitSyncResult> PullAsync(string repository, CancellationToken cancellationToken)
        {
            return RunAsync(repository, "pull --ff-only", cancellationToken);
        }

        public Task<McGitSyncResult> PushAsync(string repository, CancellationToken cancellationToken)
        {
            return RunAsync(repository, "push", cancellationToken);
        }

        private Task<McGitSyncResult> RunAsync(
            string repository,
            string arguments,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(repository))
                throw new ArgumentException("Для профиля не задан путь Git-репозитория.", "repository");

            string workingDirectory = Environment.ExpandEnvironmentVariables(repository);
            if (!System.IO.Directory.Exists(workingDirectory))
            {
                return Task.FromResult(new McGitSyncResult
                {
                    Success = false,
                    Error = "Папка Git-репозитория не найдена: " + workingDirectory,
                    ExitCode = -1
                });
            }

            return Task.Run(() =>
            {
                using (Process process = new Process())
                {
                    process.StartInfo = new ProcessStartInfo
                    {
                        FileName = gitPath,
                        Arguments = arguments,
                        WorkingDirectory = workingDirectory,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        RedirectStandardOutput = true,
                        RedirectStandardError = true
                    };
                    process.StartInfo.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";
                    try
                    {
                        if (!process.Start())
                            return Failure("git.exe не запустился.", -1);

                        Task<string> stdout = process.StandardOutput.ReadToEndAsync();
                        Task<string> stderr = process.StandardError.ReadToEndAsync();
                        using (cancellationToken.Register(() =>
                        {
                            try { if (!process.HasExited) process.Kill(); }
                            catch (InvalidOperationException) { }
                            catch (System.ComponentModel.Win32Exception) { }
                        }))
                        {
                            if (!process.WaitForExit(120000))
                            {
                                process.Kill();
                                return Failure("Операция git превысила лимит 120 секунд.", -1);
                            }
                        }
                        cancellationToken.ThrowIfCancellationRequested();
                        string output = stdout.GetAwaiter().GetResult();
                        string error = stderr.GetAwaiter().GetResult();
                        return new McGitSyncResult
                        {
                            Success = process.ExitCode == 0,
                            ExitCode = process.ExitCode,
                            Output = output,
                            Error = error
                        };
                    }
                    catch (System.ComponentModel.Win32Exception ex)
                    {
                        return Failure("Не удалось запустить git.exe: " + ex.Message, -1);
                    }
                }
            }, cancellationToken);
        }

        private static McGitSyncResult Failure(string message, int exitCode)
        {
            return new McGitSyncResult { Success = false, ExitCode = exitCode, Error = message };
        }
    }
}
