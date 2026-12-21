using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Threading;
using System.Drawing;
using System.Windows.Forms;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Plugins;

namespace Hub7.UI.Services
{
    /// <summary>Управляет значком Hub7 в системном трее и его меню.</summary>
    public sealed class TrayService : IDisposable
    {
        private readonly NotifyIcon notifyIcon;
        private readonly Icon trayIcon;
        private readonly bool ownsTrayIcon;
        private readonly ContextMenuStrip contextMenu;
        private readonly ToolStripMenuItem modesMenu;
        private ToolStripMenuItem vpnMenu;
        private readonly ToolStripMenuItem notificationsMenuItem;
        private readonly IVpnProvider vpnProvider;
        private readonly IMediaService mediaService;
        private readonly Action<Mode> executeMode;
        private readonly MainWindow mainWindow;
        private readonly Action exitApplication;
        private readonly Action openClipboardHistory;
        private readonly Action openVpnManager;
        private readonly Action openMusicSettings;
        private readonly ILogger logger;
        private readonly Dispatcher dispatcher;
        private ToolStripMenuItem musicStatusItem;
        private ToolStripMenuItem pluginsMenu;
        private bool notificationsPaused;
        private bool disposed;
        private Hub7Config config;

        public TrayService(
            Hub7Config config,
            IVpnProvider vpnProvider,
            IMediaService mediaService,
            MainWindow mainWindow,
            Action<Mode> executeMode,
            Action exitApplication,
            ILogger logger,
            Action openClipboardHistory = null,
            Action openVpnManager = null,
            Action openMusicSettings = null)
        {
            this.config = config ?? throw new ArgumentNullException("config");
            this.vpnProvider = vpnProvider ?? throw new ArgumentNullException("vpnProvider");
            this.mediaService = mediaService ?? throw new ArgumentNullException("mediaService");
            this.mainWindow = mainWindow ?? throw new ArgumentNullException("mainWindow");
            this.executeMode = executeMode ?? throw new ArgumentNullException("executeMode");
            this.exitApplication = exitApplication ?? throw new ArgumentNullException("exitApplication");
            this.openClipboardHistory = openClipboardHistory;
            this.openVpnManager = openVpnManager;
            this.openMusicSettings = openMusicSettings;
            this.logger = logger ?? new NullLogger();
            dispatcher = Dispatcher.CurrentDispatcher;

            contextMenu = new ContextMenuStrip();
            contextMenu.BackColor = Color.FromArgb(37, 42, 49);
            contextMenu.ForeColor = Color.FromArgb(230, 233, 239);
            contextMenu.Font = new Font("Segoe UI", 9F);
            contextMenu.Renderer = new ToolStripProfessionalRenderer(new Hub7MenuColorTable());
            modesMenu = new ToolStripMenuItem("Режимы");
            notificationsMenuItem = new ToolStripMenuItem("Пауза уведомлений")
            {
                CheckOnClick = true
            };
            notificationsMenuItem.CheckedChanged += OnNotificationsPauseChanged;

            BuildMenu();
            Assembly entryAssembly = Assembly.GetEntryAssembly();
            trayIcon = entryAssembly == null
                ? null
                : Icon.ExtractAssociatedIcon(entryAssembly.Location);
            if (trayIcon == null)
            {
                trayIcon = SystemIcons.Application;
            }
            else
            {
                ownsTrayIcon = true;
            }

            notifyIcon = new NotifyIcon
            {
                Icon = trayIcon,
                Text = "Hub7 — активный режим: не выбран",
                ContextMenuStrip = contextMenu,
                Visible = true
            };
            notifyIcon.DoubleClick += OnDoubleClick;
        }

        public void UpdateConfig(Hub7Config updatedConfig)
        {
            config = updatedConfig ?? throw new ArgumentNullException("updatedConfig");
            RebuildModesMenu();
            RebuildVpnMenu();
        }

