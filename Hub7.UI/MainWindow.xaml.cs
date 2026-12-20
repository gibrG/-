using System.ComponentModel;
using System.Windows;
using Hub7.UI.ViewModels;

namespace Hub7.UI
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            e.Cancel = true;
            if (DataContext is MainViewModel viewModel)
            {
                viewModel.Stop();
            }

            Hide();
        }
    }
}
