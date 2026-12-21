using System;
using System.Collections.Generic;
using System.Linq;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Services;

namespace Hub7.UI.ViewModels
{
    /// <summary>Модель представления главного окна Hub7.</summary>
    public sealed class MainViewModel : ObservableObject, IDisposable
    {
        private readonly IProcessService processService;
        private readonly IconService iconService;
        private readonly IModeService modeService;
        private readonly IHotkeyService hotkeyService;
        private readonly ConfigService configService;
        private readonly AutostartService autostartService;
        private readonly IVpnProvider vpnProvider;
        private readonly IMediaService mediaService;
        private readonly ILogger logger;
        private readonly Dispatcher dispatcher;
        private readonly DispatcherTimer refreshTimer;
        private readonly HashSet<string> registeredModeHotkeys =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private Hub7Config config;
        private bool startWithWindows;
        private string autostartStatus;
        private string vpnStatusText = "VPN: выключен";
        private bool vpnStatusRefreshPending;
        private bool vpnConnected;
        private bool mediaStatusRefreshPending;
        private DateTime lastMediaRefresh = DateTime.MinValue;
        private string nowPlayingText = "Сейчас играет: состояние неизвестно";
        private bool? mediaIsPlaying;

        public MainViewModel(
            Hub7Config config,
            IProcessService processService,
            IconService iconService,
            IModeService modeService,
            IHotkeyService hotkeyService,
            ConfigService configService,
            ILogger logger,
            AutostartService autostartService = null,
            IVpnProvider vpnProvider = null,
            IMediaService mediaService = null)
        {
            this.config = config ?? throw new ArgumentNullException("config");
            this.processService = processService ?? throw new ArgumentNullException("processService");
            this.iconService = iconService ?? throw new ArgumentNullException("iconService");
            this.modeService = modeService ?? throw new ArgumentNullException("modeService");
            this.hotkeyService = hotkeyService ?? throw new ArgumentNullException("hotkeyService");
            this.configService = configService ?? throw new ArgumentNullException("configService");
            this.logger = logger ?? new NullLogger();
            this.autostartService = autostartService;
            this.vpnProvider = vpnProvider;
            this.mediaService = mediaService;
            dispatcher = Dispatcher.CurrentDispatcher;

            Tiles = new ObservableCollection<AppTileViewModel>();
            Modes = new ObservableCollection<ModeViewModel>();
            RefreshCommand = new RelayCommand(_ => Refresh());
            ExecuteModeCommand = new RelayCommand(parameter => ExecuteMode(parameter as ModeViewModel));
            OpenModeEditorCommand = new RelayCommand(_ => RaiseOpenModeEditorRequested());
            OpenVpnWindowCommand = new RelayCommand(_ => RaiseOpenVpnWindowRequested());
            ToggleVpnCommand = new RelayCommand(_ => ToggleVpn());
            OpenYandexMusicSettingsCommand = new RelayCommand(_ => RaiseOpenYandexMusicWindowRequested());
            OpenMinecraftWindowCommand = new RelayCommand(_ => RaiseOpenMinecraftWindowRequested());
            OpenPluginsWindowCommand = new RelayCommand(_ => RaiseOpenPluginsWindowRequested());
            PlayMusicCommand = new RelayCommand(_ => RunMediaCommand(
                () => this.mediaService.PlayAsync(CancellationToken.None),
                "play"));
            PauseMusicCommand = new RelayCommand(_ => RunMediaCommand(
                () => this.mediaService.PauseAsync(CancellationToken.None),
                "pause"));
            NextTrackCommand = new RelayCommand(_ => RunMediaCommand(
                () => this.mediaService.NextAsync(CancellationToken.None),
                "next"));
            PreviousTrackCommand = new RelayCommand(_ => RunMediaCommand(
                () => this.mediaService.PrevAsync(CancellationToken.None),
                "prev"));

            foreach (AppEntry app in this.config.Apps)
            {
                Tiles.Add(new AppTileViewModel(app, this.processService, this.iconService));
            }

            CreateModeViewModels();
            RegisterModeHotkeys();
            startWithWindows = ReadAutostartState();

            refreshTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(2)
            };
            refreshTimer.Tick += OnRefreshTick;
        }

        public event EventHandler OpenModeEditorRequested;

        public event EventHandler OpenVpnWindowRequested;

        public event EventHandler OpenYandexMusicWindowRequested;

        public event EventHandler OpenMinecraftWindowRequested;

        public event EventHandler OpenPluginsWindowRequested;

        public event Action<ModeExecutionResult> ModeExecutionCompleted;

        public event Action<Hub7Config> ConfigReloaded;

        public ObservableCollection<AppTileViewModel> Tiles { get; private set; }

        public ObservableCollection<ModeViewModel> Modes { get; private set; }