        public void UpdatePluginItems(IEnumerable<PluginTrayItem> items)
        {
            if (pluginsMenu == null) return;
            pluginsMenu.DropDownItems.Clear();
            PluginTrayItem[] snapshot = items == null
                ? new PluginTrayItem[0]
                : items.Where(item => item != null && item.OnClick != null).ToArray();
            if (snapshot.Length == 0)
            {
                pluginsMenu.DropDownItems.Add(new ToolStripMenuItem("Нет пунктов от плагинов") { Enabled = false });
                return;
            }

            foreach (PluginTrayItem pluginItem in snapshot)
            {
                PluginTrayItem capturedItem = pluginItem;
                ToolStripMenuItem menuItem = new ToolStripMenuItem(capturedItem.Title);
                menuItem.Click += (_, __) =>
                {
                    try
                    {
                        capturedItem.OnClick();
                    }
                    catch (Exception ex)
                    {
                        logger.Error("Ошибка пункта трея плагина \"" + capturedItem.Title + "\": " + ex.Message);
                        ShowErrorBalloon("Ошибка плагина: " + ex.Message);
                    }
                };
                pluginsMenu.DropDownItems.Add(menuItem);
            }
        }

        public void ShowInfoBalloon(string message)
        {
            ShowBalloon(message, ToolTipIcon.Info);
        }

        public void ShowWarningBalloon(string message)
        {
            ShowBalloon(message, ToolTipIcon.Warning);
        }

        public void ShowErrorBalloon(string message)
        {
            ShowBalloon(message, ToolTipIcon.Error);
        }

        public void OnModeExecutionCompleted(ModeExecutionResult result)
        {
            if (result == null)
            {
                return;
            }

            Mode mode = (config.Modes ?? new System.Collections.Generic.List<Mode>())
                .FirstOrDefault(candidate => candidate != null &&
                    string.Equals(candidate.Id, result.ModeId, StringComparison.OrdinalIgnoreCase));
            string modeName = mode == null ? result.ModeId : mode.Name;
            if (result.Success)
            {
                UpdateActiveModeToolTip(modeName);
                ShowInfoBalloon("Режим завершён: " + modeName);
                return;
            }

            ActionReport failedAction = (result.Actions ?? new System.Collections.Generic.List<ActionReport>())
                .FirstOrDefault(action => action != null && !action.Success);
            ShowErrorBalloon(
                "Ошибка режима " + modeName +
                (failedAction == null ? "." : ": " + failedAction.Message));
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            notifyIcon.DoubleClick -= OnDoubleClick;
            notificationsMenuItem.CheckedChanged -= OnNotificationsPauseChanged;
            notifyIcon.Visible = false;
            notifyIcon.Dispose();
            if (ownsTrayIcon)
            {
                trayIcon.Dispose();
            }

            contextMenu.Dispose();
        }

        private void BuildMenu()
        {
            ToolStripMenuItem openItem = new ToolStripMenuItem("Открыть Hub7");
            openItem.Click += (_, __) => mainWindow.ShowFromTray();

            vpnMenu = new ToolStripMenuItem("VPN");
            RebuildVpnMenu();

            ToolStripMenuItem musicMenu = new ToolStripMenuItem("Музыка");
            BuildMusicMenu(musicMenu);
            pluginsMenu = new ToolStripMenuItem("Плагины");
            UpdatePluginItems(null);

            ToolStripMenuItem exitItem = new ToolStripMenuItem("Выход");
            exitItem.Click += (_, __) => exitApplication();
            ToolStripMenuItem clipboardHistoryItem = new ToolStripMenuItem("История буфера (Ctrl+Alt+V)")
            {
                Enabled = openClipboardHistory != null
            };
            if (openClipboardHistory != null)
            {
                clipboardHistoryItem.Click += (_, __) => openClipboardHistory();
            }

            contextMenu.Items.Add(openItem);
            contextMenu.Items.Add(new ToolStripSeparator());
            contextMenu.Items.Add(modesMenu);
            contextMenu.Items.Add(vpnMenu);
            contextMenu.Items.Add(musicMenu);
            contextMenu.Items.Add(pluginsMenu);
            contextMenu.Items.Add(clipboardHistoryItem);
            contextMenu.Items.Add(notificationsMenuItem);
            contextMenu.Items.Add(new ToolStripSeparator());
            contextMenu.Items.Add(exitItem);
            RebuildModesMenu();
        }

