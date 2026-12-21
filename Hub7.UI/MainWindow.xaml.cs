using System.ComponentModel;
using System.Windows;
using Hub7.UI.ViewModels;

namespace Hub7.UI
{
    public partial class MainWindow : Window
    {
        private bool allowClose;

        public MainWindow()
        {
            InitializeComponent();
            Loaded += OnLoaded;
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (allowClose)
            {
                base.OnClosing(e);
                return;
            }

            e.Cancel = true;
            if (DataContext is MainViewModel viewModel)
            {
                viewModel.Stop();
            }

            Hide();
        }

        public void CloseForShutdown()
        {
            allowClose = true;
            Close();
        }

        public void ShowFromTray()
        {
            if (!IsVisible)
            {
                Show();
            }

            Activate();
            MainViewModel viewModel = DataContext as MainViewModel;
            if (viewModel != null)
            {
                viewModel.Start();
            }
        }

        public void ToggleFromTray()
        {
            if (IsVisible)
            {
                Hide();
                MainViewModel viewModel = DataContext as MainViewModel;
                if (viewModel != null)
                {
                    viewModel.Stop();
                }
            }
            else
            {
                ShowFromTray();
            }
        }

        private void OnLoaded(object sender, RoutedEventArgs e)
        {
            MainViewModel viewModel = DataContext as MainViewModel;
            if (viewModel != null)
            {
                viewModel.OpenModeEditorRequested -= OnOpenModeEditorRequested;
                viewModel.OpenModeEditorRequested += OnOpenModeEditorRequested;
            }
        }

        private void OnOpenModeEditorRequested(object sender, System.EventArgs e)
        {
            MainViewModel viewModel = DataContext as MainViewModel;
            if (viewModel == null)
            {
                return;
            }

            ModeEditorViewModel editorViewModel = viewModel.CreateModeEditorViewModel();
            ModeEditorWindow editorWindow = new ModeEditorWindow(editorViewModel)
            {
                Owner = this
            };
            editorViewModel.Saved += viewModel.ReloadModes;
            editorWindow.ShowDialog();
        }
    }
}
