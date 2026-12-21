using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Services;

namespace Hub7.UI.ViewModels
{
    public sealed class VpnWindowViewModel : ObservableObject
    {
        private readonly ConfigService configService;
        private readonly VpnConfigStore configStore;
        private readonly IVpnProvider vpnProvider;
        private readonly ILogger logger;
        private readonly Dispatcher dispatcher;
        private readonly Action<Hub7Config> configChanged;
        private Hub7Config config;
        private VpnConfig selectedConfig;
        private VpnConfig editingConfig;
        private AppEntry selectedApp;
        private VpnConfig ruleConfig;
        private string configName;
        private string configText;
        private string errorMessage;
        private string statusText;
        private bool ruleEnabled;
        private bool isBusy;
        private string wireGuardExePath;

        public VpnWindowViewModel(
            Hub7Config config,
            ConfigService configService,
            VpnConfigStore configStore,
            IVpnProvider vpnProvider,
            ILogger logger,
            Action<Hub7Config> configChanged)
        {
            this.config = config ?? throw new ArgumentNullException("config");
            this.configService = configService ?? throw new ArgumentNullException("configService");
            this.configStore = configStore ?? throw new ArgumentNullException("configStore");
            this.vpnProvider = vpnProvider ?? throw new ArgumentNullException("vpnProvider");
            this.logger = logger ?? new NullLogger();
            this.configChanged = configChanged;
            dispatcher = Dispatcher.CurrentDispatcher;

            VpnConfigs = new ObservableCollection<VpnConfig>();
            Apps = new ObservableCollection<AppEntry>();
            SaveCommand = new RelayCommand(_ => Save());
            DeleteCommand = new RelayCommand(_ => Delete(), _ => selectedConfig != null);
            NewCommand = new RelayCommand(_ => BeginNew(string.Empty, string.Empty));
            ConnectCommand = new RelayCommand(
                _ => Connect(),
                _ => selectedConfig != null && !string.IsNullOrWhiteSpace(selectedConfig.FilePath) && !isBusy);
            DisconnectCommand = new RelayCommand(_ => Disconnect(), _ => !isBusy);
            PingCommand = new RelayCommand(_ => Ping(), _ => selectedConfig != null && !isBusy);
            SaveRuleCommand = new RelayCommand(_ => SaveRule(), _ => selectedApp != null);
            RefreshCommand = new RelayCommand(_ => RefreshStatus());
            SaveSettingsCommand = new RelayCommand(_ => SaveSettings());

            ReloadConfig(config);
            RefreshStatus();
        }

        public ObservableCollection<VpnConfig> VpnConfigs { get; private set; }

        public ObservableCollection<AppEntry> Apps { get; private set; }

        public ICommand SaveCommand { get; private set; }

        public ICommand DeleteCommand { get; private set; }

        public ICommand NewCommand { get; private set; }

        public ICommand ConnectCommand { get; private set; }

        public ICommand DisconnectCommand { get; private set; }

        public ICommand PingCommand { get; private set; }

        public ICommand SaveRuleCommand { get; private set; }

        public ICommand RefreshCommand { get; private set; }

        public ICommand SaveSettingsCommand { get; private set; }

        public VpnConfig SelectedConfig
        {
            get { return selectedConfig; }
            set
            {
                if (SetProperty(ref selectedConfig, value))
                {
                    LoadSelectedConfig();
                    CommandManager.InvalidateRequerySuggested();
                }
            }
        }

        public AppEntry SelectedApp
        {
            get { return selectedApp; }
            set
            {
                if (SetProperty(ref selectedApp, value))
                {
                    LoadRule();
                    CommandManager.InvalidateRequerySuggested();
                }
            }
        }

        public VpnConfig RuleConfig
        {
            get { return ruleConfig; }
            set { SetProperty(ref ruleConfig, value); }
        }

        public string ConfigName
        {
            get { return configName; }
            set { SetProperty(ref configName, value); }
        }

        public string ConfigText
        {
            get { return configText; }
            set { SetProperty(ref configText, value); }
        }

