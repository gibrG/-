using System;
using System.IO;
using System.Text.RegularExpressions;
using Hub7.Core.Models;

namespace Hub7.Core.Services
{
    public sealed class McCrashParser
    {
        private static readonly Regex CausePattern =
            new Regex(@"(?:Caused by:\s*|Exception in thread [^:]*:\s*)([^\r\n]+)", RegexOptions.IgnoreCase);

        public CrashReport ParseFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Путь к логу не задан.", "path");
            return Parse(File.ReadAllText(path));
        }

        public CrashReport Parse(string text)
        {
            string content = text ?? string.Empty;
            CrashReport report = new CrashReport { Summary = "Причина сбоя не определена." };
            Match cause = CausePattern.Match(content);
            if (cause.Success) report.Cause = cause.Groups[1].Value.Trim();

            if (content.IndexOf("OutOfMemoryError", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                report.Summary = "Недостаточно памяти Java.";
                report.Cause = "OutOfMemoryError";
                report.Suggestions.Add("Уменьшите число модов или настройте объём памяти JVM.");
            }
            else if (content.IndexOf("Mod loading failed", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     content.IndexOf("Failed to load mod", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                report.Summary = "Ошибка загрузки мода.";
                report.Suggestions.Add("Проверьте совместимость версии мода с Minecraft и загрузчиком.");
            }
            else if (content.IndexOf("Missing mod", StringComparison.OrdinalIgnoreCase) >= 0 ||
                     content.IndexOf("Missing mandatory dependencies", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                report.Summary = "Отсутствует обязательная зависимость мода.";
                report.Suggestions.Add("Установите указанную зависимость в совместимой версии.");
            }
            else if (!string.IsNullOrWhiteSpace(report.Cause))
            {
                report.Summary = "Обнаружено исключение Minecraft/Java.";
                report.Suggestions.Add("Проверьте стек ошибки и недавно изменённые моды или настройки.");
            }
            else
            {
                report.Suggestions.Add("Откройте crash-reports и проверьте последние строки latest.log.");
            }
            return report;
        }
    }
}
