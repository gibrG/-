using System;
using System.Collections.Specialized;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media.Animation;
using Hub7.Core.Models;
using Hub7.UI.ViewModels;
using Microsoft.Win32;

namespace Hub7.UI
{
    public partial class ClipboardWindow : Window
    {
        private readonly ClipboardHistoryViewModel viewModel;
        private readonly ICollectionView historyView;
        private bool allowClose;
        private bool isHiding;
        private string selectedFilter = "All";

        public ClipboardWindow(ClipboardHistoryViewModel viewModel)
        {
            this.viewModel = viewModel ?? throw new ArgumentNullException("viewModel");
            InitializeComponent();
            DataContext = viewModel;
            historyView = CollectionViewSource.GetDefaultView(viewModel.Entries);
            historyView.Filter = FilterEntry;
            viewModel.Entries.CollectionChanged += OnEntriesChanged;
            UpdateHistorySummary();
        }

        public void ToggleClipboard()
        {
            if (IsVisible)
            {
                HideAnimated();
                return;
            }

            viewModel.Refresh();
            isHiding = false;
            BeginAnimation(OpacityProperty, null);
            Opacity = 0;
            Show();
            Activate();
            SearchInput.Focus();
            BeginAnimation(
                OpacityProperty,
                new DoubleAnimation(0, 1, new Duration(TimeSpan.FromMilliseconds(150))));
        }

        public void CloseForShutdown()
        {
            allowClose = true;
            BeginAnimation(OpacityProperty, null);
            Close();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (allowClose)
            {
                viewModel.Entries.CollectionChanged -= OnEntriesChanged;
                base.OnClosing(e);
                return;
            }

            e.Cancel = true;
            HideAnimated();
        }

        private void OnPreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                HideAnimated();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                viewModel.CopyCommand.Execute(viewModel.SelectedEntry);
                e.Handled = true;
            }
        }

        private void OnEntryDoubleClick(object sender, MouseButtonEventArgs e)
        {
            viewModel.CopyCommand.Execute(viewModel.SelectedEntry);
        }

        private void OnExportClick(object sender, RoutedEventArgs e)
        {
            SaveFileDialog dialog = new SaveFileDialog
            {
                AddExtension = true,
                DefaultExt = ".md",
                FileName = "Hub7-clipboard-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".md",
                Filter = "Markdown (*.md)|*.md|Все файлы (*.*)|*.*",
                Title = "Экспорт записи истории буфера"
            };

            if (dialog.ShowDialog(this) != true)
            {
                return;
            }

            try
            {
                viewModel.ExportSelected(dialog.FileName);
            }
            catch (Exception ex) when (
                ex is IOException ||
                ex is UnauthorizedAccessException ||
                ex is ArgumentException ||
                ex is InvalidOperationException)
            {
                MessageBox.Show(
                    this,
                    "Не удалось экспортировать запись: " + ex.Message,
                    "Hub7",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void OnCloseClick(object sender, RoutedEventArgs e)
        {
            HideAnimated();
        }

        private void OnFilterClick(object sender, RoutedEventArgs e)
        {
            RadioButton radioButton = sender as RadioButton;
            if (radioButton == null)
            {
                return;
            }

            selectedFilter = radioButton.Tag as string ?? "All";
            historyView.Refresh();
        }

        private bool FilterEntry(object item)
        {
            ClipboardEntry entry = item as ClipboardEntry;
            if (entry == null)
            {
                return false;
            }

            switch (selectedFilter)
            {
                case "Text":
                    return entry.Kind == ClipboardEntryKind.Text;
                case "Code":
                    return entry.Kind == ClipboardEntryKind.Code;
                case "Url":
                    return entry.Kind == ClipboardEntryKind.Url;
                default:
                    return true;
            }
        }

        private void OnEntriesChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            UpdateHistorySummary();
        }

        private void UpdateHistorySummary()
        {
            int total = viewModel.Entries.Count;
            int pinned = viewModel.Entries.Count(entry => entry.IsPinned);
            HistorySummary.Text = string.Format(
                "Всего записей: {0} · Закреплено: {1}",
                total,
                pinned);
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
                new Duration(TimeSpan.FromMilliseconds(150)));
            animation.Completed += OnFadeOutCompleted;
            BeginAnimation(OpacityProperty, animation);
        }

        private void OnFadeOutCompleted(object sender, EventArgs e)
        {
            Hide();
            BeginAnimation(OpacityProperty, null);
            Opacity = 0;
            isHiding = false;
        }
    }
}
