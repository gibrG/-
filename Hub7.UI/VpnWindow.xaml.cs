using System;
using System.Windows;
using Hub7.UI.ViewModels;
using Microsoft.Win32;

namespace Hub7.UI
{
    public partial class VpnWindow : Window
    {
        public VpnWindow(VpnWindowViewModel viewModel)
        {
            if (viewModel == null)
            {
                throw new ArgumentNullException("viewModel");
            }

            InitializeComponent();
            DataContext = viewModel;
        }

        private void OnImportFileClick(object sender, RoutedEventArgs e)
        {
            OpenFileDialog dialog = new OpenFileDialog
            {
                Filter = "WireGuard configuration (*.conf)|*.conf|All files (*.*)|*.*",
                CheckFileExists = true,
                Multiselect = false
            };
            if (dialog.ShowDialog(this) == true)
            {
                ((VpnWindowViewModel)DataContext).LoadFile(dialog.FileName);
            }
        }
    }
}