        private void BuildMusicMenu(ToolStripMenuItem menu)
        {
            musicStatusItem = new ToolStripMenuItem("Сейчас играет: обновить")
            {
                Enabled = true
            };
            musicStatusItem.Click += (_, __) => RefreshMusicStatus();
            menu.DropDownItems.Add(musicStatusItem);
            menu.DropDownItems.Add(new ToolStripSeparator());
            AddMediaCommand(menu, "Воспроизвести", mediaService.PlayAsync);
            AddMediaCommand(menu, "Пауза", mediaService.PauseAsync);
            AddMediaCommand(menu, "Следующий трек", mediaService.NextAsync);
            AddMediaCommand(menu, "Предыдущий трек", mediaService.PrevAsync);
            menu.DropDownItems.Add(new ToolStripSeparator());

            ToolStripMenuItem settingsItem = new ToolStripMenuItem("Настройки Яндекс.Музыки…")
            {
                Enabled = openMusicSettings != null
            };
            if (openMusicSettings != null)
            {
                settingsItem.Click += (_, __) => openMusicSettings();
            }

            menu.DropDownItems.Add(settingsItem);
        }

        private void AddMediaCommand(
            ToolStripMenuItem menu,
            string label,
            Func<System.Threading.CancellationToken, Task<bool>> command)
        {
            ToolStripMenuItem item = new ToolStripMenuItem(label);
            item.Click += (_, __) => ExecuteMediaProvider(
                () => command(default(System.Threading.CancellationToken)),
                "Музыка: " + label);
            menu.DropDownItems.Add(item);
        }

        private void ExecuteMediaProvider(Func<Task<bool>> operation, string description)
        {
            Task<bool> task;
            try
            {
                task = operation();
            }
            catch (Exception ex)
            {
                logger.Warn(description + ": " + ex.Message);
                ShowWarningBalloon(description + ": " + ex.Message);
                return;
            }

            task.ContinueWith(completed =>
            {
                if (completed.IsFaulted)
                {
                    string message = description + ": " + completed.Exception.GetBaseException().Message;
                    logger.Warn(message);
                    ShowWarningBalloon(message);
                }
                else if (completed.Status == TaskStatus.RanToCompletion && !completed.Result)
                {
                    ShowWarningBalloon(description + ": команда не выполнена.");
                }

                RefreshMusicStatus();
            }, TaskScheduler.Default);
        }

        private void RefreshMusicStatus()
        {
            Task<MediaState> task;
            try
            {
                task = mediaService.GetStateAsync(default(System.Threading.CancellationToken));
            }
            catch (Exception ex)
            {
                logger.Warn("Не удалось запросить состояние музыки: " + ex.Message);
                return;
            }

            task.ContinueWith(completed =>
            {
                string text;
                if (completed.IsFaulted)
                {
                    text = "Сейчас играет: состояние недоступно";
                    logger.Warn("Не удалось запросить состояние музыки: " +
                                completed.Exception.GetBaseException().Message);
                }
                else if (completed.Status == TaskStatus.RanToCompletion &&
                         completed.Result != null &&
                         !string.IsNullOrWhiteSpace(completed.Result.TrackTitle))
                {
                    MediaState state = completed.Result;
                    text = "Сейчас играет: " + state.TrackTitle +
                           (string.IsNullOrWhiteSpace(state.Artist) ? string.Empty : " — " + state.Artist);
                }
                else
                {
                    text = "Сейчас играет: нет активного трека";
                }

                if (!dispatcher.HasShutdownStarted && !dispatcher.HasShutdownFinished)
                {
                    dispatcher.BeginInvoke(new Action(() => musicStatusItem.Text =
                        text.Length > 120 ? text.Substring(0, 117) + "..." : text));
                }
            }, TaskScheduler.Default);
        }