        public ICommand RefreshCommand { get; private set; }

        public ICommand ExecuteModeCommand { get; private set; }

        public ICommand OpenModeEditorCommand { get; private set; }

        public ICommand OpenVpnWindowCommand { get; private set; }

        public ICommand ToggleVpnCommand { get; private set; }

        public ICommand OpenYandexMusicSettingsCommand { get; private set; }

        public ICommand OpenMinecraftWindowCommand { get; private set; }

        public ICommand OpenPluginsWindowCommand { get; private set; }

        public ICommand PlayMusicCommand { get; private set; }

        public ICommand PauseMusicCommand { get; private set; }

        public ICommand NextTrackCommand { get; private set; }

        public ICommand PreviousTrackCommand { get; private set; }

        public string NowPlayingText
        {
            get { return nowPlayingText; }
            private set { SetProperty(ref nowPlayingText, value); }
        }

        public bool? MediaIsPlaying
        {
            get { return mediaIsPlaying; }
            private set { SetProperty(ref mediaIsPlaying, value); }
        }

        public bool MediaIsAuthorized
        {
            get { return mediaService != null && mediaService.IsAuthorized; }
        }

        public string VpnStatusText
        {
            get { return vpnStatusText; }
            private set { SetProperty(ref vpnStatusText, value); }
        }

        public bool VpnConnected
        {
            get { return vpnConnected; }
            private set { SetProperty(ref vpnConnected, value); }
        }

        public bool StartWithWindows
        {
            get { return startWithWindows; }
            set
            {
                bool previous = startWithWindows;
                if (!SetProperty(ref startWithWindows, value))
                {
                    return;
                }

                if (autostartService == null)
                {
                    config.Settings.StartWithWindows = value;
                    return;
                }

                try
                {
                    autostartService.SetEnabled(value);
                    config.Settings.StartWithWindows = value;
                    configService.Save(config);
                    AutostartStatus = string.Empty;
                }
                catch (Exception ex)
                {
                    config.Settings.StartWithWindows = previous;
                    try
                    {
                        autostartService.SetEnabled(previous);
                    }
                    catch (Exception rollbackException)
                    {
                        logger.Error("Не удалось восстановить автозапуск: " + rollbackException.Message);
                    }

                    SetProperty(ref startWithWindows, previous, "StartWithWindows");
                    AutostartStatus = "Не удалось изменить автозапуск: " + ex.Message;
                    logger.Error(AutostartStatus);
                }
            }
        }

        public string AutostartStatus
        {
            get { return autostartStatus; }
            private set { SetProperty(ref autostartStatus, value); }
        }

        public ModeEditorViewModel CreateModeEditorViewModel()
        {
            return new ModeEditorViewModel(config, configService, logger);
        }

        public void ReloadModes(Hub7Config updatedConfig)
        {
            config = updatedConfig ?? throw new ArgumentNullException("updatedConfig");
            modeService.UpdateConfig(config);
            CreateModeViewModels();
            RegisterModeHotkeys();
            Action<Hub7Config> handler = ConfigReloaded;
            if (handler != null)
            {
                handler(config);
            }
        }

        public void Start()
        {
            refreshTimer.Start();
            RefreshMediaState(true);
        }

        public void Stop()
        {
            refreshTimer.Stop();
        }

        public void Dispose()
        {
            refreshTimer.Stop();
            refreshTimer.Tick -= OnRefreshTick;
            hotkeyService.Dispose();
        }

        public void Refresh()
        {
            foreach (AppTileViewModel tile in Tiles)
            {
                tile.Refresh();
            }

            RefreshVpnStatusAsync();
            RefreshMediaState(false);
        }

        public void ExecuteMode(Mode mode)
        {
            if (mode == null)
            {
                return;
            }

            foreach (ModeViewModel modeViewModel in Modes)
            {
                if (string.Equals(modeViewModel.Id, mode.Id, StringComparison.OrdinalIgnoreCase))
                {
                    ExecuteMode(modeViewModel);
                    return;
                }
            }
        }

