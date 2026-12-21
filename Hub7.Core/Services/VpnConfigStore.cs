using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;

namespace Hub7.Core.Services
{
    /// <summary>Хранит метаданные и отдельные файлы конфигураций WireGuard.</summary>
    public sealed class VpnConfigStore
    {
        private readonly ConfigService configService;
        private readonly string directoryPath;
        private readonly ILogger logger;

        public VpnConfigStore(ConfigService configService, string directoryPath = null, ILogger logger = null)
        {
            this.configService = configService ?? throw new ArgumentNullException("configService");
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            this.directoryPath = Path.GetFullPath(directoryPath ??
                Path.Combine(appData, "Hub7", "vpn"));
            this.logger = logger ?? new NullLogger();
        }

        public IReadOnlyList<VpnConfig> List()
        {
            return configService.Load().VpnConfigs
                .Where(config => config != null)
                .ToList()
                .AsReadOnly();
        }

        public string Load(string id)
        {
            VpnConfig config = FindConfig(id);
            string filePath = GetSafeConfigPath(config.Id);
            if (!File.Exists(filePath))
            {
                throw new FileNotFoundException("Файл конфигурации VPN не найден.", filePath);
            }

            return File.ReadAllText(filePath);
        }

        public void Save(VpnConfig config, string confText)
        {
            if (config == null)
            {
                throw new ArgumentNullException("config");
            }

            if (string.IsNullOrWhiteSpace(config.Id) || !IsSafeId(config.Id))
            {
                throw new ArgumentException("Некорректный идентификатор VPN-конфигурации.", "config");
            }

            if (string.IsNullOrWhiteSpace(config.Name))
            {
                throw new ArgumentException("Имя VPN-конфигурации не задано.", "config");
            }

            config.Name = config.Name.Trim();
            ParsedConfig parsed = ParseAndValidate(confText);
            Directory.CreateDirectory(directoryPath);
            string filePath = GetSafeConfigPath(config.Id);
            string tempPath = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(tempPath, confText);
                if (File.Exists(filePath))
                {
                    File.Replace(tempPath, filePath, null);
                }
                else
                {
                    File.Move(tempPath, filePath);
                }

                config.Type = VpnType.WireGuard;
                config.FilePath = filePath;
                config.InterfaceAddress = parsed.InterfaceAddress;
                config.Dns = parsed.Dns;
                config.Endpoint = parsed.Endpoint;
                config.AllowedIPs = parsed.AllowedIPs;
                config.PublicKey = parsed.PublicKey;
                config.PersistentKeepalive = parsed.PersistentKeepalive;

                Hub7Config appConfig = configService.Load();
                VpnConfig existing = appConfig.VpnConfigs.FirstOrDefault(item =>
                    item != null && string.Equals(item.Id, config.Id, StringComparison.OrdinalIgnoreCase));
                if (existing == null)
                {
                    appConfig.VpnConfigs.Add(config);
                }
                else
                {
                    CopyMetadata(config, existing);
                }

                configService.Save(appConfig);
                logger.Info("Сохранены метаданные VPN-конфигурации \"" + config.Id + "\".");
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
        }

        public VpnConfig ImportFromText(string name, string confText)
        {
            VpnConfig placeholder = configService.Load().VpnConfigs.FirstOrDefault(candidate =>
                candidate != null &&
                string.Equals(candidate.Id, "vpn-main", StringComparison.OrdinalIgnoreCase) &&
                string.IsNullOrWhiteSpace(candidate.FilePath));
            VpnConfig config = new VpnConfig
            {
                Id = placeholder == null ? Guid.NewGuid().ToString("N") : placeholder.Id,
                Name = string.IsNullOrWhiteSpace(name)
                    ? (placeholder == null ? "WireGuard" : placeholder.Name)
                    : name.Trim(),
                Type = VpnType.WireGuard
            };
            Save(config, confText);
            return config;
        }

        public void Delete(string id)
        {
            VpnConfig config = FindConfig(id);
            string filePath = GetSafeConfigPath(config.Id);
            Hub7Config appConfig = configService.Load();
            appConfig.VpnConfigs.RemoveAll(item =>
                item != null && string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));
            configService.Save(appConfig);

            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }

