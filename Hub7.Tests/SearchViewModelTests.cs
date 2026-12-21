using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.UI.ViewModels;
using Xunit;

namespace Hub7.Tests
{
    public class SearchViewModelTests
    {
        [Fact]
        public void QueryDebouncesAndSelectedCommandInvokesResultAction()
        {
            FakeSearchService searchService = new FakeSearchService();
            SearchViewModel viewModel = new SearchViewModel(searchService, new NullLogger());
            int actionCount = 0;
            int closeCount = 0;
            searchService.Results = new[]
            {
                new SearchResultItem
                {
                    Id = "one",
                    Title = "Result",
                    Action = _ => actionCount++
                }
            };
            viewModel.CloseRequested += (_, __) => closeCount++;

            viewModel.Query = "first";
            viewModel.Query = "final";
            PumpDispatcher(TimeSpan.FromMilliseconds(350));

            Assert.Equal(1, searchService.CallCount);
            Assert.Equal("final", searchService.LastQuery);
            Assert.Single(viewModel.Results);
            Assert.Equal(0, viewModel.SelectedIndex);

            viewModel.ExecuteCommand.Execute(null);

            Assert.Equal(1, actionCount);
            Assert.Equal(1, closeCount);
            viewModel.Dispose();
        }

        private static void PumpDispatcher(TimeSpan duration)
        {
            Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
            DispatcherFrame frame = new DispatcherFrame();
            DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Background, dispatcher)
            {
                Interval = duration
            };
            timer.Tick += (_, __) =>
            {
                timer.Stop();
                frame.Continue = false;
            };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        private sealed class FakeSearchService : ISearchService
        {
            public int CallCount { get; private set; }

            public string LastQuery { get; private set; }

            public IReadOnlyList<SearchResultItem> Results { get; set; }

            public Task<IReadOnlyList<SearchResultItem>> SearchAsync(
                string query,
                CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                CallCount++;
                LastQuery = query;
                return Task.FromResult(Results);
            }

            public Task<IReadOnlyList<SearchResultItem>> SearchImmediateAsync(
                string query,
                CancellationToken cancellationToken)
            {
                return SearchAsync(query, cancellationToken);
            }
        }
    }
}