        private void ExecuteMode(ModeViewModel modeViewModel)
        {
            if (modeViewModel == null || modeViewModel.IsActive)
            {
                return;
            }

            Mode mode = FindMode(modeViewModel.Id);
            if (mode == null)
            {
                logger.Warn("Режим \"" + modeViewModel.Id + "\" больше не существует.");
                return;
            }

            modeViewModel.IsActive = true;
            Task<ModeExecutionResult> execution;
            try
            {
                execution = modeService.ExecuteAsync(mode, CancellationToken.None);
            }
            catch (Exception ex)
            {
                modeViewModel.IsActive = false;
                logger.Error("Не удалось выполнить режим \"" + mode.Name + "\": " + ex.Message);
                RaiseModeExecutionCompleted(new ModeExecutionResult
                {
                    ModeId = mode.Id,
                    Success = false,
                    Actions =
                    {
                        new ActionReport { Success = false, Message = ex.Message }
                    }
                });
                return;
            }

            execution.ContinueWith(task =>
            {
                dispatcher.BeginInvoke(new Action(() =>
                {
                    modeViewModel.IsActive = false;
                    if (task.IsFaulted)
                    {
                        Exception exception = task.Exception.GetBaseException();
                        logger.Error("Ошибка выполнения режима \"" + mode.Name + "\": " + exception.Message);
                        RaiseModeExecutionCompleted(new ModeExecutionResult
                        {
                            ModeId = mode.Id,
                            Success = false,
                            Actions =
                            {
                                new ActionReport { Success = false, Message = exception.Message }
                            }
                        });
                    }
                    else if (task.Status == TaskStatus.RanToCompletion)
                    {
                        ModeExecutionResult result = task.Result;
                        foreach (ActionReport report in result.Actions)
                        {
                            string message = "Режим \"" + mode.Name + "\", " +
                                             report.ActionType + ": " + report.Message;
                            if (report.Success)
                            {
                                logger.Info(message);
                            }
                            else
                            {
                                logger.Warn(message);
                            }
                        }

                        RaiseModeExecutionCompleted(result);
                    }
                }));
            }, TaskScheduler.Default);
        }

        private bool ReadAutostartState()
        {
            if (autostartService == null)
            {
                return config.Settings.StartWithWindows;
            }

            try
            {
                return autostartService.IsEnabled;
            }
            catch (Exception ex)
            {
                AutostartStatus = "Не удалось проверить автозапуск: " + ex.Message;
                logger.Error(AutostartStatus);
                return config.Settings.StartWithWindows;
            }
        }

