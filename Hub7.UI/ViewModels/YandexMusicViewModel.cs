using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Services;

namespace Hub7.UI.ViewModels
{
    public sealed class YandexMusicViewModel : ObservableObject, IDisposable
    {
        private readonly ConfigService configService;
        private readonly IYandexMusicMediaService mediaService;
        private readonly ILogger logger;
        private readonly Dispatcher dispatcher;
        private readonly Action<Hub7Config> configChanged;
        private Hub7Config config;
        private string clientId;
        private string defaultPlaylist;
        private string manualToken;
        private string statusText;
        private bool isBusy;
        private bool disposed;

        public YandexMusicViewModel(
            Hub7Config config,
            ConfigService configService,
            IYandexMusicMediaService mediaService,
            ILogger logger,
            Action<Hub7Config> configChanged)
        {
            this.config = config ?? throw new ArgumentNullException("config");
            this.configService = configService ?? throw new ArgumentNullException("configService");
            this.mediaService = mediaService ?? throw new ArgumentNullException("mediaService");
            this.logger = logger ?? throw new ArgumentNullException("logger");
            this.configChanged = configChanged;
            dispatcher = Dispatcher.CurrentDispatcher;
            mediaService.TokenStatusChanged += OnTokenStatusChanged;

            ClientId = this.config.Settings.YandexClientId;
            DefaultPlaylist = this.config.Settings.YandexDefaultPlaylist;
            StatusText = mediaService.IsAuthorized
                ? "Токен сохранён. Нажмите «Проверить токен»."
                : "Вход не выполнен.";
            SaveSettingsCommand = new RelayCommand(_ => SaveSettings(), _ => !IsBusy);
            CheckTokenCommand = new RelayCommand(_ => StartTokenCheck(), _ => !IsBusy);
            LogoutCommand = new RelayCommand(_ => Logout(), _ => !IsBusy);
            SaveManualTokenCommand = new RelayCommand(
                parameter => SaveManualToken(parameter as string),
                _ => !IsBusy);
            ClearTokenCommand = new RelayCommand(_ => ClearToken(), _ => !IsBusy);
        }

        public string ManualToken
        {
            get { return manualToken; }
            set { SetProperty(ref manualToken, value); }
        }

        public string TokenStatus
        {
            get { return mediaService.TokenStatus; }
        }

        public string ClientId
        {
            get { return clientId; }
            set { SetProperty(ref clientId, value); }
        }

        public string DefaultPlaylist
        {
            get { return defaultPlaylist; }
            set { SetProperty(ref defaultPlaylist, value); }
        }

        public string StatusText
        {
            get { return statusText; }
            private set { SetProperty(ref statusText, value); }
        }

        public bool IsBusy
        {
            get { return isBusy; }
            private set
            {
                if (SetProperty(ref isBusy, value))
                {
                    CommandManager.InvalidateRequerySuggested();
                }
            }
        }

        public ICommand SaveSettingsCommand { get; private set; }

        public ICommand CheckTokenCommand { get; private set; }

        public ICommand LogoutCommand { get; private set; }

        public ICommand SaveManualTokenCommand { get; private set; }

        public ICommand ClearTokenCommand { get; private set; }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            mediaService.TokenStatusChanged -= OnTokenStatusChanged;
        }

        public async Task AuthorizeAsync(string clientSecret)
        {
            if (!SaveSettings())
            {
                return;
            }

            if (string.IsNullOrWhiteSpace(ClientId) || string.IsNullOrWhiteSpace(clientSecret))
            {
                StatusText = "Введите client_id и client_secret своего OAuth-приложения.";
                return;
            }

            IsBusy = true;
            StatusText = "Запрашиваю одноразовый код входа…";
            try
            {
                bool authorized = await mediaService.AuthorizeAsync(
                    ClientId,
                    clientSecret,
                    OpenVerificationPage,
                    CancellationToken.None);
                StatusText = authorized
                    ? "Вход выполнен. Токен защищён DPAPI."
                    : mediaService.LastError;
            }
            catch (Exception ex)
            {
                StatusText = "Не удалось выполнить вход: " + ex.Message;
                logger.Warn(StatusText);
            }
            finally
            {
                IsBusy = false;
                OnPropertyChanged("IsAuthorized");
                OnPropertyChanged("TokenStatus");
            }
        }