        private void RebuildModesMenu()
        {
            modesMenu.DropDownItems.Clear();
            Mode[] modes = (config.Modes ?? new System.Collections.Generic.List<Mode>())
                .Where(mode => mode != null)
                .ToArray();
            if (modes.Length == 0)
            {
                modesMenu.DropDownItems.Add(new ToolStripMenuItem("Нет режимов") { Enabled = false });
                return;
            }

            foreach (Mode mode in modes)
            {
                Mode capturedMode = mode;
                string label = string.IsNullOrWhiteSpace(mode.Hotkey)
                    ? mode.Name
                    : mode.Name + " (" + mode.Hotkey + ")";
                ToolStripMenuItem item = new ToolStripMenuItem(label);
                item.Click += (_, __) => executeMode(capturedMode);
                modesMenu.DropDownItems.Add(item);
            }
        }

        private void RebuildVpnMenu()
        {
            if (vpnMenu == null)
            {
                return;
            }

            vpnMenu.DropDownItems.Clear();
            VpnStatus status = vpnProvider.GetStatus();
            string statusText = status == null
                ? "Состояние неизвестно"
                : status.IsConnected
                    ? "Подключён: " + status.ConfigName
                    : status.State == VpnConnectionState.Error
                        ? "Ошибка: " + status.ErrorMessage
                        : "Выключен";
            vpnMenu.DropDownItems.Add(new ToolStripMenuItem(statusText) { Enabled = false });
            vpnMenu.DropDownItems.Add(new ToolStripSeparator());

            VpnConfig[] configs = (config.VpnConfigs ?? new System.Collections.Generic.List<VpnConfig>())
                .Where(candidate => candidate != null)
                .ToArray();
            if (configs.Length == 0)
            {
                vpnMenu.DropDownItems.Add(new ToolStripMenuItem("Нет конфигураций") { Enabled = false });
            }

            foreach (VpnConfig vpnConfig in configs)
            {
                VpnConfig capturedConfig = vpnConfig;
                ToolStripMenuItem connectItem = new ToolStripMenuItem("Подключить: " + vpnConfig.Name)
                {
                    Enabled = !string.IsNullOrWhiteSpace(vpnConfig.FilePath)
                };
                connectItem.Click += (_, __) => ExecuteProvider(
                    () => vpnProvider.ConnectAsync(
                        capturedConfig,
                        default(System.Threading.CancellationToken)),
                    "VPN: подключение");
                vpnMenu.DropDownItems.Add(connectItem);
            }

            ToolStripMenuItem disconnectItem = new ToolStripMenuItem("Отключить");
            disconnectItem.Click += (_, __) => ExecuteProvider(
                () => vpnProvider.DisconnectAsync(default(System.Threading.CancellationToken)),
                "VPN: отключение");
            vpnMenu.DropDownItems.Add(disconnectItem);
            vpnMenu.DropDownItems.Add(new ToolStripSeparator());

            ToolStripMenuItem manageItem = new ToolStripMenuItem("Конфигурации и правила…")
            {
                Enabled = openVpnManager != null
            };
            if (openVpnManager != null)
            {
                manageItem.Click += (_, __) => openVpnManager();
            }

            vpnMenu.DropDownItems.Add(manageItem);
        }

