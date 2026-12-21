using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Hub7.UI.ViewModels;

namespace Hub7.UI
{
    public partial class YandexMusicWindow : Window
    {
        public YandexMusicWindow(YandexMusicViewModel viewModel)
        {
            if (viewModel == null)
            {
                throw new ArgumentNullException("viewModel");
            }

            InitializeComponent();
            DataContext = viewModel;
        }

        private void OnLoginClick(object sender, RoutedEventArgs e)
        {
            Button loginButton = sender as Button;
            if (loginButton != null)
            {
                loginButton.IsEnabled = false;
            }

            Task operation = ((YandexMusicViewModel)DataContext).AuthorizeAsync(ClientSecretBox.Password);
            ClientSecretBox.Clear();
            operation.ContinueWith(_ =>
            {
                if (loginButton != null && !Dispatcher.HasShutdownStarted && !Dispatcher.HasShutdownFinished)
                {
                    Dispatcher.BeginInvoke(new Action(() => loginButton.IsEnabled = true));
                }
            }, TaskScheduler.Default);
        }

        private void OnSaveManualTokenClick(object sender, RoutedEventArgs e)
        {
            YandexMusicViewModel viewModel = (YandexMusicViewModel)DataContext;
            viewModel.ManualToken = ManualTokenBox.Password;
            viewModel.SaveManualTokenCommand.Execute(ManualTokenBox.Password);
            ManualTokenBox.Clear();
        }

        private void OnClearTokenClick(object sender, RoutedEventArgs e)
        {
            ManualTokenBox.Clear();
        }
    }
}