        public string ErrorMessage
        {
            get { return errorMessage; }
            private set { SetProperty(ref errorMessage, value); }
        }

        public string StatusText
        {
            get { return statusText; }
            private set { SetProperty(ref statusText, value); }
        }

        public bool RuleEnabled
        {
            get { return ruleEnabled; }
            set { SetProperty(ref ruleEnabled, value); }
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

        public string WireGuardExePath
        {
            get { return wireGuardExePath; }
            set { SetProperty(ref wireGuardExePath, value); }
        }

        public void BeginNew(string name, string text)
        {
            SelectedConfig = null;
            editingConfig = config.VpnConfigs.FirstOrDefault(candidate =>
                candidate != null &&
                string.Equals(candidate.Id, "vpn-main", StringComparison.OrdinalIgnoreCase) &&
                string.IsNullOrWhiteSpace(candidate.FilePath));
            if (editingConfig == null)
            {
                editingConfig = new VpnConfig
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Type = VpnType.WireGuard
                };
            }

            ConfigName = string.IsNullOrWhiteSpace(name)
                ? (editingConfig.Name ?? string.Empty)
                : name;
            ConfigText = text ?? string.Empty;
            ErrorMessage = string.Empty;
        }

        public void LoadFile(string path)
        {
            try
            {
                string text = File.ReadAllText(path);
                BeginNew(Path.GetFileNameWithoutExtension(path), text);
            }
            catch (Exception ex)
            {
                ErrorMessage = "Не удалось прочитать файл конфигурации: " + ex.Message;
            }
        }

        public void ReloadConfig(Hub7Config updatedConfig)
        {
            config = updatedConfig ?? throw new ArgumentNullException("updatedConfig");
            WireGuardExePath = config.Settings.WireGuardExePath;
            VpnConfigs.Clear();
            foreach (VpnConfig vpn in config.VpnConfigs ?? new System.Collections.Generic.List<VpnConfig>())
            {
                if (vpn != null)
                {
                    VpnConfigs.Add(vpn);
                }
            }

            Apps.Clear();
            foreach (AppEntry app in config.Apps ?? new System.Collections.Generic.List<AppEntry>())
            {
                if (app != null)
                {
                    Apps.Add(app);
                }
            }

            if (selectedConfig != null)
            {
                SelectedConfig = VpnConfigs.FirstOrDefault(item =>
                    string.Equals(item.Id, selectedConfig.Id, StringComparison.OrdinalIgnoreCase));
            }

            if (selectedApp != null)
            {
                SelectedApp = Apps.FirstOrDefault(item =>
                    string.Equals(item.Id, selectedApp.Id, StringComparison.OrdinalIgnoreCase));
            }
        }

        private void LoadSelectedConfig()
        {
            ErrorMessage = string.Empty;
            if (selectedConfig == null)
            {
                return;
            }

            editingConfig = selectedConfig;
            ConfigName = selectedConfig.Name ?? string.Empty;
            try
            {
                ConfigText = configStore.Load(selectedConfig.Id);
            }
            catch (FileNotFoundException)
            {
                ConfigText = string.Empty;
                ErrorMessage = "Для этой записи ещё нет файла .conf. Вставьте конфигурацию и сохраните.";
            }

            LoadRule();
        }

        private void Save()
        {
            try
            {
                if (editingConfig == null)
                {
                    BeginNew(string.Empty, string.Empty);
                }

                editingConfig.Name = ConfigName;
                configStore.Save(editingConfig, ConfigText);
                config = configService.Load();
                if (configChanged != null)
                {
                    configChanged(config);
                }

                string savedId = editingConfig.Id;
                ReloadConfig(config);
                SelectedConfig = VpnConfigs.FirstOrDefault(item =>
                    string.Equals(item.Id, savedId, StringComparison.OrdinalIgnoreCase));
                ErrorMessage = string.Empty;
            }
            catch (Exception ex)
            {
                ErrorMessage = ex.Message;
                logger.Warn("Не удалось сохранить VPN-конфигурацию: " + ex.Message);
            }
        }

