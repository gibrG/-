using System;
using System.Reflection;
using Microsoft.Win32;

namespace Hub7.Core.Services
{
    /// <summary>Управляет автозапуском Hub7 для текущего пользователя.</summary>
    public sealed class AutostartService
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private readonly string executablePath;
        private readonly string valueName;

        public AutostartService()
            : this(GetEntryAssemblyPath(), "Hub7")
        {
        }

        public AutostartService(string executablePath)
            : this(executablePath, "Hub7")
        {
        }

        public AutostartService(string executablePath, string valueName)
        {
            if (string.IsNullOrWhiteSpace(executablePath))
            {
                throw new ArgumentException("Путь к приложению не задан.", "executablePath");
            }

            if (string.IsNullOrWhiteSpace(valueName))
            {
                throw new ArgumentException("Имя значения реестра не задано.", "valueName");
            }

            this.executablePath = System.IO.Path.GetFullPath(executablePath);
            this.valueName = valueName;
        }

        public bool IsEnabled
        {
            get
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null)
                    {
                        return false;
                    }

                    string value = key.GetValue(valueName) as string;
                    return string.Equals(
                        NormalizePath(value),
                        NormalizePath(executablePath),
                        StringComparison.OrdinalIgnoreCase);
                }
            }
        }

        public void Enable()
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKeyPath))
            {
                if (key == null)
                {
                    throw new InvalidOperationException("Не удалось открыть ключ автозапуска.");
                }

                key.SetValue(valueName, "\"" + executablePath + "\"", RegistryValueKind.String);
            }
        }

        public void Disable()
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
            {
                if (key != null)
                {
                    key.DeleteValue(valueName, false);
                }
            }
        }

        public void SetEnabled(bool enabled)
        {
            if (enabled)
            {
                Enable();
            }
            else
            {
                Disable();
            }
        }

        private static string GetEntryAssemblyPath()
        {
            Assembly assembly = Assembly.GetEntryAssembly();
            if (assembly == null || string.IsNullOrWhiteSpace(assembly.Location))
            {
                throw new InvalidOperationException("Не удалось определить путь к Hub7.UI.exe.");
            }

            return assembly.Location;
        }

        private static string NormalizePath(string path)
        {
            return (path ?? string.Empty).Trim().Trim('"');
        }
    }
}
