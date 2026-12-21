using System;

namespace Hub7.Core.Models
{
    /// <summary>Результат глобального поиска.</summary>
    public sealed class SearchResultItem
    {
        public string Id { get; set; }

        public string Title { get; set; }

        public string Subtitle { get; set; }

        public SearchResultKind Kind { get; set; }

        public object Icon { get; set; }

        public Action<SearchResultItem> Action { get; set; }

        public int Score { get; set; }
    }
}