        private Mode FindMode(string id)
        {
            foreach (Mode mode in config.Modes)
            {
                if (mode != null && string.Equals(mode.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return mode;
                }
            }

            return null;
        }

        private void CreateModeViewModels()
        {
            Modes.Clear();
            foreach (Mode mode in config.Modes)
            {
                if (mode != null)
                {
                    Modes.Add(new ModeViewModel(mode, ExecuteMode));
                }
            }
        }

        private void RegisterModeHotkeys()
        {
            foreach (string id in registeredModeHotkeys)
            {
                hotkeyService.Unregister(id);
            }

            registeredModeHotkeys.Clear();
            foreach (ModeViewModel mode in Modes)
            {
                if (hotkeyService.Register(mode.Id, mode.Hotkey, () => ExecuteMode(mode)))
                {
                    registeredModeHotkeys.Add(mode.Id);
                }
            }
        }

        private void RaiseModeExecutionCompleted(ModeExecutionResult result)
        {
            Action<ModeExecutionResult> handler = ModeExecutionCompleted;
            if (handler != null)
            {
                handler(result);
            }
        }

        private void RaiseOpenModeEditorRequested()
        {
            EventHandler handler = OpenModeEditorRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void RaiseOpenVpnWindowRequested()
        {
            EventHandler handler = OpenVpnWindowRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void RaiseOpenYandexMusicWindowRequested()
        {
            EventHandler handler = OpenYandexMusicWindowRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void RaiseOpenMinecraftWindowRequested()
        {
            EventHandler handler = OpenMinecraftWindowRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void RaiseOpenPluginsWindowRequested()
        {
            EventHandler handler = OpenPluginsWindowRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void RunMediaCommand(Func<Task<bool>> operation, string command)
        {
            if (mediaService == null)
            {
                NowPlayingText = "Сейчас играет: медиасервис не настроен";
                return;
            }

            Task<bool> task;
            try
            {
                task = operation();
            }
            catch (Exception ex)
            {
                logger.Warn("Команда музыки \"" + command + "\" не выполнена: " + ex.Message);
                NowPlayingText = "Музыка: " + ex.Message;
                return;
            }

            task.ContinueWith(completed => dispatcher.BeginInvoke(new Action(() =>
            {
                if (completed.IsFaulted)
                {
                    string message = completed.Exception.GetBaseException().Message;
                    logger.Warn("Команда музыки \"" + command + "\" завершилась с ошибкой: " + message);
                    NowPlayingText = "Музыка: " + message;
                }
                else if (completed.Status == TaskStatus.RanToCompletion && !completed.Result)
                {
                    logger.Warn("Команда музыки \"" + command + "\" не выполнена.");
                    NowPlayingText = "Музыка: команда не выполнена";
                }

                RefreshMediaState(true);
            })), TaskScheduler.Default);
        }

        private void RefreshMediaState(bool force)
        {
            if (mediaService == null || mediaStatusRefreshPending ||
                (!force && DateTime.UtcNow - lastMediaRefresh < TimeSpan.FromSeconds(20)))
            {
                return;
            }

            mediaStatusRefreshPending = true;
            lastMediaRefresh = DateTime.UtcNow;
            Task.Run(async () => await mediaService.GetStateAsync(CancellationToken.None)
                .ConfigureAwait(false))
                .ContinueWith(task =>
                {
                    if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
                    {
                        return;
                    }

                    dispatcher.BeginInvoke(new Action(() =>
                    {
                        mediaStatusRefreshPending = false;
                        if (task.IsFaulted)
                        {
                            string message = task.Exception.GetBaseException().Message;
                            logger.Warn("Не удалось обновить состояние музыки: " + message);
                            NowPlayingText = "Музыка: " + message;
                            return;
                        }

                        MediaState state = task.Result;
                        MediaIsPlaying = state == null ? null : state.IsPlaying;
                        if (state != null && !string.IsNullOrWhiteSpace(state.TrackTitle))
                        {
                            NowPlayingText = string.IsNullOrWhiteSpace(state.Artist)
                                ? "Сейчас играет: " + state.TrackTitle
                                : "Сейчас играет: " + state.TrackTitle + " — " + state.Artist;
                        }
                        else if (state != null && !string.IsNullOrWhiteSpace(state.StatusMessage))
                        {
                            NowPlayingText = "Сейчас играет: " + state.StatusMessage;
                        }
                        else
                        {
                            NowPlayingText = "Сейчас играет: нет активного трека";
                        }

                        OnPropertyChanged("MediaIsAuthorized");
                    }));
                }, TaskScheduler.Default);
        }

        private void ToggleVpn()
        {
            if (vpnProvider == null)
            {
                VpnStatusText = "VPN: провайдер не настроен";
                return;
            }

            VpnConfig[] configs = (config.VpnConfigs ?? new List<VpnConfig>())
                .Where(candidate => candidate != null)
                .ToArray();
            Task.Run(async () =>
            {
                VpnStatus current = vpnProvider.GetStatus();
                if (current != null && current.IsConnected)
                {
                    return await vpnProvider.DisconnectAsync(CancellationToken.None)
                        .ConfigureAwait(false);
                }

                VpnConfig firstConfig = configs.FirstOrDefault(candidate =>
                    !string.IsNullOrWhiteSpace(candidate.FilePath));
                return firstConfig != null &&
                       await vpnProvider.ConnectAsync(firstConfig, CancellationToken.None)
                           .ConfigureAwait(false);
            }).ContinueWith(task => dispatcher.BeginInvoke(new Action(() =>
            {
                if (task.IsFaulted)
                {
                    VpnStatusText = "VPN: ошибка — " + task.Exception.GetBaseException().Message;
                    logger.Error(VpnStatusText);
                }
                else if (task.Status == TaskStatus.RanToCompletion && !task.Result)
                {
                    VpnStatus current = vpnProvider.GetStatus();
                    VpnStatusText = current != null && !string.IsNullOrWhiteSpace(current.ErrorMessage)
                        ? "VPN: ошибка — " + current.ErrorMessage
                        : "VPN: выключен";
                }

                RefreshVpnStatusAsync();
            })), TaskScheduler.Default);
        }

        private void RefreshVpnStatusAsync()
        {
            if (vpnProvider == null || vpnStatusRefreshPending)
            {
                return;
            }

            vpnStatusRefreshPending = true;
            Task.Run(() => vpnProvider.GetStatus()).ContinueWith(task =>
            {
                if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished)
                {
                    return;
                }

                dispatcher.BeginInvoke(new Action(() =>
                {
                    vpnStatusRefreshPending = false;
                    if (task.IsFaulted)
                    {
                        VpnStatusText = "VPN: ошибка проверки состояния";
                        VpnConnected = false;
                        logger.Warn("Не удалось обновить состояние VPN: " +
                                    task.Exception.GetBaseException().Message);
                        return;
                    }

                    VpnStatus current = task.Result;
                    if (current == null)
                    {
                        VpnConnected = false;
                        VpnStatusText = "VPN: состояние неизвестно";
                    }
                    else if (current.IsConnected)
                    {
                        VpnConnected = true;
                        VpnStatusText = "VPN: подключён (" + current.ConfigName + ")";
                    }
                    else if (current.State == VpnConnectionState.Error)
                    {
                        VpnConnected = false;
                        VpnStatusText = "VPN: ошибка — " + current.ErrorMessage;
                    }
                    else
                    {
                        VpnConnected = false;
                        VpnStatusText = "VPN: выключен";
                    }
                }));
            }, TaskScheduler.Default);
        }

        private void OnRefreshTick(object sender, EventArgs e)
        {
            Refresh();
        }
    }
}
