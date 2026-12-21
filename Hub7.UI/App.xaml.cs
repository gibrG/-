using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Plugins;
using Hub7.Core.Services;
using Hub7.Integrations.Everything;
using Hub7.Integrations.Media;
using Hub7.Integrations.Minecraft;
using Hub7.Integrations.Vpn;
using Hub7.UI.Services;
using Hub7.UI.ViewModels;

namespace Hub7.UI
{
    public partial class App : System.Windows.Application
    {
        private Mutex singleInstanceMutex;
        private ILogger logger;
        private ConfigService configService;
        private MainViewModel mainViewModel;
        private MainWindow mainWindow;
        private VpnWindow vpnWindow;
        private YandexMusicWindow yandexMusicWindow;
        private MinecraftWindow minecraftWindow;
        private PluginsWindow pluginsWindow;
        private SearchWindow searchWindow;
        private SearchViewModel searchViewModel;
        private ClipboardWindow clipboardWindow;
        private ClipboardHistoryViewModel clipboardHistoryViewModel;
        private ClipboardHistoryService clipboardHistoryService;
        private IClipboardService clipboardService;
        private ClipboardMonitorService clipboardMonitorService;
        private SnippetService snippetService;
        private TrayService trayService;
        private VpnConfigStore vpnConfigStore;
        private VpnRuleService vpnRuleService;
        private IVpnProvider vpnProvider;
        private IYandexMusicMediaService yandexMusicMediaService;
        private McProfileService mcProfileService;
        private PluginManager pluginManager;
        private SearchService searchService;
        private bool handlersRegistered;
        private bool ownsSingleInstanceMutex;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            bool createdNew;
            singleInstanceMutex = new Mutex(true, @"Global\Hub7_SingleInstance", out createdNew);
            ownsSingleInstanceMutex = createdNew;
            if (!createdNew)
            {
                MessageBox.Show(
                    "Hub7 уже запущен.",
                    "Hub7",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
                Shutdown();
                return;
            }

            logger = new FileLogger();
            RegisterExceptionHandlers();
            configService = new ConfigService(logger);
            Hub7Config config = configService.Load();
            vpnConfigStore = new VpnConfigStore(configService, logger: logger);
            vpnProvider = new WireGuardVpnProvider(
                config.VpnConfigs,
                config.Settings.WireGuardExePath,
                logger);
            vpnRuleService = new VpnRuleService(config, vpnProvider, logger);
            IProcessService processService = new ProcessService(logger, vpnRuleService);
            mcProfileService = new McProfileService(config, configService, processService, logger);
            IconService iconService = new IconService(logger);
            yandexMusicMediaService = new YandexMusicMediaService(
                new YandexTokenStore(),
                logger,
                defaultPlaylist: config.Settings.YandexDefaultPlaylist);
            IMediaService mediaService = yandexMusicMediaService;
            IDndService dndService = new NullDndService(logger);
            mainWindow = new MainWindow();
            HotkeyService hotkeyService = new HotkeyService(mainWindow, logger);
            clipboardService = new WpfClipboardService();
            clipboardHistoryService = new ClipboardHistoryService(logger);
            snippetService = new SnippetService(
                config,
                configService,
                clipboardService,
                new Win32TextInsertionService(),
                logger);
            clipboardMonitorService = new ClipboardMonitorService(
                mainWindow,
                clipboardHistoryService,
                clipboardService,
                logger);
            pluginManager = new PluginManager(
                config,
                processService,
                mediaService,
                vpnProvider,
                clipboardService,
                logger);
            pluginManager.Reloading += OnPluginsReloading;
            pluginManager.Reload();
            IModeService modeService = new ModeService(
                config,
                processService,
                vpnProvider,
                mediaService,
                dndService,
                logger,
                mcProfileService,
                pluginManager);
            mainViewModel = new MainViewModel(
                config,
                processService,
                iconService,
                modeService,
                hotkeyService,
                configService,
                logger,
                new AutostartService(),
                vpnProvider,
                mediaService);
            mainWindow.DataContext = mainViewModel;
            mainViewModel.OpenVpnWindowRequested += OnOpenVpnWindowRequested;
            mainViewModel.OpenYandexMusicWindowRequested += OnOpenYandexMusicWindowRequested;
            mainViewModel.OpenMinecraftWindowRequested += OnOpenMinecraftWindowRequested;
            mainViewModel.OpenPluginsWindowRequested += OnOpenPluginsWindowRequested;
            mainWindow.Show();
            mainViewModel.Start();
            hotkeyService.Register(
                "main-window",
                config.Settings.MainWindowHotkey,
                mainWindow.ToggleFromTray);
            hotkeyService.Register(
                "clipboard-history",
                "Ctrl+Alt+V",
                ToggleClipboardHistory);

            FilesProvider filesProvider = new FilesProvider(config.Settings, logger);
            ISearchProvider[] searchProviders =
            {
                filesProvider,
                new AppsProvider(config, processService, logger),
                new CommandsProvider(config, vpnProvider, mediaService, processService, logger, mcProfileService),
                new SnippetsProvider(snippetService),
                new ClipboardProvider(clipboardHistoryService, clipboardService)
            };
            searchService = new SearchService(searchProviders, logger);
            searchService.SetPluginProviders(pluginManager.SearchProviders);
            searchViewModel = new SearchViewModel(searchService, logger);
            searchWindow = new SearchWindow(searchViewModel);
            Action toggleSearch = () =>
            {
                if (!searchWindow.IsVisible)
                {
                    try
                    {
                        snippetService.CaptureTargetWindow();
                    }
                    catch (InvalidOperationException ex)
                    {
                        logger.Warn("Не удалось определить окно для вставки сниппета: " + ex.Message);
                    }
                }

                searchWindow.ToggleSearch();
            };
            hotkeyService.Register(
                "global-search",
                config.Settings.SearchHotkey,
                toggleSearch);

            trayService = new TrayService(
                config,
                vpnProvider,
                mediaService,
                mainWindow,
                mainViewModel.ExecuteMode,
                ExitApplication,
                logger,
                ToggleClipboardHistory,
                OpenVpnWindow,
                OpenYandexMusicSettings);
            trayService.UpdatePluginItems(pluginManager.TrayItems);
            pluginManager.Reloaded += OnPluginsReloaded;
            mainViewModel.ModeExecutionCompleted += trayService.OnModeExecutionCompleted;
            mainViewModel.ConfigReloaded += OnConfigReloaded;
            filesProvider.SearchUnavailable += trayService.ShowWarningBalloon;
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (mainViewModel != null && trayService != null)
            {
                mainViewModel.ModeExecutionCompleted -= trayService.OnModeExecutionCompleted;
            }

            if (mainViewModel != null)
            {
                mainViewModel.ConfigReloaded -= OnConfigReloaded;
                mainViewModel.OpenVpnWindowRequested -= OnOpenVpnWindowRequested;
                mainViewModel.OpenYandexMusicWindowRequested -= OnOpenYandexMusicWindowRequested;
                mainViewModel.OpenMinecraftWindowRequested -= OnOpenMinecraftWindowRequested;
                mainViewModel.OpenPluginsWindowRequested -= OnOpenPluginsWindowRequested;
            }

            if (trayService != null)
            {
                trayService.Dispose();
                trayService = null;
            }

            if (pluginsWindow != null)
            {
                pluginsWindow.Close();
                pluginsWindow = null;
            }

            if (pluginManager != null)
            {
                pluginManager.Reloading -= OnPluginsReloading;
                pluginManager.Reloaded -= OnPluginsReloaded;
                pluginManager.Dispose();
                pluginManager = null;
            }

            if (clipboardMonitorService != null)
            {
                clipboardMonitorService.Dispose();
                clipboardMonitorService = null;
            }

            if (clipboardWindow != null)
            {
                clipboardWindow.CloseForShutdown();
                clipboardWindow = null;
            }

            if (clipboardHistoryViewModel != null)
            {
                clipboardHistoryViewModel.Dispose();
                clipboardHistoryViewModel = null;
            }

            if (searchViewModel != null)
            {
                searchViewModel.Dispose();
                searchViewModel = null;
            }

            if (vpnWindow != null)
            {
                vpnWindow.Close();
                vpnWindow = null;
            }

            if (yandexMusicWindow != null)
            {
                yandexMusicWindow.Close();
                yandexMusicWindow = null;
            }

            if (minecraftWindow != null)
            {
                minecraftWindow.Close();
                minecraftWindow = null;
            }

            if (mainViewModel != null)
            {
                mainViewModel.Dispose();
                mainViewModel = null;
            }

            if (yandexMusicMediaService != null)
            {
                yandexMusicMediaService.Dispose();
                yandexMusicMediaService = null;
            }

            if (handlersRegistered)
            {
                DispatcherUnhandledException -= OnDispatcherUnhandledException;
                AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
                TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
                handlersRegistered = false;
            }

            if (singleInstanceMutex != null)
            {
                if (ownsSingleInstanceMutex)
                {
                    singleInstanceMutex.ReleaseMutex();
                    ownsSingleInstanceMutex = false;
                }

                singleInstanceMutex.Dispose();
                singleInstanceMutex = null;
            }

            base.OnExit(e);
        }

