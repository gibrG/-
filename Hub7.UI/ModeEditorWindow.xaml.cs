using System.Windows;
using Hub7.UI.ViewModels;

namespace Hub7.UI
{
    public partial class ModeEditorWindow : Window
    {
        public ModeEditorWindow(ModeEditorViewModel viewModel)
        {
            InitializeComponent();
            DataContext = viewModel;
            viewModel.Saved += OnSaved;
            Closed += OnClosed;
        }

        private void OnSaved(Hub7.Core.Models.Hub7Config config)
        {
            Close();
        }

        private void OnClosed(object sender, System.EventArgs e)
        {
            ModeEditorViewModel viewModel = DataContext as ModeEditorViewModel;
            if (viewModel != null)
            {
                viewModel.Saved -= OnSaved;
            }
        }
    }
}