        private bool SaveSettings()
        {
            try
            {
                config = configService.Load();
                config.Settings.YandexClientId = (ClientId ?? string.Empty).Trim();
                config.Settings.YandexDefaultPlaylist = (DefaultPlaylist ?? string.Empty).Trim();
                configService.Save(config);
                mediaService.UpdateSettings(config.Settings.YandexDefaultPlaylist);
                if (configChanged != null)
                {
                    configChanged(config);
                }

                StatusText = "Настройки сохранены.";
                return true;
            }
            catch (Exception ex)
            {
                StatusText = "Не удалось сохранить настройки: " + ex.Message;
                logger.Error(StatusText);
                return false;
            }
        }

        private void StartTokenCheck()
        {
            _ = CheckTokenAsync();
        }

        private async Task CheckTokenAsync()
        {
            IsBusy = true;
            StatusText = "Проверяю токен…";
            try
            {
                bool valid = await mediaService.ValidateTokenAsync(CancellationToken.None);
                StatusText = valid
                    ? "Токен действителен."
                    : string.IsNullOrWhiteSpace(mediaService.LastError)
                        ? "Токен недействителен. Войдите заново."
                        : mediaService.LastError;
            }

            catch (Exception ex)
            {
                StatusText = "Проверка токена завершилась ошибкой: " + ex.Message;
                logger.Warn(StatusText);
            }
            finally
            {
                IsBusy = false;
                OnPropertyChanged("IsAuthorized");
                OnPropertyChanged("TokenStatus");
            }
        }

        private void Logout()
        {
            try
            {
                mediaService.Logout();
                StatusText = "Токен удалён.";
                OnPropertyChanged("IsAuthorized");
                OnPropertyChanged("TokenStatus");
            }
            catch (Exception ex)
            {
                StatusText = "Не удалось удалить токен: " + ex.Message;
                logger.Error(StatusText);
            }
        }

        public void SaveManualToken(string token)
        {
            ManualToken = token;
            if (string.IsNullOrWhiteSpace(ManualToken))
            {
                StatusText = "Введите токен.";
                return;
            }

            try
            {
                mediaService.SaveTokenManually(ManualToken);
                ManualToken = string.Empty;
                StatusText = "Токен сохранён в DPAPI. Нажмите «Проверить токен».";
                OnPropertyChanged("IsAuthorized");
                OnPropertyChanged("TokenStatus");
            }
            catch (Exception ex)
            {
                ManualToken = string.Empty;
                StatusText = "Не удалось сохранить токен: " + ex.Message;
                logger.Error(StatusText);
            }
        }

        private void ClearToken()
        {
            try
            {
                mediaService.ClearToken();
                ManualToken = string.Empty;
                StatusText = "Токен удалён.";
                OnPropertyChanged("IsAuthorized");
                OnPropertyChanged("TokenStatus");
            }
            catch (Exception ex)
            {
                StatusText = "Не удалось удалить токен: " + ex.Message;
                logger.Error(StatusText);
            }
        }

        private void OpenVerificationPage(string url, string userCode)
        {
            dispatcher.Invoke(new Action(() =>
            {
                StatusText = "В браузере введите код: " + userCode;
                using (Process process = Process.Start(new ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                }))
                {
                    if (process == null)
                    {
                        throw new InvalidOperationException("Системный браузер не открыл страницу входа.");
                    }
                }
            }));
        }

        private void OnTokenStatusChanged(object sender, EventArgs e)
        {
            if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished) return;
            if (dispatcher.CheckAccess())
            {
                OnPropertyChanged("TokenStatus");
                OnPropertyChanged("IsAuthorized");
            }
            else
            {
                dispatcher.BeginInvoke(new Action(() =>
                {
                    OnPropertyChanged("TokenStatus");
                    OnPropertyChanged("IsAuthorized");
                }));
            }
        }
    }
}
