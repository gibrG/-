using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Integrations.Media;
using Xunit;

namespace Hub7.Tests
{
    public class MediaTests
    {
        [Fact]
        public void YandexTokenStore_ProtectsLoadsAndDeletesCredentials()
        {
            string directory = CreateTempDirectory();
            string path = Path.Combine(directory, "yandex_token.dat");
            try
            {
                YandexTokenStore store = new YandexTokenStore(path);
                YandexStoredCredentials credentials = new YandexStoredCredentials
                {
                    AccessToken = "FAKE_ACCESS_TOKEN_DO_NOT_USE",
                    ClientId = "FAKE_CLIENT_ID",
                    ClientSecret = "FAKE_CLIENT_SECRET_DO_NOT_USE"
                };
                store.Save(credentials);

                byte[] encrypted = File.ReadAllBytes(path);
                Assert.DoesNotContain("FAKE_ACCESS_TOKEN_DO_NOT_USE", Encoding.UTF8.GetString(encrypted));
                Assert.Equal(credentials.AccessToken, store.Load().AccessToken);
                Assert.Equal(credentials.ClientSecret, store.Load().ClientSecret);
                store.Delete();
                Assert.Null(store.Load());
            }
            finally
            {
                DeleteTempDirectory(directory);
            }
        }

        [Fact]
        public void YandexTokenStore_ManuallySavesAndClearsToken()
        {
            string directory = CreateTempDirectory();
            try
            {
                YandexTokenStore store = new YandexTokenStore(Path.Combine(directory, "yandex_token.dat"));
                store.SaveTokenManually("FAKE_MANUAL_TOKEN_DO_NOT_USE");

                YandexStoredCredentials saved = store.Load();
                Assert.Equal("FAKE_MANUAL_TOKEN_DO_NOT_USE", saved.AccessToken);
                Assert.True(saved.IsManual);

                store.ClearToken();
                Assert.Null(store.Load());
            }
            finally
            {
                DeleteTempDirectory(directory);
            }
        }

        [Fact]
        public async Task YandexMusicMediaService_WithoutTokenUsesMediaKeyFallback()
        {
            string directory = CreateTempDirectory();
            FakeMediaKeySender keySender = new FakeMediaKeySender();
            try
            {
                using (YandexMusicMediaService service = new YandexMusicMediaService(
                    new YandexTokenStore(Path.Combine(directory, "yandex_token.dat")),
                    new NullLogger(),
                    keySender))
                {
                    Assert.False(service.IsAuthorized);
                    Assert.True(await service.PlayAsync(CancellationToken.None));
                    Assert.True(await service.PauseAsync(CancellationToken.None));
                    Assert.Equal(2, keySender.SendCount);
                    Assert.Equal(MediaKeyCommand.PlayPause, keySender.LastCommand);
                }
            }
            finally
            {
                DeleteTempDirectory(directory);
            }
        }

        [Fact]
        public async Task YandexMusicMediaService_UnauthorizedTokenIsMarkedExpired()
        {
            string directory = CreateTempDirectory();
            FakeMediaKeySender keySender = new FakeMediaKeySender();
            try
            {
                YandexTokenStore store = new YandexTokenStore(Path.Combine(directory, "yandex_token.dat"));
                store.SaveTokenManually("FAKE_MANUAL_TOKEN_DO_NOT_USE");
                using (HttpClient httpClient = new HttpClient(new UnauthorizedHandler()))
                using (YandexMusicMediaService service = new YandexMusicMediaService(
                    store,
                    new NullLogger(),
                    keySender,
                    httpClient: httpClient))
                {
                    Assert.False(await service.ValidateTokenAsync(CancellationToken.None));
                    Assert.Equal("Токен истёк", service.TokenStatus);
                    Assert.False(service.IsAuthorized);
                    Assert.True(await service.PlayAsync(CancellationToken.None));
                    Assert.Equal(1, keySender.SendCount);
                }
            }
            finally
            {
                DeleteTempDirectory(directory);
            }
        }

        private static string CreateTempDirectory()
        {
            string directory = Path.Combine(Path.GetTempPath(), "Hub7.MediaTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            return directory;
        }

        private static void DeleteTempDirectory(string directory)
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }

        private sealed class FakeMediaKeySender : IMediaKeySender
        {
            public int SendCount { get; private set; }

            public MediaKeyCommand LastCommand { get; private set; }

            public bool Send(MediaKeyCommand command)
            {
                SendCount++;
                LastCommand = command;
                return true;
            }
        }

        private sealed class UnauthorizedHandler : HttpMessageHandler
        {
            protected override Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request,
                CancellationToken cancellationToken)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
            }
        }
    }
}
