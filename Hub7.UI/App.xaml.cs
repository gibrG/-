using System;
using System.Drawing;
using System.Windows;
using System.Windows.Forms;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Services;
using Hub7.UI.ViewModels;

namespace Hub7.UI
{
    public partial class App : System.Windows.Application
    {
        private NotifyIcon notifyIcon;
        private MainViewModel mainViewModel;
        private MainWindow mainWindow;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            ILogger logger = new NullLogger();
            ConfigService configService = new ConfigService(logger);
            Hub7Config config = configService.Load();
            IProcessService processService = new ProcessService(logger);
            IconService iconService = new IconService();
            mainViewModel = new MainViewModel(config, processService, iconService);

            mainWindow = new MainWindow();
            mainWindow.DataContext = mainViewModel;
            mainWindow.Show();
            mainViewModel.Start();

            notifyIcon = new NotifyIcon
            {
                Icon = SystemIcons.Application,
                Text = "Hub7",
                Visible = true,
                ContextMenu = new ContextMenu(new[]
                {
                    new MenuItem("Открыть", OnOpen),
                    new MenuItem("Выход", OnExit)
                })
            };
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (mainViewModel != null)
            {
                mainViewModel.Dispose();
            }

            if (notifyIcon != null)
            {
                notifyIcon.Visible = false;
                notifyIcon.Dispose();
                notifyIcon = null;
            }

            base.OnExit(e);
        }

        private void OnOpen(object sender, EventArgs e)
        {
            if (mainWindow == null)
            {
                mainWindow = new MainWindow();
                mainWindow.DataContext = mainViewModel;
                mainWindow.Show();
            }
            else
            {
                if (!mainWindow.IsVisible)
                {
                    mainWindow.Show();
                }

                mainWindow.Activate();
                if (mainViewModel != null)
                {
                    mainViewModel.Start();
                }
            }
        }

        private void OnExit(object sender, EventArgs e)
        {
            Shutdown();
        }
    }
}