            logger.Info("Удалена VPN-конфигурация \"" + config.Id + "\".");
        }

        public static void Validate(string confText)
        {
            ParseAndValidate(confText);
        }

        private VpnConfig FindConfig(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !IsSafeId(id))
            {
                throw new ArgumentException("Некорректный идентификатор VPN-конфигурации.", "id");
            }

            VpnConfig config = configService.Load().VpnConfigs.FirstOrDefault(item =>
                item != null && string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));
            if (config == null)
            {
                throw new InvalidOperationException("VPN-конфигурация не найдена.");
            }

            return config;
        }

        private string GetSafeConfigPath(string id)
        {
            if (!IsSafeId(id))
            {
                throw new ArgumentException("Некорректный идентификатор VPN-конфигурации.", "id");
            }

            string path = Path.GetFullPath(Path.Combine(directoryPath, id + ".conf"));
            string prefix = directoryPath.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Путь VPN-конфигурации выходит за пределы хранилища.");
            }

            return path;
        }

        private static bool IsSafeId(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || id.Length > 64)
            {
                return false;
            }

            return id.All(character =>
                (character >= 'a' && character <= 'z') ||
                (character >= 'A' && character <= 'Z') ||
                (character >= '0' && character <= '9') ||
                character == '-' ||
                character == '_');
        }

        private static ParsedConfig ParseAndValidate(string confText)
        {
            if (string.IsNullOrWhiteSpace(confText))
            {
                throw new InvalidDataException("Конфигурация WireGuard пуста.");
            }

            string section = string.Empty;
            bool hasInterface = false;
            bool hasPeer = false;
            string privateKey = null;
            string address = null;
            string dns = null;
            string endpoint = null;
            string allowedIps = null;
            string publicKey = null;
            int? keepalive = null;

            using (StringReader reader = new StringReader(confText.TrimStart('\uFEFF')))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    string value = line.Trim();
                    if (value.Length == 0 || value.StartsWith("#", StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (value.StartsWith("[", StringComparison.Ordinal) &&
                        value.EndsWith("]", StringComparison.Ordinal))
                    {
                        section = value.Substring(1, value.Length - 2).Trim();
                        hasInterface |= string.Equals(section, "Interface", StringComparison.OrdinalIgnoreCase);
                        hasPeer |= string.Equals(section, "Peer", StringComparison.OrdinalIgnoreCase);
                        continue;
                    }

                    int separator = value.IndexOf('=');
                    if (separator <= 0)
                    {
                        continue;
                    }

                    string key = value.Substring(0, separator).Trim();
                    string setting = value.Substring(separator + 1).Trim();
                    if (string.Equals(section, "Interface", StringComparison.OrdinalIgnoreCase))
                    {
                        if (EqualsKey(key, "PrivateKey")) privateKey = setting;
                        if (EqualsKey(key, "Address")) address = setting;
                        if (EqualsKey(key, "DNS")) dns = setting;
                    }
                    else if (string.Equals(section, "Peer", StringComparison.OrdinalIgnoreCase))
                    {
                        if (EqualsKey(key, "PublicKey")) publicKey = setting;
                        if (EqualsKey(key, "Endpoint")) endpoint = setting;
                        if (EqualsKey(key, "AllowedIPs")) allowedIps = setting;
                        if (EqualsKey(key, "PersistentKeepalive"))
                        {
                            int parsed;
                            if (int.TryParse(setting, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                            {
                                keepalive = parsed;
                            }
                        }
                    }
                }
            }

            if (!hasInterface || string.IsNullOrWhiteSpace(privateKey) || string.IsNullOrWhiteSpace(address) ||
                !hasPeer || string.IsNullOrWhiteSpace(publicKey) || string.IsNullOrWhiteSpace(endpoint))
            {
                throw new InvalidDataException(
                    "Нужны секции [Interface]/[Peer], PrivateKey, Address, PublicKey и Endpoint.");
            }

            return new ParsedConfig
            {
                InterfaceAddress = address,
                Dns = dns,
                Endpoint = endpoint,
                AllowedIPs = allowedIps,
                PublicKey = publicKey,
                PersistentKeepalive = keepalive
            };
        }

        private static bool EqualsKey(string actual, string expected)
        {
            return string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);
        }

        private static void CopyMetadata(VpnConfig source, VpnConfig target)
        {
            target.Name = source.Name;
            target.Type = source.Type;
            target.FilePath = source.FilePath;
            target.InterfaceAddress = source.InterfaceAddress;
            target.Dns = source.Dns;
            target.Endpoint = source.Endpoint;
            target.AllowedIPs = source.AllowedIPs;
            target.PublicKey = source.PublicKey;
            target.PersistentKeepalive = source.PersistentKeepalive;
        }

        private sealed class ParsedConfig
        {
            public string InterfaceAddress { get; set; }
            public string Dns { get; set; }
            public string Endpoint { get; set; }
            public string AllowedIPs { get; set; }
            public string PublicKey { get; set; }
            public int? PersistentKeepalive { get; set; }
        }
    }
}
