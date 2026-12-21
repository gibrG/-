using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;

namespace Hub7.Integrations.Media
{
    /// <summary>Читает данные Яндекс.Музыки и управляет системными media-клавишами.</summary>
    public sealed class YandexMusicMediaService : IYandexMusicMediaService, IDisposable
    {
        private const string ApiBaseUrl = "https://api.music.yandex.net";
        private const string OAuthBaseUrl = "https://oauth.yandex.ru";
        private readonly YandexTokenStore tokenStore;
        private readonly ILogger logger;
        private readonly IMediaKeySender mediaKeySender;
        private readonly ExistingMediaClientLauncher clientLauncher;
        private readonly HttpClient httpClient;
        private readonly bool ownsHttpClient;
        private readonly object tokenLock = new object();
        private string accessToken;
        private string clientId;
        private string clientSecret;
        private bool manualToken;
        private volatile bool tokenRejected;
        private volatile string defaultPlaylist;
        private volatile string lastError;
        private bool disposed;

        public YandexMusicMediaService(
            YandexTokenStore tokenStore,
            ILogger logger,
            IMediaKeySender mediaKeySender = null,
            ExistingMediaClientLauncher clientLauncher = null,
            HttpClient httpClient = null,
            string defaultPlaylist = null)
        {
            this.tokenStore = tokenStore ?? throw new ArgumentNullException("tokenStore");
            this.logger = logger ?? throw new ArgumentNullException("logger");
            this.mediaKeySender = mediaKeySender ?? new Win32MediaKeySender();
            this.clientLauncher = clientLauncher ?? new ExistingMediaClientLauncher();
            this.defaultPlaylist = defaultPlaylist ?? string.Empty;
            this.httpClient = httpClient ?? new HttpClient();
            ownsHttpClient = httpClient == null;
            this.httpClient.Timeout = TimeSpan.FromSeconds(10);
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;

            try
            {
                YandexStoredCredentials credentials = tokenStore.Load();
                if (credentials != null)
                {
                    accessToken = credentials.AccessToken;
                    clientId = credentials.ClientId;
                    clientSecret = credentials.ClientSecret;
                    manualToken = credentials.IsManual;
                }
            }
            catch (CryptographicException ex)
            {
                logger.Warn("Не удалось расшифровать OAuth-данные Яндекс.Музыки: " + ex.Message);
                lastError = "Сохранённые OAuth-данные недоступны. Войдите заново.";
            }
            catch (SerializationException ex)
            {
                logger.Warn("Файл OAuth-данных Яндекс.Музыки повреждён: " + ex.Message);
                lastError = "Файл OAuth-данных повреждён. Войдите заново.";
            }
        }

        public bool IsAuthorized
        {
            get
            {
                lock (tokenLock)
                {
                    return !string.IsNullOrWhiteSpace(accessToken) && !tokenRejected;
                }
            }
        }

        public string LastError
        {
            get { return lastError; }
            private set { lastError = value; }
        }

        public event EventHandler TokenStatusChanged;

        public string TokenStatus
        {
            get
            {
                lock (tokenLock)
                {
                    if (string.IsNullOrWhiteSpace(accessToken))
                    {
                        return "Токен не задан";
                    }

                    if (tokenRejected)
                    {
                        return "Токен истёк";
                    }

                    return manualToken ? "Токен активен (вручную)" : "Токен активен (OAuth)";
                }
            }
        }

        public void UpdateSettings(string updatedDefaultPlaylist)
        {
            defaultPlaylist = updatedDefaultPlaylist ?? string.Empty;
        }

