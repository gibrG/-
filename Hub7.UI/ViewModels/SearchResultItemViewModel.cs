using Hub7.Core.Models;

namespace Hub7.UI.ViewModels
{
    /// <summary>Представляет результат поиска для списка WPF.</summary>
    public sealed class SearchResultItemViewModel
    {
        public SearchResultItemViewModel(SearchResultItem item)
        {
            Item = item;
        }

        public SearchResultItem Item { get; private set; }

        public string Title
        {
            get { return Item.Title; }
        }

        public string Subtitle
        {
            get { return Item.Subtitle; }
        }

        public SearchResultKind Kind
        {
            get { return Item.Kind; }
        }
    }
}