        private void RegisterExceptionHandlers()
        {
            DispatcherUnhandledException += OnDispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;
            TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
            handlersRegistered = true;
        }

        private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            LogException("Необработанное исключение UI", e.Exception);
            if (trayService != null)
            {
                trayService.ShowErrorBalloon("Ошибка приложения: " + e.Exception.Message);
            }

            e.Handled = true;
        }

        private void OnUnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            Exception exception = e.ExceptionObject as Exception;
            LogException(
                e.IsTerminating
                    ? "Необработанное исключение, приложение завершает работу"
                    : "Необработанное исключение",
                exception);
        }

        private void OnUnobservedTaskException(object sender, UnobservedTaskExceptionEventArgs e)
        {
            LogException("Необработанное исключение фоновой задачи", e.Exception);
            e.SetObserved();
        }

        private void LogException(string message, Exception exception)
        {
            if (logger != null)
            {
                logger.Error(message + ": " +
                             (exception == null ? "неизвестная ошибка" : exception.ToString()));
            }
        }

        private void ExitApplication()
        {
            if (clipboardMonitorService != null)
            {
                clipboardMonitorService.Dispose();
                clipboardMonitorService = null;
            }

            if (mainWindow != null)
            {
                mainWindow.CloseForShutdown();
            }

            if (searchWindow != null)
            {
                searchWindow.CloseForShutdown();
            }

            if (vpnWindow != null)
            {
                vpnWindow.Close();
                vpnWindow = null;
            }

            if (clipboardWindow != null)
            {
                clipboardWindow.CloseForShutdown();
                clipboardWindow = null;
            }

            if (pluginsWindow != null)
            {
                pluginsWindow.Close();
                pluginsWindow = null;
            }

            Shutdown();
        }

        private void ToggleClipboardHistory()
        {
            if (clipboardWindow == null)
            {
                ClipboardHistoryViewModel viewModel = new ClipboardHistoryViewModel(
                    clipboardHistoryService,
                    clipboardService,
                    logger);
                try
                {
                    clipboardWindow = new ClipboardWindow(viewModel);
                }
                finally
                {
                    if (clipboardWindow == null)
                    {
                        viewModel.Dispose();
                    }
                }

                clipboardHistoryViewModel = viewModel;
            }

            clipboardWindow.ToggleClipboard();
        }

        private void OnOpenVpnWindowRequested(object sender, EventArgs e)
        {
            if (vpnWindow == null)
            {
                VpnWindowViewModel viewModel = new VpnWindowViewModel(
                    configService.Load(),
                    configService,
                    vpnConfigStore,
                    vpnProvider,
                    logger,
                    updatedConfig => mainViewModel.ReloadModes(updatedConfig));
                vpnWindow = new VpnWindow(viewModel)
                {
                    Owner = mainWindow
                };
                vpnWindow.Closed += (_, __) => vpnWindow = null;
            }

            if (!vpnWindow.IsVisible)
            {
                vpnWindow.Show();
            }

            vpnWindow.Activate();
        }

        private void OpenVpnWindow()
        {
            OnOpenVpnWindowRequested(this, EventArgs.Empty);
        }

        private void OnOpenYandexMusicWindowRequested(object sender, EventArgs e)
        {
            if (yandexMusicWindow == null)
            {
                YandexMusicViewModel viewModel = new YandexMusicViewModel(
                    configService.Load(),
                    configService,
                    yandexMusicMediaService,
                    logger,
                    updatedConfig => mainViewModel.ReloadModes(updatedConfig));
                yandexMusicWindow = new YandexMusicWindow(viewModel)
                {
                    Owner = mainWindow
                };
                yandexMusicWindow.Closed += (_, __) =>
                {
                    viewModel.Dispose();
                    yandexMusicWindow = null;
                };
            }

            if (!yandexMusicWindow.IsVisible)
            {
                yandexMusicWindow.Show();
            }

            yandexMusicWindow.Activate();
        }

        private void OpenYandexMusicSettings()
        {
            OnOpenYandexMusicWindowRequested(this, EventArgs.Empty);
        }

        private void OnOpenMinecraftWindowRequested(object sender, EventArgs e)
        {
            if (minecraftWindow == null)
            {
                minecraftWindow = new MinecraftWindow(
                    configService,
                    mcProfileService,
                    new McBackupService(),
                    new McCrashParser(),
                    new McGitSyncService(),
                    logger,
                    updatedConfig =>
                    {
                        mcProfileService.UpdateConfig(updatedConfig);
                        mainViewModel.ReloadModes(updatedConfig);
                    })
                {
                    Owner = mainWindow
                };
                minecraftWindow.Closed += (_, __) => minecraftWindow = null;
            }

            if (!minecraftWindow.IsVisible) minecraftWindow.Show();
            minecraftWindow.Activate();
        }

        private void OnOpenPluginsWindowRequested(object sender, EventArgs e)
        {
            if (pluginsWindow == null)
            {
                pluginsWindow = new PluginsWindow(pluginManager, logger)
                {
                    Owner = mainWindow
                };
                pluginsWindow.Closed += (_, __) => pluginsWindow = null;
            }
            if (!pluginsWindow.IsVisible) pluginsWindow.Show();
            pluginsWindow.Activate();
        }

        private void OnPluginsReloaded(object sender, EventArgs e)
        {
            if (searchService != null)
                searchService.SetPluginProviders(pluginManager.SearchProviders);
            if (trayService != null)
                trayService.UpdatePluginItems(pluginManager.TrayItems);
            if (pluginsWindow != null)
                pluginsWindow.RefreshPlugins();
        }

        private void OnPluginsReloading(object sender, EventArgs e)
        {
            if (searchService != null)
                searchService.SetPluginProviders(null);
            if (trayService != null)
                trayService.UpdatePluginItems(null);
        }

        private void OnConfigReloaded(Hub7Config updatedConfig)
        {
            if (vpnRuleService != null)
            {
                vpnRuleService.UpdateConfig(updatedConfig);
            }

            if (mcProfileService != null)
            {
                mcProfileService.UpdateConfig(updatedConfig);
            }

            if (pluginManager != null)
            {
                pluginManager.UpdateConfig(updatedConfig);
            }

            WireGuardVpnProvider wireGuardProvider = vpnProvider as WireGuardVpnProvider;
            if (wireGuardProvider != null)
            {
                wireGuardProvider.UpdateConfigs(updatedConfig.VpnConfigs, updatedConfig.Settings.WireGuardExePath);
            }

            if (trayService != null)
            {
                trayService.UpdateConfig(updatedConfig);
            }

            if (snippetService != null)
            {
                snippetService.UpdateConfig(updatedConfig);
            }

            if (yandexMusicMediaService != null)
            {
                yandexMusicMediaService.UpdateSettings(updatedConfig.Settings.YandexDefaultPlaylist);
            }
        }
    }
}
