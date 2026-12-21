using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;

namespace Hub7.Core.Services
{
    /// <summary>Извлекает и кэширует иконки приложений.</summary>
    public sealed class IconService
    {
        private readonly Dictionary<string, Icon> cache;
        private readonly HashSet<string> warnedPaths;
        private readonly ILogger logger;

        /// <summary>Создаёт сервис инициализированного кэша.</summary>
        public IconService(ILogger logger = null)
        {
            cache = new Dictionary<string, Icon>(StringComparer.OrdinalIgnoreCase);
            warnedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            this.logger = logger ?? new NullLogger();
        }

        /// <summary>Возвращает иконку приложения или системную заглушку.</summary>
        public Icon GetIcon(AppEntry app)
        {
            string path = app == null ? null : app.IconPath;
            if (string.IsNullOrWhiteSpace(path))
            {
                path = app == null ? null : app.Path;
            }

            if (string.IsNullOrWhiteSpace(path))
            {
                return SystemIcons.Application;
            }

            string expandedPath = Environment.ExpandEnvironmentVariables(path);
            Icon cachedIcon;
            if (cache.TryGetValue(expandedPath, out cachedIcon))
            {
                return cachedIcon;
            }

            if (!File.Exists(expandedPath))
            {
                WarnOnce(expandedPath, "Файл приложения не найден.");
                return SystemIcons.Application;
            }

            try
            {
                Icon icon = Icon.ExtractAssociatedIcon(expandedPath);
                if (icon != null)
                {
                    cache.Add(expandedPath, icon);
                    return icon;
                }
            }
            catch (Exception ex)
            {
                WarnOnce(expandedPath, "Не удалось извлечь иконку: " + ex.Message);
            }

            return SystemIcons.Application;
        }

        private void WarnOnce(string path, string message)
        {
            if (warnedPaths.Add(path))
            {
                logger.Warn(message + " Путь: " + path);
            }
        }
    }
}