        private void Delete()
        {
            if (selectedConfig == null)
            {
                return;
            }

            VpnStatus current = vpnProvider.GetStatus();
            if (current != null &&
                string.Equals(current.ConfigId, selectedConfig.Id, StringComparison.OrdinalIgnoreCase) &&
                current.IsConnected)
            {
                ErrorMessage = "Сначала отключите активную VPN-конфигурацию.";
                return;
            }

            try
            {
                configStore.Delete(selectedConfig.Id);
                config = configService.Load();
                if (configChanged != null)
                {
                    configChanged(config);
                }

                SelectedConfig = null;
                ReloadConfig(config);
                BeginNew(string.Empty, string.Empty);
                ErrorMessage = string.Empty;
            }
            catch (Exception ex)
            {
                ErrorMessage = ex.Message;
                logger.Warn("Не удалось удалить VPN-конфигурацию: " + ex.Message);
            }
        }

        private void Connect()
        {
            if (selectedConfig == null)
            {
                return;
            }

            RunProviderOperation(
                () => vpnProvider.ConnectAsync(selectedConfig, CancellationToken.None),
                "Подключение");
        }

        private void Disconnect()
        {
            RunProviderOperation(
                () => vpnProvider.DisconnectAsync(CancellationToken.None),
                "Отключение");
        }

        private void Ping()
        {
            string host = GetEndpointHost(selectedConfig == null ? null : selectedConfig.Endpoint);
            if (string.IsNullOrWhiteSpace(host))
            {
                ErrorMessage = "В выбранной конфигурации не указан Endpoint.";
                return;
            }

            IsBusy = true;
            Task<int?> task;
            try
            {
                task = vpnProvider.PingAsync(host, CancellationToken.None);
            }
            catch (Exception ex)
            {
                IsBusy = false;
                ErrorMessage = "Ошибка проверки ping: " + ex.Message;
                return;
            }

            task.ContinueWith(completed => dispatcher.BeginInvoke(new Action(() =>
            {
                IsBusy = false;
                if (completed.IsFaulted)
                {
                    ErrorMessage = "Ошибка проверки ping: " +
                                   completed.Exception.GetBaseException().Message;
                }
                else if (completed.Status == TaskStatus.RanToCompletion)
                {
                    ErrorMessage = completed.Result.HasValue
                        ? "Ping Endpoint: " + completed.Result.Value + " мс."
                        : "Endpoint не ответил на ping.";
                    RefreshStatus();
                }
            })), TaskScheduler.Default);
        }

        private void SaveRule()
        {
            if (selectedApp == null)
            {
                return;
            }

            if (ruleEnabled && (ruleConfig == null || string.IsNullOrWhiteSpace(ruleConfig.FilePath)))
            {
                ErrorMessage = "Сначала сохраните VPN-конфигурацию, затем выберите её для правила.";
                return;
            }

            VpnRule existing = config.VpnRules.FirstOrDefault(rule =>
                rule != null &&
                string.Equals(rule.AppId, selectedApp.Id, StringComparison.OrdinalIgnoreCase));
            if (existing == null)
            {
                existing = new VpnRule { AppId = selectedApp.Id };
                config.VpnRules.Add(existing);
            }

            existing.Enabled = ruleEnabled;
            existing.VpnConfigId = ruleConfig == null ? null : ruleConfig.Id;
            try
            {
                configService.Save(config);
                config = configService.Load();
                if (configChanged != null)
                {
                    configChanged(config);
                }

                ErrorMessage = string.Empty;
            }
            catch (Exception ex)
            {
                ErrorMessage = ex.Message;
                logger.Warn("Не удалось сохранить VPN-правило: " + ex.Message);
            }
        }

