using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;

namespace Hub7.Core.Services
{
    /// <summary>Ищет совпадения в сохранённой истории буфера обмена.</summary>
    public sealed class ClipboardProvider : ISearchProvider
    {
        private readonly ClipboardHistoryService historyService;
        private readonly IClipboardService clipboardService;

        public ClipboardProvider(
            ClipboardHistoryService historyService,
            IClipboardService clipboardService)
        {
            this.historyService = historyService ?? throw new ArgumentNullException("historyService");
            this.clipboardService = clipboardService ?? throw new ArgumentNullException("clipboardService");
        }

        public string Name
        {
            get { return "Clipboard"; }
        }

        public Task<IReadOnlyList<SearchResultItem>> SearchAsync(
            string query,
            CancellationToken cancellationToken)
        {
            List<SearchResultItem> results = new List<SearchResultItem>();
            if (string.IsNullOrWhiteSpace(query))
            {
                return Task.FromResult<IReadOnlyList<SearchResultItem>>(results);
            }

            foreach (ClipboardEntry entry in historyService.GetHistory())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!Contains(entry.Text, query))
                {
                    continue;
                }

                ClipboardEntry captured = entry;
                results.Add(new SearchResultItem
                {
                    Id = "clipboard:" + entry.Id,
                    Title = entry.Preview,
                    Subtitle = entry.Kind + " · " + entry.Timestamp.ToString("g"),
                    Kind = SearchResultKind.Clipboard,
                    Score = 80,
                    Action = _ => clipboardService.SetText(captured.Text)
                });
            }

            return Task.FromResult<IReadOnlyList<SearchResultItem>>(results);
        }

        private static bool Contains(string value, string query)
        {
            return !string.IsNullOrEmpty(value) &&
                   value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
