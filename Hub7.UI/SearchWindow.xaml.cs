using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Animation;
using Hub7.UI.ViewModels;

namespace Hub7.UI
{
    public partial class SearchWindow : Window
    {
        private readonly SearchViewModel viewModel;
        private bool allowClose;
        private bool isHiding;

        public SearchWindow(SearchViewModel viewModel)
        {
            this.viewModel = viewModel;
            InitializeComponent();
            DataContext = viewModel;
            viewModel.CloseRequested += OnCloseRequested;
        }

        public void ToggleSearch()
        {
            if (IsVisible)
            {
                HideAnimated();
                return;
            }

            viewModel.Reset();
            isHiding = false;
            BeginAnimation(OpacityProperty, null);
            Opacity = 0;
            Show();
            Activate();
            SearchInput.Focus();
            BeginAnimation(
                OpacityProperty,
                new DoubleAnimation(0, 1, new Duration(System.TimeSpan.FromMilliseconds(150))));
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (allowClose)
            {
                viewModel.CloseRequested -= OnCloseRequested;
                base.OnClosing(e);
                return;
            }

            e.Cancel = true;
            Hide();
        }

        public void CloseForShutdown()
        {
            allowClose = true;
            BeginAnimation(OpacityProperty, null);
            Close();
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                viewModel.CloseCommand.Execute(null);
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                viewModel.ExecuteCommand.Execute(null);
                e.Handled = true;
            }
            else if (e.Key == Key.Down)
            {
                viewModel.MoveSelection(1);
                ScrollToSelection();
                e.Handled = true;
            }
            else if (e.Key == Key.Up)
            {
                viewModel.MoveSelection(-1);
                ScrollToSelection();
                e.Handled = true;
            }
        }

        private void ScrollToSelection()
        {
            if (viewModel.SelectedIndex >= 0 && viewModel.SelectedIndex < ResultsList.Items.Count)
            {
                ResultsList.ScrollIntoView(ResultsList.Items[viewModel.SelectedIndex]);
            }
        }

        private void OnCloseRequested(object sender, System.EventArgs e)
        {
            HideAnimated();
        }

        private void HideAnimated()
        {
            if (!IsVisible || isHiding)
            {
                return;
            }

            isHiding = true;
            DoubleAnimation animation = new DoubleAnimation(
                Opacity,
                0,
                new Duration(System.TimeSpan.FromMilliseconds(150)));
            animation.Completed += OnFadeOutCompleted;
            BeginAnimation(OpacityProperty, animation);
        }

        private void OnFadeOutCompleted(object sender, System.EventArgs e)
        {
            Hide();
            BeginAnimation(OpacityProperty, null);
            Opacity = 0;
            isHiding = false;
        }
    }
}