        private void ExecuteProvider(Func<Task<bool>> operation, string description)
        {
            Task<bool> task;
            try
            {
                task = operation();
            }
            catch (Exception ex)
            {
                logger.Error(description + ": " + ex.Message);
                ShowErrorBalloon(description + ": " + ex.Message);
                return;
            }

            if (task == null)
            {
                logger.Error(description + ": сервис не вернул задачу.");
                ShowErrorBalloon(description + ": ошибка сервиса.");
                return;
            }

            task.ContinueWith(completed =>
            {
                if (completed.IsFaulted)
                {
                    string message = description + ": " + completed.Exception.GetBaseException().Message;
                    logger.Error(message);
                    ShowErrorBalloon(message);
                }
                else if (completed.Status == TaskStatus.RanToCompletion)
                {
                    if (completed.Result)
                    {
                        ShowInfoBalloon(description + " выполнено.");
                    }
                    else
                    {
                        VpnStatus status = vpnProvider.GetStatus();
                        ShowWarningBalloon(
                            status != null && !string.IsNullOrWhiteSpace(status.ErrorMessage)
                                ? description + ": " + status.ErrorMessage
                                : description + " не выполнено.");
                    }
                }
            }, TaskScheduler.Default);
        }

        private void ShowBalloon(string message, ToolTipIcon icon)
        {
            if (disposed)
            {
                return;
            }

            Action show = () =>
            {
                if (disposed || notificationsPaused || !notifyIcon.Visible)
                {
                    return;
                }

                string text = message ?? string.Empty;
                if (text.Length > 240)
                {
                    text = text.Substring(0, 237) + "...";
                }

                notifyIcon.ShowBalloonTip(4000, "Hub7", text, icon);
            };

            if (dispatcher.CheckAccess())
            {
                show();
            }
            else if (!dispatcher.HasShutdownStarted && !dispatcher.HasShutdownFinished)
            {
                dispatcher.BeginInvoke(show);
            }
        }

        private void OnDoubleClick(object sender, EventArgs e)
        {
            mainWindow.ToggleFromTray();
        }

        private void OnNotificationsPauseChanged(object sender, EventArgs e)
        {
            notificationsPaused = notificationsMenuItem.Checked;
            notificationsMenuItem.Text = notificationsPaused
                ? "Продолжить уведомления"
                : "Пауза уведомлений";
        }

        private void UpdateActiveModeToolTip(string modeName)
        {
            string text = "Hub7 — активный режим: " + (modeName ?? "не выбран");
            notifyIcon.Text = text.Length <= 63 ? text : text.Substring(0, 60) + "...";
        }

        private sealed class Hub7MenuColorTable : ProfessionalColorTable
        {
            public override Color ToolStripDropDownBackground
            {
                get { return Color.FromArgb(37, 42, 49); }
            }

            public override Color ImageMarginGradientBegin
            {
                get { return Color.FromArgb(37, 42, 49); }
            }

            public override Color ImageMarginGradientMiddle
            {
                get { return Color.FromArgb(37, 42, 49); }
            }

            public override Color ImageMarginGradientEnd
            {
                get { return Color.FromArgb(37, 42, 49); }
            }

            public override Color MenuBorder
            {
                get { return Color.FromArgb(52, 58, 64); }
            }

            public override Color MenuItemBorder
            {
                get { return Color.FromArgb(28, 151, 234); }
            }

            public override Color MenuItemSelected
            {
                get { return Color.FromArgb(48, 55, 64); }
            }

            public override Color MenuItemSelectedGradientBegin
            {
                get { return Color.FromArgb(48, 55, 64); }
            }

            public override Color MenuItemSelectedGradientEnd
            {
                get { return Color.FromArgb(48, 55, 64); }
            }

            public override Color MenuItemPressedGradientBegin
            {
                get { return Color.FromArgb(0, 90, 158); }
            }

            public override Color MenuItemPressedGradientEnd
            {
                get { return Color.FromArgb(0, 90, 158); }
            }

            public override Color SeparatorDark
            {
                get { return Color.FromArgb(52, 58, 64); }
            }

            public override Color SeparatorLight
            {
                get { return Color.FromArgb(52, 58, 64); }
            }
        }
    }
}
