using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Services;
using Xunit;

namespace Hub7.Tests
{
    public class SearchServiceTests
    {
        [Fact]
        public async Task SearchAsync_AggregatesAndSortsResultsByScore()
        {
            FakeSearchProvider first = new FakeSearchProvider("first", new[]
            {
                new SearchResultItem { Id = "low", Title = "Low", Score = 2 }
            });
            FakeSearchProvider second = new FakeSearchProvider("second", new[]
            {
                new SearchResultItem { Id = "high", Title = "High", Score = 10 }
            });
            SearchService service = new SearchService(new[] { first, second }, new NullLogger());

            IReadOnlyList<SearchResultItem> results = await service.SearchAsync("query", CancellationToken.None);

            Assert.Equal(new[] { "high", "low" }, results.Select(result => result.Id));
        }

        [Fact]
        public async Task SearchAsync_EmptyQueryReturnsEmptyWithoutCallingProviders()
        {
            FakeSearchProvider provider = new FakeSearchProvider("test", new SearchResultItem[0]);
            SearchService service = new SearchService(new[] { provider }, new NullLogger());

            IReadOnlyList<SearchResultItem> results = await service.SearchAsync("  ", CancellationToken.None);

            Assert.Empty(results);
            Assert.Equal(0, provider.CallCount);
        }

        [Fact]
        public async Task SearchAsync_DebouncesAndCancelsSupersededRequest()
        {
            FakeSearchProvider provider = new FakeSearchProvider("test", new SearchResultItem[0]);
            SearchService service = new SearchService(new[] { provider }, new NullLogger());
            Task<IReadOnlyList<SearchResultItem>> first =
                service.SearchAsync("first", CancellationToken.None);
            Task<IReadOnlyList<SearchResultItem>> second =
                service.SearchAsync("second", CancellationToken.None);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
            await second;

            Assert.Equal(1, provider.CallCount);
        }

        private sealed class FakeSearchProvider : ISearchProvider
        {
            private readonly IReadOnlyList<SearchResultItem> results;

            public FakeSearchProvider(string name, IReadOnlyList<SearchResultItem> results)
            {
                Name = name;
                this.results = results;
            }

            public string Name { get; private set; }

            public int CallCount { get; private set; }

            public Task<IReadOnlyList<SearchResultItem>> SearchAsync(
                string query,
                CancellationToken cancellationToken)
            {
                cancellationToken.ThrowIfCancellationRequested();
                CallCount++;
                return Task.FromResult(results);
            }
        }
    }
}
