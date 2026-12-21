using System;
using System.ComponentModel;
using System.Diagnostics;

namespace Hub7.Integrations.Media
{
    /// <summary>Открывает ссылку только если браузер или клиент уже запущен.</summary>
    public sealed class ExistingMediaClientLauncher
    {
        private static readonly string[] ExistingClientNames =
        {
            "YandexMusic",
            "Yandex",
            "chrome",
            "firefox",
            "iexplore",
            "opera",
            "browser"
        };

        public bool Open(string url)
        {
            if (string.IsNullOrWhiteSpace(url) || !IsClientRunning())
            {
                return false;
            }

            try
            {
                using (Process process = Process.Start(new ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                }))
                {
                    return process != null;
                }
            }
            catch (Win32Exception)
            {
                return false;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }

        private static bool IsClientRunning()
        {
            foreach (string processName in ExistingClientNames)
            {
                Process[] processes;
                try
                {
                    processes = Process.GetProcessesByName(processName);
                }
                catch (InvalidOperationException)
                {
                    continue;
                }

                foreach (Process process in processes)
                {
                    process.Dispose();
                }

                if (processes.Length > 0)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
