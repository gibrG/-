using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Input;
using System.Windows.Threading;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Services;

namespace Hub7.UI.ViewModels
{
    /// <summary>Представляет историю буфера обмена для WPF.</summary>
    public sealed class ClipboardHistoryViewModel : ObservableObject, IDisposable
    {
        private readonly ClipboardHistoryService historyService;
        private readonly IClipboardService clipboardService;
        private readonly ILogger logger;
        private readonly Dispatcher dispatcher;
        private string query;
        private ClipboardEntry selectedEntry;

        public ClipboardHistoryViewModel(
            ClipboardHistoryService historyService,
            IClipboardService clipboardService,
            ILogger logger)
        {
            this.historyService = historyService ?? throw new ArgumentNullException("historyService");
            this.clipboardService = clipboardService ?? throw new ArgumentNullException("clipboardService");
            this.logger = logger ?? new NullLogger();
            dispatcher = Dispatcher.CurrentDispatcher;

            Entries = new ObservableCollection<ClipboardEntry>();
            CopyCommand = new RelayCommand(parameter => Copy(parameter as ClipboardEntry));
            TogglePinCommand = new RelayCommand(parameter => TogglePin(parameter as ClipboardEntry));
            RemoveCommand = new RelayCommand(parameter => Remove(parameter as ClipboardEntry));
            ClearCommand = new RelayCommand(_ => Clear());
            historyService.HistoryChanged += OnHistoryChanged;
            Refresh();
        }

        public ObservableCollection<ClipboardEntry> Entries { get; private set; }

        public ICommand CopyCommand { get; private set; }

        public ICommand TogglePinCommand { get; private set; }

        public ICommand RemoveCommand { get; private set; }

        public ICommand ClearCommand { get; private set; }

        public string Query
        {
            get { return query; }
            set
            {
                if (SetProperty(ref query, value))
                {
                    Refresh();
                }
            }
        }

        public ClipboardEntry SelectedEntry
        {
            get { return selectedEntry; }
            set
            {
                if (SetProperty(ref selectedEntry, value))
                {
                    OnPropertyChanged("SelectedPreview");
                    OnPropertyChanged("IsSelectedCode");
                    OnPropertyChanged("SelectedKindLabel");
                }
            }
        }

        public string SelectedPreview
        {
            get { return SelectedEntry == null ? string.Empty : SelectedEntry.Text; }
        }

        public bool IsSelectedCode
        {
            get { return SelectedEntry != null && SelectedEntry.Kind == ClipboardEntryKind.Code; }
        }

        public string SelectedKindLabel
        {
            get
            {
                if (SelectedEntry == null)
                {
                    return string.Empty;
                }

                switch (SelectedEntry.Kind)
                {
                    case ClipboardEntryKind.Code:
                        return "КОД";
                    case ClipboardEntryKind.Url:
                        return "ССЫЛКА";
                    case ClipboardEntryKind.Unknown:
                        return "НЕИЗВЕСТНО";
                    default:
                        return "ТЕКСТ";
                }
            }
        }

        public void Refresh()
        {
            string selectedId = SelectedEntry == null ? null : SelectedEntry.Id;
            Entries.Clear();
            ClipboardEntry restoredSelection = null;
            foreach (ClipboardEntry entry in historyService.GetHistory())
            {
                if (!Matches(entry, Query))
                {
                    continue;
                }

                Entries.Add(entry);
                if (string.Equals(entry.Id, selectedId, StringComparison.Ordinal))
                {
                    restoredSelection = entry;
                }
            }

            SelectedEntry = restoredSelection ?? Entries.FirstOrDefault();
        }

        public void ExportSelected(string path)
        {
            if (SelectedEntry == null)
            {
                throw new InvalidOperationException("Сначала выберите запись для экспорта.");
            }

            if (string.IsNullOrWhiteSpace(path))
            {
                throw new ArgumentException("Путь к Markdown-файлу не задан.", "path");
            }

            string fence = "```";
            while (SelectedEntry.Text.IndexOf(fence, StringComparison.Ordinal) >= 0)
            {
                fence += "`";
            }

            StringBuilder markdown = new StringBuilder();
            markdown.AppendLine("# " + SelectedEntry.Preview.Replace("\r", " ").Replace("\n", " "));
            markdown.AppendLine();
            markdown.AppendLine("- Сохранено: " + SelectedEntry.Timestamp.ToString("yyyy-MM-dd HH:mm:ss"));
            markdown.AppendLine("- Тип: " + SelectedKindLabel);
            markdown.AppendLine();
            markdown.AppendLine(fence + (SelectedEntry.Kind == ClipboardEntryKind.Code ? "text" : string.Empty));
            markdown.AppendLine(SelectedEntry.Text);
            markdown.AppendLine(fence);
            File.WriteAllText(path, markdown.ToString(), new UTF8Encoding(false));
            logger.Info("Запись буфера экспортирована: " + path);
        }

        public void Dispose()
        {
            historyService.HistoryChanged -= OnHistoryChanged;
        }

        private static bool Matches(ClipboardEntry entry, string filter)
        {
            return string.IsNullOrWhiteSpace(filter) ||
                   entry.Text.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void Copy(ClipboardEntry entry)
        {
            if (entry == null)
            {
                return;
            }

            clipboardService.SetText(entry.Text);
            SelectedEntry = entry;
            logger.Info("Запись буфера скопирована.");
        }

        private void TogglePin(ClipboardEntry entry)
        {
            if (entry == null)
            {
                return;
            }

            if (entry.IsPinned)
            {
                historyService.Unpin(entry.Id);
            }
            else
            {
                historyService.Pin(entry.Id);
            }
        }

        private void Remove(ClipboardEntry entry)
        {
            if (entry != null)
            {
                historyService.Remove(entry.Id);
            }
        }

        private void Clear()
        {
            historyService.Clear();
        }

        private void OnHistoryChanged(object sender, EventArgs e)
        {
            if (dispatcher.CheckAccess())
            {
                Refresh();
            }
            else if (!dispatcher.HasShutdownStarted && !dispatcher.HasShutdownFinished)
            {
                dispatcher.BeginInvoke(new Action(Refresh));
            }
        }
    }
}
