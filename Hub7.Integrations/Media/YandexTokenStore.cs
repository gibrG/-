using System;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;

namespace Hub7.Integrations.Media
{
    /// <summary>Хранит токен и OAuth-реквизиты под DPAPI CurrentUser.</summary>
    public sealed class YandexTokenStore
    {
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Hub7.YandexMusic.Token.v1");
        private readonly string filePath;

        public YandexTokenStore(string filePath = null)
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            this.filePath = Path.GetFullPath(filePath ??
                Path.Combine(appData, "Hub7", "yandex_token.dat"));
        }

        public YandexStoredCredentials Load()
        {
            if (!File.Exists(filePath))
            {
                return null;
            }

            byte[] protectedData = File.ReadAllBytes(filePath);
            byte[] clearData = ProtectedData.Unprotect(
                protectedData,
                Entropy,
                DataProtectionScope.CurrentUser);
            using (MemoryStream stream = new MemoryStream(clearData))
            {
                DataContractJsonSerializer serializer =
                    new DataContractJsonSerializer(typeof(YandexStoredCredentials));
                return (YandexStoredCredentials)serializer.ReadObject(stream);
            }
        }

        public void Save(YandexStoredCredentials credentials)
        {
            if (credentials == null || string.IsNullOrWhiteSpace(credentials.AccessToken))
            {
                throw new ArgumentException("Для сохранения нужен OAuth-токен.", "credentials");
            }

            byte[] clearData;
            using (MemoryStream stream = new MemoryStream())
            {
                DataContractJsonSerializer serializer =
                    new DataContractJsonSerializer(typeof(YandexStoredCredentials));
                serializer.WriteObject(stream, credentials);
                clearData = stream.ToArray();
            }

            byte[] protectedData = ProtectedData.Protect(
                clearData,
                Entropy,
                DataProtectionScope.CurrentUser);
            string directory = Path.GetDirectoryName(filePath);
            Directory.CreateDirectory(directory);
            string tempPath = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(tempPath, protectedData);
                if (File.Exists(filePath))
                {
                    File.Replace(tempPath, filePath, null);
                }
                else
                {
                    File.Move(tempPath, filePath);
                }
            }
            finally
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
        }

        public void Delete()
        {
            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }
        }

        public void SaveTokenManually(string token)
        {
            if (string.IsNullOrWhiteSpace(token))
            {
                throw new ArgumentException("Введите токен Яндекс.Музыки.", "token");
            }

            Save(new YandexStoredCredentials
            {
                AccessToken = token.Trim(),
                IsManual = true
            });
        }

        public void ClearToken()
        {
            Delete();
        }
    }

    [DataContract]
    public sealed class YandexStoredCredentials
    {
        [DataMember]
        public string AccessToken { get; set; }

        [DataMember]
        public string ClientId { get; set; }

        [DataMember]
        public string ClientSecret { get; set; }

        [DataMember]
        public bool IsManual { get; set; }
    }
}