        private void SaveSettings()
        {
            try
            {
                if (string.IsNullOrWhiteSpace(WireGuardExePath))
                {
                    throw new InvalidOperationException("Укажите путь к wireguard.exe.");
                }

                config.Settings.WireGuardExePath = WireGuardExePath;
                configService.Save(config);
                config = configService.Load();
                WireGuardExePath = config.Settings.WireGuardExePath;
                if (configChanged != null)
                {
                    configChanged(config);
                }

                ErrorMessage = string.Empty;
            }
            catch (Exception ex)
            {
                ErrorMessage = ex.Message;
                logger.Warn("Не удалось сохранить путь WireGuard: " + ex.Message);
            }
        }

        private void LoadRule()
        {
            VpnRule rule = selectedApp == null
                ? null
                : config.VpnRules.FirstOrDefault(candidate => candidate != null &&
                    string.Equals(candidate.AppId, selectedApp.Id, StringComparison.OrdinalIgnoreCase));
            RuleEnabled = rule != null && rule.Enabled;
            RuleConfig = rule == null
                ? VpnConfigs.FirstOrDefault()
                : VpnConfigs.FirstOrDefault(candidate =>
                    string.Equals(candidate.Id, rule.VpnConfigId, StringComparison.OrdinalIgnoreCase));
        }

        private void RunProviderOperation(Func<Task<bool>> operation, string description)
        {
            IsBusy = true;
            Task<bool> task;
            try
            {
                task = operation();
            }
            catch (Exception ex)
            {
                IsBusy = false;
                ErrorMessage = description + ": " + ex.Message;
                return;
            }

            task.ContinueWith(completed => dispatcher.BeginInvoke(new Action(() =>
            {
                IsBusy = false;
                RefreshStatus();
                if (completed.IsFaulted)
                {
                    ErrorMessage = description + ": " +
                                   completed.Exception.GetBaseException().Message;
                    logger.Error(ErrorMessage);
                }
                else if (completed.Status == TaskStatus.RanToCompletion && !completed.Result)
                {
                    VpnStatus current = vpnProvider.GetStatus();
                    ErrorMessage = current == null || string.IsNullOrWhiteSpace(current.ErrorMessage)
                        ? description + " не выполнено."
                        : current.ErrorMessage;
                }
                else
                {
                    ErrorMessage = string.Empty;
                }
            })), TaskScheduler.Default);
        }

        private void RefreshStatus()
        {
            Task.Run(() => vpnProvider.GetStatus()).ContinueWith(task =>
            {
                if (task.IsFaulted)
                {
                    dispatcher.BeginInvoke(new Action(() =>
                    {
                        StatusText = "VPN: ошибка проверки состояния";
                    }));
                    return;
                }

                VpnStatus current = task.Result;
                dispatcher.BeginInvoke(new Action(() =>
                {
                    if (current == null)
                    {
                        StatusText = "VPN: состояние неизвестно";
                    }
                    else if (current.IsConnected)
                    {
                        StatusText = "VPN: подключён — " + current.ConfigName +
                                     (current.ConnectedSince.HasValue
                                         ? " с " + current.ConnectedSince.Value.ToString("HH:mm:ss")
                                         : string.Empty) +
                                     (current.LastPingMs.HasValue
                                         ? " · ping " + current.LastPingMs.Value + " мс"
                                         : string.Empty);
                    }
                    else if (current.State == VpnConnectionState.Error)
                    {
                        StatusText = "VPN: ошибка — " + current.ErrorMessage;
                    }
                    else
                    {
                        StatusText = "VPN: выключен";
                    }
                }));
            }, TaskScheduler.Default);
        }

        private static string GetEndpointHost(string endpoint)
        {
            if (string.IsNullOrWhiteSpace(endpoint))
            {
                return null;
            }

            string value = endpoint.Trim();
            if (value.StartsWith("[", StringComparison.Ordinal))
            {
                int closingBracket = value.IndexOf(']');
                return closingBracket > 1 ? value.Substring(1, closingBracket - 1) : null;
            }

            int colon = value.LastIndexOf(':');
            string host = colon > 0 ? value.Substring(0, colon) : value;
            IPAddress address;
            return IPAddress.TryParse(host, out address) ||
                   Uri.CheckHostName(host) == UriHostNameType.Dns
                ? host
                : null;
        }
    }
}