        public async Task<bool> AuthorizeAsync(
            string oauthClientId,
            string oauthClientSecret,
            Action<string, string> verificationRequired,
            CancellationToken cancellationToken)
        {
            string effectiveClientId = string.IsNullOrWhiteSpace(oauthClientId)
                ? clientId
                : oauthClientId.Trim();
            string effectiveClientSecret = string.IsNullOrWhiteSpace(oauthClientSecret)
                ? clientSecret
                : oauthClientSecret;
            if (string.IsNullOrWhiteSpace(effectiveClientId) ||
                string.IsNullOrWhiteSpace(effectiveClientSecret))
            {
                LastError = "Укажите OAuth client_id и client_secret своего приложения Яндекса.";
                return false;
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                OAuthDeviceCode code = await RequestDeviceCodeAsync(
                    effectiveClientId,
                    cancellationToken).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(code.DeviceCode) ||
                    string.IsNullOrWhiteSpace(code.UserCode) ||
                    string.IsNullOrWhiteSpace(code.VerificationUrl))
                {
                    throw new InvalidDataException("Сервер OAuth вернул неполный код устройства.");
                }

                if (verificationRequired != null)
                {
                    verificationRequired(code.VerificationUrl, code.UserCode);
                }

                DateTime expiresAt = DateTime.UtcNow.AddSeconds(Math.Max(30, code.ExpiresIn));
                int interval = Math.Max(2, Math.Min(code.Interval, 10));
                while (DateTime.UtcNow < expiresAt)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    OAuthTokenResponse response = await PollDeviceTokenAsync(
                        code.DeviceCode,
                        effectiveClientId,
                        effectiveClientSecret,
                        cancellationToken).ConfigureAwait(false);
                    if (response.IsPending)
                    {
                        if (string.Equals(response.Error, "slow_down", StringComparison.Ordinal))
                        {
                            interval = Math.Min(15, interval + 5);
                        }

                        await Task.Delay(TimeSpan.FromSeconds(interval), cancellationToken)
                            .ConfigureAwait(false);
                        continue;
                    }

                    if (!string.IsNullOrWhiteSpace(response.AccessToken))
                    {
                        YandexStoredCredentials credentials = new YandexStoredCredentials
                        {
                            AccessToken = response.AccessToken,
                            ClientId = effectiveClientId,
                            ClientSecret = effectiveClientSecret
                        };
                        tokenStore.Save(credentials);
                        lock (tokenLock)
                        {
                            accessToken = credentials.AccessToken;
                            clientId = credentials.ClientId;
                            clientSecret = credentials.ClientSecret;
                            manualToken = false;
                            tokenRejected = false;
                        }

                        LastError = string.Empty;
                        RaiseTokenStatusChanged();
                        logger.Info("Авторизация Яндекс.Музыки завершена.");
                        return true;
                    }

                    LastError = string.IsNullOrWhiteSpace(response.Error)
                        ? "OAuth не выдал токен."
                        : "OAuth: " + response.Error;
                    logger.Warn("Не удалось получить OAuth-токен Яндекс.Музыки: " + LastError);
                    return false;
                }

                LastError = "Время ожидания подтверждения OAuth истекло.";
                return false;
            }
            catch (TaskCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (HttpRequestException ex)
            {
                LastError = "Сервер OAuth недоступен: " + ex.Message;
                logger.Warn(LastError);
                return false;
            }
            catch (TaskCanceledException ex)
            {
                LastError = "Истекло время ожидания ответа OAuth: " + ex.Message;
                logger.Warn(LastError);
                return false;
            }
            catch (SerializationException ex)
            {
                LastError = "Некорректный ответ OAuth: " + ex.Message;
                logger.Warn(LastError);
                return false;
            }
            catch (InvalidDataException ex)
            {
                LastError = ex.Message;
                logger.Warn(LastError);
                return false;
            }
        }

