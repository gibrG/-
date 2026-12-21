using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;

namespace Hub7.UI.ViewModels
{
    /// <summary>Поиск с задержкой ввода и клавиатурным выбором.</summary>
    public sealed class SearchViewModel : ObservableObject, IDisposable
    {
        private readonly ISearchService searchService;
        private readonly ILogger logger;
        private readonly Dispatcher dispatcher;
        private readonly DispatcherTimer debounceTimer;
        private CancellationTokenSource activeSearch;
        private string query;
        private int selectedIndex = -1;

        public SearchViewModel(ISearchService searchService, ILogger logger)
        {
            this.searchService = searchService ?? throw new ArgumentNullException("searchService");
            this.logger = logger ?? new NullLogger();
            dispatcher = Dispatcher.CurrentDispatcher;

            Results = new ObservableCollection<SearchResultItemViewModel>();
            SearchCommand = new RelayCommand(_ => StartSearch());
            ExecuteCommand = new RelayCommand(_ => ExecuteSelected());
            CloseCommand = new RelayCommand(_ => RaiseCloseRequested());
            debounceTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(150)
            };
            debounceTimer.Tick += OnDebounceTick;
        }

        public event EventHandler CloseRequested;

        public string Query
        {
            get { return query; }
            set
            {
                if (!SetProperty(ref query, value))
                {
                    return;
                }

                CancelActiveSearch();
                SelectedIndex = -1;
                debounceTimer.Stop();
                if (string.IsNullOrWhiteSpace(query))
                {
                    Results.Clear();
                }
                else
                {
                    debounceTimer.Start();
                }
            }
        }

        public ObservableCollection<SearchResultItemViewModel> Results { get; private set; }

        public int SelectedIndex
        {
            get { return selectedIndex; }
            set { SetProperty(ref selectedIndex, value); }
        }

        public ICommand SearchCommand { get; private set; }

        public ICommand ExecuteCommand { get; private set; }

        public ICommand CloseCommand { get; private set; }

        public void Reset()
        {
            debounceTimer.Stop();
            CancelActiveSearch();
            Query = string.Empty;
            Results.Clear();
            SelectedIndex = -1;
        }

        public void MoveSelection(int offset)
        {
            if (Results.Count == 0)
            {
                SelectedIndex = -1;
                return;
            }

            if (SelectedIndex < 0)
            {
                SelectedIndex = offset < 0 ? Results.Count - 1 : 0;
                return;
            }

            SelectedIndex = (SelectedIndex + offset + Results.Count) % Results.Count;
        }

        public void Dispose()
        {
            debounceTimer.Stop();
            debounceTimer.Tick -= OnDebounceTick;
            CancelActiveSearch();
        }

        private void StartSearch()
        {
            debounceTimer.Stop();
            if (string.IsNullOrWhiteSpace(Query))
            {
                Results.Clear();
                SelectedIndex = -1;
                return;
            }

            CancellationTokenSource request = new CancellationTokenSource();
            activeSearch = request;
            Task<IReadOnlyList<SearchResultItem>> search;
            try
            {
                search = searchService.SearchImmediateAsync(Query, request.Token);
            }
            catch (Exception ex)
            {
                activeSearch = null;
                request.Dispose();
                logger.Error("Не удалось выполнить поиск: " + ex.Message);
                return;
            }

            search.ContinueWith(completed =>
            {
                dispatcher.BeginInvoke(new Action(() =>
                {
                    if (ReferenceEquals(activeSearch, request))
                    {
                        activeSearch = null;
                        if (completed.Status == TaskStatus.RanToCompletion)
                        {
                            Results.Clear();
                            foreach (SearchResultItem item in completed.Result)
                            {
                                Results.Add(new SearchResultItemViewModel(item));
                            }

                            SelectedIndex = Results.Count == 0 ? -1 : 0;
                        }
                        else if (completed.IsFaulted)
                        {
                            logger.Error("Ошибка поиска: " +
                                         completed.Exception.GetBaseException().Message);
                        }
                    }

                    request.Dispose();
                }));
            }, TaskScheduler.Default);
        }

        private void ExecuteSelected()
        {
            if (SelectedIndex < 0 || SelectedIndex >= Results.Count)
            {
                return;
            }

            SearchResultItem item = Results[SelectedIndex].Item;
            try
            {
                if (item.Action != null)
                {
                    item.Action(item);
                }
            }
            catch (Exception ex)
            {
                logger.Error("Не удалось выполнить результат поиска \"" + item.Title + "\": " + ex.Message);
            }

            RaiseCloseRequested();
        }

        private void CancelActiveSearch()
        {
            CancellationTokenSource request = activeSearch;
            activeSearch = null;
            if (request != null)
            {
                request.Cancel();
            }
        }

        private void RaiseCloseRequested()
        {
            EventHandler handler = CloseRequested;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        private void OnDebounceTick(object sender, EventArgs e)
        {
            StartSearch();
        }
    }
}
