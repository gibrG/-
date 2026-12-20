using System;
using System.Collections.Generic;
using System.Drawing;
using Hub7.Core.Models;

namespace Hub7.Core.Services
{
    /// <summary>Извлекает и кэширует иконки приложений.</summary>
    public sealed class IconService
    {
        private readonly Dictionary<string, Icon> cache;

        /// <summary>Создаёт сервис инициализированного кэша.</summary>
        public IconService()
        {
            cache = new Dictionary<string, Icon>(StringComparer.OrdinalIgnoreCase);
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

            try
            {
                Icon icon = Icon.ExtractAssociatedIcon(expandedPath);
                if (icon != null)
                {
                    cache.Add(expandedPath, icon);
                    return icon;
                }
            }
            catch (Exception)
            {
            }

            return SystemIcons.Application;
        }
    }
}