        public async Task<bool> ValidateTokenAsync(CancellationToken cancellationToken)
        {
            lock (tokenLock)
            {
                if (string.IsNullOrWhiteSpace(accessToken))
                {
                    LastError = "Токен Яндекс.Музыки не сохранён. Введите его вручную или выполните вход.";
                    return false;
                }
            }

            try
            {
                ApiResponse<AccountStatus> response =
                    await GetApiResponseAsync<AccountStatus>("account/status", cancellationToken)
                        .ConfigureAwait(false);
                if (response == null || response.Result == null)
                {
                    return false;
                }

                tokenRejected = false;
                LastError = string.Empty;
                return true;
            }
            catch (TaskCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (HttpRequestException ex)
            {
                LastError = "API Яндекс.Музыки недоступен: " + ex.Message;
                logger.Warn(LastError);
                return false;
            }
            catch (SerializationException ex)
            {
                LastError = "API вернул некорректный ответ: " + ex.Message;
                logger.Warn(LastError);
                return false;
            }
            catch (TaskCanceledException ex)
            {
                LastError = "Истекло время ожидания API: " + ex.Message;
                logger.Warn(LastError);
                return false;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
        }

        public void Logout()
        {
            tokenStore.Delete();
            lock (tokenLock)
            {
                accessToken = null;
                clientId = null;
                clientSecret = null;
                manualToken = false;
                tokenRejected = false;
            }

            LastError = string.Empty;
            logger.Info("Данные токена Яндекс.Музыки удалены.");
            RaiseTokenStatusChanged();
        }

        public void SaveTokenManually(string token)
        {
            tokenStore.SaveTokenManually(token);
            lock (tokenLock)
            {
                accessToken = token.Trim();
                clientId = null;
                clientSecret = null;
                manualToken = true;
                tokenRejected = false;
            }

            LastError = string.Empty;
            logger.Info("Токен Яндекс.Музыки сохранён вручную.");
            RaiseTokenStatusChanged();
        }

        public void ClearToken()
        {
            Logout();
        }

        public async Task<MediaState> GetStateAsync(CancellationToken cancellationToken)
        {
            if (!IsAuthorized)
            {
                return new MediaState
                {
                    StatusMessage = string.IsNullOrWhiteSpace(LastError)
                        ? "Войдите в Яндекс.Музыку, чтобы читать состояние."
                        : LastError
                };
            }

            try
            {
                ApiResponse<AccountStatus> account =
                    await GetApiResponseAsync<AccountStatus>("account/status", cancellationToken)
                        .ConfigureAwait(false);
                if (account == null || account.Result == null)
                {
                    return new MediaState { StatusMessage = LastError };
                }

                ApiResponse<QueueList> queues =
                    await GetApiResponseAsync<QueueList>("queues", cancellationToken)
                        .ConfigureAwait(false);
                QueueSummary latest = queues == null || queues.Result == null ||
                                      queues.Result.Queues == null
                    ? null
                    : queues.Result.Queues
                        .Where(item => item != null && !string.IsNullOrWhiteSpace(item.Id))
                        .OrderByDescending(item => item.Timestamp)
                        .FirstOrDefault();
                if (latest == null)
                {
                    return new MediaState { StatusMessage = "Активная очередь не найдена." };
                }

                ApiResponse<QueueDetails> queueResponse =
                    await GetApiResponseAsync<QueueDetails>(
                        "queues/" + Uri.EscapeDataString(latest.Id),
                        cancellationToken).ConfigureAwait(false);
                QueueDetails queue = queueResponse == null ? null : queueResponse.Result;
                if (queue == null)
                {
                    return new MediaState { StatusMessage = LastError };
                }

                IList<QueueTrack> tracks = queue.Tracks ?? queue.TrackList;
                int index = queue.CurrentIndex ?? queue.CurrentIndexSnakeCase ?? 0;
                QueueTrack current = tracks != null && index >= 0 && index < tracks.Count
                    ? tracks[index]
                    : null;
                ApiTrack track = current == null ? null : current.Track ?? current;
                QueuePlayingState playing = queue.PlayerState == null
                    ? queue.Status
                    : queue.PlayerState.Status ?? queue.Status;
                return new MediaState
                {
                    TrackTitle = track == null ? null : track.Title,
                    Artist = track == null || track.Artists == null
                        ? null
                        : string.Join(", ", track.Artists
                            .Where(artist => artist != null && !string.IsNullOrWhiteSpace(artist.Name))
                            .Select(artist => artist.Name)),
                    IsPlaying = playing == null || !playing.Paused.HasValue
                        ? (bool?)null
                        : !playing.Paused.Value,
                    Position = playing == null || !playing.ProgressMs.HasValue
                        ? (TimeSpan?)null
                        : TimeSpan.FromMilliseconds(playing.ProgressMs.Value),
                    Duration = track == null || !track.DurationMs.HasValue
                        ? (TimeSpan?)null
                        : TimeSpan.FromMilliseconds(track.DurationMs.Value),
                    StatusMessage = string.Empty
                };
            }
            catch (TaskCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (HttpRequestException ex)
            {
                LastError = "Не удалось получить состояние плеера: " + ex.Message;
                logger.Warn(LastError);
            }
            catch (SerializationException ex)
            {
                LastError = "API вернул некорректное состояние плеера: " + ex.Message;
                logger.Warn(LastError);
            }
            catch (TaskCanceledException ex)
            {
                LastError = "Истекло время ожидания состояния плеера: " + ex.Message;
                logger.Warn(LastError);
            }
            catch (OperationCanceledException)
            {
                throw;
            }

            return new MediaState { StatusMessage = LastError };
        }

        public Task<bool> PlayAsync(CancellationToken cancellationToken)
        {
            return SendToggleAsync(wantPlaying: true, cancellationToken);
        }

        public Task<bool> PauseAsync(CancellationToken cancellationToken)
        {
            return SendToggleAsync(wantPlaying: false, cancellationToken);
        }

        public Task<bool> NextAsync(CancellationToken cancellationToken)
        {
            return SendMediaKeyAsync(MediaKeyCommand.Next, cancellationToken);
        }

        public Task<bool> PrevAsync(CancellationToken cancellationToken)
        {
            return SendMediaKeyAsync(MediaKeyCommand.Previous, cancellationToken);
        }

        public async Task<bool> PlayPlaylistAsync(
            string playlistUrlOrId,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string value = string.IsNullOrWhiteSpace(playlistUrlOrId)
                ? defaultPlaylist
                : playlistUrlOrId.Trim();
            if (string.IsNullOrWhiteSpace(value))
            {
                LastError = "Укажите ссылку или ID плейлиста.";
                return false;
            }

            string url = value;
            Uri parsed;
            if (!Uri.TryCreate(value, UriKind.Absolute, out parsed))
            {
                long userId;
                if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _))
                {
                    LastError = "ID плейлиста должен быть числом или полной ссылкой Яндекс.Музыки.";
                    return false;
                }

                ApiResponse<AccountStatus> account =
                    await GetApiResponseAsync<AccountStatus>("account/status", cancellationToken)
                        .ConfigureAwait(false);
                userId = account == null || account.Result == null ||
                         account.Result.Account == null
                    ? 0
                    : account.Result.Account.Uid;
                if (userId <= 0)
                {
                    LastError = string.IsNullOrWhiteSpace(LastError)
                        ? "Не удалось определить ID аккаунта."
                        : LastError;
                    return false;
                }

                url = "https://music.yandex.ru/users/" +
                      userId.ToString(CultureInfo.InvariantCulture) +
                      "/playlists/" + Uri.EscapeDataString(value);
            }
            else if (!IsYandexMusicHost(parsed.Host))
            {
                LastError = "Разрешены только ссылки music.yandex.*.";
                return false;
            }

            if (!clientLauncher.Open(url))
            {
                LastError = "Плейлист не открыт: сначала запустите клиент Яндекс.Музыки или браузер.";
                logger.Warn(LastError);
                return false;
            }

            LastError = string.Empty;
            return true;
        }

        public Task<bool> PlayAsync(string playlist, CancellationToken cancellationToken)
        {
            return string.IsNullOrWhiteSpace(playlist)
                ? PlayAsync(cancellationToken)
                : PlayPlaylistAsync(playlist, cancellationToken);
        }

        public Task<bool> ExecuteCommandAsync(string command, CancellationToken cancellationToken)
        {
            if (string.Equals(command, "play", StringComparison.OrdinalIgnoreCase))
            {
                return PlayAsync(cancellationToken);
            }

            if (string.Equals(command, "pause", StringComparison.OrdinalIgnoreCase))
            {
                return PauseAsync(cancellationToken);
            }

            if (string.Equals(command, "next", StringComparison.OrdinalIgnoreCase))
            {
                return NextAsync(cancellationToken);
            }

            if (string.Equals(command, "prev", StringComparison.OrdinalIgnoreCase))
            {
                return PrevAsync(cancellationToken);
            }

            return Task.FromResult(false);
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            if (ownsHttpClient)
            {
                httpClient.Dispose();
            }
        }

        private async Task<bool> SendToggleAsync(bool wantPlaying, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (IsAuthorized)
            {
                MediaState state = await GetStateAsync(cancellationToken).ConfigureAwait(false);
                if (state.IsPlaying.HasValue && state.IsPlaying.Value == wantPlaying)
                {
                    return true;
                }
            }

            return await SendMediaKeyAsync(MediaKeyCommand.PlayPause, cancellationToken)
                .ConfigureAwait(false);
        }

        private Task<bool> SendMediaKeyAsync(MediaKeyCommand command, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bool sent = mediaKeySender.Send(command);
            if (!sent)
            {
                LastError = "Не удалось отправить мультимедийную клавишу Windows.";
                logger.Warn(LastError);
            }

            return Task.FromResult(sent);
        }

        private async Task<OAuthDeviceCode> RequestDeviceCodeAsync(
            string oauthClientId,
            CancellationToken cancellationToken)
        {
            Dictionary<string, string> fields = new Dictionary<string, string>
            {
                { "client_id", oauthClientId },
                { "device_id", Guid.NewGuid().ToString("N") },
                { "device_name", "Hub7" }
            };
            using (HttpResponseMessage response = await httpClient.PostAsync(
                OAuthBaseUrl + "/device/code",
                new FormUrlEncodedContent(fields),
                cancellationToken).ConfigureAwait(false))
            {
                if (!response.IsSuccessStatusCode)
                {
                    throw new HttpRequestException("OAuth device/code ответил HTTP " +
                                                   (int)response.StatusCode + ".");
                }

                return await DeserializeAsync<OAuthDeviceCode>(
                    response,
                    cancellationToken).ConfigureAwait(false);
            }
        }

        private async Task<OAuthTokenResponse> PollDeviceTokenAsync(
            string deviceCode,
            string oauthClientId,
            string oauthClientSecret,
            CancellationToken cancellationToken)
        {
            Dictionary<string, string> fields = new Dictionary<string, string>
            {
                { "grant_type", "device_code" },
                { "code", deviceCode },
                { "client_id", oauthClientId },
                { "client_secret", oauthClientSecret }
            };
            using (HttpResponseMessage response = await httpClient.PostAsync(
                OAuthBaseUrl + "/token",
                new FormUrlEncodedContent(fields),
                cancellationToken).ConfigureAwait(false))
            {
                OAuthTokenResponse result =
                    await DeserializeAsync<OAuthTokenResponse>(response, cancellationToken)
                        .ConfigureAwait(false);
                if (response.IsSuccessStatusCode)
                {
                    return result;
                }

                if (response.StatusCode == HttpStatusCode.BadRequest &&
                    string.Equals(result.Error, "authorization_pending", StringComparison.Ordinal))
                {
                    result.IsPending = true;
                    return result;
                }

                if (response.StatusCode == HttpStatusCode.BadRequest &&
                    string.Equals(result.Error, "slow_down", StringComparison.Ordinal))
                {
                    result.IsPending = true;
                    return result;
                }

                return result;
            }
        }

        private async Task<ApiResponse<T>> GetApiResponseAsync<T>(
            string path,
            CancellationToken cancellationToken)
        {
            string token;
            lock (tokenLock)
            {
                token = accessToken;
            }

            if (string.IsNullOrWhiteSpace(token))
            {
                LastError = "Токен Яндекс.Музыки не сохранён. Введите его вручную или выполните вход.";
                return null;
            }

            using (HttpRequestMessage request = new HttpRequestMessage(
                HttpMethod.Get,
                ApiBaseUrl + "/" + path.TrimStart('/')))
            {
                request.Headers.TryAddWithoutValidation("Authorization", "OAuth " + token);
                using (HttpResponseMessage response = await httpClient.SendAsync(
                    request,
                    cancellationToken).ConfigureAwait(false))
                {
                    if (response.StatusCode == HttpStatusCode.Unauthorized)
                    {
                        tokenRejected = true;
                        LastError = "Токен Яндекс.Музыки истёк или отозван. Вставьте новый токен или выполните вход заново.";
                        RaiseTokenStatusChanged();
                        return null;
                    }

                    if (!response.IsSuccessStatusCode)
                    {
                        throw new HttpRequestException("API Яндекс.Музыки ответил HTTP " +
                                                       (int)response.StatusCode + ".");
                    }

                    ApiResponse<T> result =
                        await DeserializeAsync<ApiResponse<T>>(response, cancellationToken)
                            .ConfigureAwait(false);
                    tokenRejected = false;
                    LastError = string.Empty;
                    RaiseTokenStatusChanged();
                    return result;
                }
            }
        }

        private static async Task<T> DeserializeAsync<T>(
            HttpResponseMessage response,
            CancellationToken cancellationToken)
        {
            using (Stream stream = await response.Content.ReadAsStreamAsync()
                .ConfigureAwait(false))
            {
                cancellationToken.ThrowIfCancellationRequested();
                DataContractJsonSerializer serializer = new DataContractJsonSerializer(typeof(T));
                return (T)serializer.ReadObject(stream);
            }
        }

        private static bool IsYandexMusicHost(string host)
        {
            return string.Equals(host, "music.yandex.ru", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(host, "music.yandex.com", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(host, "music.yandex.kz", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(host, "music.yandex.uz", StringComparison.OrdinalIgnoreCase);
        }

        private void RaiseTokenStatusChanged()
        {
            EventHandler handler = TokenStatusChanged;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        [DataContract]
        private sealed class OAuthDeviceCode
        {
            [DataMember(Name = "device_code")]
            public string DeviceCode { get; set; }

            [DataMember(Name = "user_code")]
            public string UserCode { get; set; }

            [DataMember(Name = "verification_url")]
            public string VerificationUrl { get; set; }

            [DataMember(Name = "expires_in")]
            public int ExpiresIn { get; set; }

            [DataMember(Name = "interval")]
            public int Interval { get; set; }
        }

        [DataContract]
        private sealed class OAuthTokenResponse
        {
            [DataMember(Name = "access_token")]
            public string AccessToken { get; set; }

            [DataMember(Name = "error")]
            public string Error { get; set; }

            public bool IsPending { get; set; }
        }

        [DataContract]
        private sealed class ApiResponse<T>
        {
            [DataMember(Name = "result")]
            public T Result { get; set; }
        }

        [DataContract]
        private sealed class AccountStatus
        {
            [DataMember(Name = "account")]
            public AccountInfo Account { get; set; }
        }

        [DataContract]
        private sealed class AccountInfo
        {
            [DataMember(Name = "uid")]
            public long Uid { get; set; }
        }

        [DataContract]
        private sealed class QueueList
        {
            [DataMember(Name = "queues")]
            public List<QueueSummary> Queues { get; set; }
        }

        [DataContract]
        private sealed class QueueSummary
        {
            [DataMember(Name = "id")]
            public string Id { get; set; }

            [DataMember(Name = "timestamp")]
            public long Timestamp { get; set; }
        }

        [DataContract]
        private sealed class QueueDetails
        {
            [DataMember(Name = "tracks")]
            public List<QueueTrack> Tracks { get; set; }

            [DataMember(Name = "trackList")]
            public List<QueueTrack> TrackList { get; set; }

            [DataMember(Name = "currentIndex")]
            public int? CurrentIndex { get; set; }

            [DataMember(Name = "current_index")]
            public int? CurrentIndexSnakeCase { get; set; }

            [DataMember(Name = "playerState")]
            public QueuePlayerState PlayerState { get; set; }

            [DataMember(Name = "status")]
            public QueuePlayingState Status { get; set; }
        }

        [DataContract]
        private sealed class QueuePlayerState
        {
            [DataMember(Name = "status")]
            public QueuePlayingState Status { get; set; }
        }

        [DataContract]
        private class QueueTrack : ApiTrack
        {
            [DataMember(Name = "track")]
            public ApiTrack Track { get; set; }
        }

        [DataContract]
        private class ApiTrack
        {
            [DataMember(Name = "title")]
            public string Title { get; set; }

            [DataMember(Name = "artists")]
            public List<ApiArtist> Artists { get; set; }

            [DataMember(Name = "durationMs")]
            public int? DurationMs { get; set; }
        }

        [DataContract]
        private sealed class ApiArtist
        {
            [DataMember(Name = "name")]
            public string Name { get; set; }
        }

        [DataContract]
        private sealed class QueuePlayingState
        {
            [DataMember(Name = "paused")]
            public bool? Paused { get; set; }

            [DataMember(Name = "progressMs")]
            public long? ProgressMs { get; set; }
        }
    }
}
