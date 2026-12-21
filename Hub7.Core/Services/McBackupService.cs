using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Hub7.Core.Models;

namespace Hub7.Core.Services
{
    public sealed class McBackupService
    {
        private readonly string backupRoot;

        public McBackupService()
            : this(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Hub7", "mc-backups"))
        {
        }

        public McBackupService(string backupRoot)
        {
            if (string.IsNullOrWhiteSpace(backupRoot))
                throw new ArgumentException("Путь к папке резервных копий не задан.", "backupRoot");
            this.backupRoot = backupRoot;
        }

        public string CreateBackup(McProfile profile, int maximumBackups)
        {
            string saves = GetSavesDirectory(profile);
            if (!Directory.Exists(saves))
                throw new DirectoryNotFoundException("Папка миров не найдена: " + saves);
            if (maximumBackups < 1)
                throw new ArgumentOutOfRangeException("maximumBackups");

            Directory.CreateDirectory(backupRoot);
            string archivePath = Path.Combine(
                backupRoot,
                SafeFileName(profile.Id) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmssfff") +
                "-" + Guid.NewGuid().ToString("N").Substring(0, 6) + ".zip");
            ZipFile.CreateFromDirectory(saves, archivePath, CompressionLevel.Optimal, false);

            string prefix = SafeFileName(profile.Id) + "-";
            foreach (string oldArchive in Directory.GetFiles(backupRoot, prefix + "*.zip")
                .OrderByDescending(File.GetCreationTimeUtc)
                .Skip(maximumBackups))
            {
                File.Delete(oldArchive);
            }
            return archivePath;
        }

        public IReadOnlyList<string> ListBackups(string profileId)
        {
            if (!Directory.Exists(backupRoot)) return new List<string>().AsReadOnly();
            string prefix = SafeFileName(profileId) + "-";
            return Directory.GetFiles(backupRoot, prefix + "*.zip")
                .OrderByDescending(File.GetCreationTimeUtc)
                .ToList()
                .AsReadOnly();
        }

        public void RestoreBackup(McProfile profile, string archivePath)
        {
            string saves = GetSavesDirectory(profile);
            string root = Path.GetFullPath(saves) + Path.DirectorySeparatorChar;
            if (!File.Exists(archivePath))
                throw new FileNotFoundException("Архив резервной копии не найден.", archivePath);
            Directory.CreateDirectory(saves);

            using (ZipArchive archive = ZipFile.OpenRead(archivePath))
            {
                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    if (string.IsNullOrEmpty(entry.Name)) continue;
                    string destination = Path.GetFullPath(Path.Combine(saves, entry.FullName));
                    if (!destination.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Архив содержит путь вне папки миров.");
                    string directory = Path.GetDirectoryName(destination);
                    if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
                    entry.ExtractToFile(destination, true);
                }
            }
        }

        private static string GetSavesDirectory(McProfile profile)
        {
            if (profile == null) throw new ArgumentNullException("profile");
            if (string.IsNullOrWhiteSpace(profile.Directory))
                throw new InvalidOperationException("Для профиля не задана папка Minecraft.");
            return Path.Combine(Environment.ExpandEnvironmentVariables(profile.Directory), "saves");
        }

        private static string SafeFileName(string value)
        {
            string name = string.IsNullOrWhiteSpace(value) ? "profile" : value;
            foreach (char invalid in Path.GetInvalidFileNameChars()) name = name.Replace(invalid, '_');
            return name;
        }
    }
}
