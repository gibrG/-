using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using Hub7.Core.Abstractions;
using Hub7.Core.Plugins;
using Hub7.Core.Services;

namespace Hub7.UI
{
    public partial class PluginsWindow : Window, INotifyPropertyChanged
    {
        private readonly PluginManager pluginManager;
        private readonly ILogger logger;
        private PluginInfo selectedPlugin;
        private string statusText;

        public PluginsWindow(PluginManager pluginManager, ILogger logger)
        {
            this.pluginManager = pluginManager ?? throw new ArgumentNullException("pluginManager");
            this.logger = logger ?? throw new ArgumentNullException("logger");
            Plugins = new ObservableCollection<PluginInfo>();
            InitializeComponent();
            DataContext = this;
            RefreshPlugins();
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public ObservableCollection<PluginInfo> Plugins { get; private set; }

        public string PluginDirectory { get { return pluginManager.PluginDirectory; } }

        public PluginInfo SelectedPlugin
        {
            get { return selectedPlugin; }
            set
            {
                selectedPlugin = value;
                Notify("SelectedPlugin");
            }
        }

        public string StatusText
        {
            get { return statusText; }
            set
            {
                statusText = value;
                Notify("StatusText");
            }
        }

        public void RefreshPlugins()
        {
            string selectedName = SelectedPlugin == null ? null : SelectedPlugin.Name;
            Plugins.Clear();
            foreach (PluginInfo plugin in pluginManager.Plugins)
            {
                Plugins.Add(plugin);
            }

            SelectedPlugin = null;
            foreach (PluginInfo plugin in Plugins)
            {
                if (string.Equals(plugin.Name, selectedName, StringComparison.OrdinalIgnoreCase))
                {
                    SelectedPlugin = plugin;
                    break;
                }
            }

            if (SelectedPlugin == null && Plugins.Count > 0) SelectedPlugin = Plugins[0];
            StatusText = Plugins.Count == 0 ? "Плагины не найдены." : "Загружено записей: " + Plugins.Count + ".";
        }

        private void OnReloadClick(object sender, RoutedEventArgs e)
        {
            try
            {
                pluginManager.Reload();
                RefreshPlugins();
                StatusText += " Перезагрузка сборок не выгружает DLL из процесса; для замены DLL перезапустите Hub7.";
            }
            catch (Exception ex)
            {
                StatusText = "Не удалось перезагрузить плагины: " + ex.Message;
                logger.Error(StatusText);
            }
        }

        private void OnOpenFolderClick(object sender, RoutedEventArgs e)
        {
            try
            {
                System.IO.Directory.CreateDirectory(pluginManager.PluginDirectory);
                using (Process process = Process.Start(new ProcessStartInfo
                {
                    FileName = pluginManager.PluginDirectory,
                    UseShellExecute = true
                }))
                {
                    if (process == null) throw new InvalidOperationException("Проводник не открыл папку плагинов.");
                }
            }
            catch (Exception ex)
            {
                StatusText = "Не удалось открыть папку плагинов: " + ex.Message;
                logger.Warn(StatusText);
            }
        }

        private void Notify(string propertyName)
        {
            PropertyChangedEventHandler handler = PropertyChanged;
            if (handler != null) handler(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
