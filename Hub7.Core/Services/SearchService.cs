using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;

namespace Hub7.Core.Services
{
    /// <summary>Объединяет и ранжирует результаты поисковых провайдеров.</summary>
    public sealed class SearchService : ISearchService
    {
        private static readonly IReadOnlyList<SearchResultItem> EmptyResults =
            new List<SearchResultItem>().AsReadOnly();
        private readonly ISearchProvider[] providers;
        private ISearchProvider[] pluginProviders = new ISearchProvider[0];
        private readonly ILogger logger;
        private readonly object sync = new object();
        private CancellationTokenSource activeSearch;

        public SearchService(IEnumerable<ISearchProvider> providers, ILogger logger)
        {
            if (providers == null)
            {
                throw new ArgumentNullException("providers");
            }

            this.providers = providers.ToArray();
            if (this.providers.Any(provider => provider == null))
            {
                throw new ArgumentException("Список поиска содержит null-провайдер.", "providers");
            }

            this.logger = logger ?? new NullLogger();
        }

        public async Task<IReadOnlyList<SearchResultItem>> SearchAsync(
            string query,
            CancellationToken cancellationToken)
        {
            return await SearchAsync(query, cancellationToken, true).ConfigureAwait(false);
        }

        public async Task<IReadOnlyList<SearchResultItem>> SearchImmediateAsync(
            string query,
            CancellationToken cancellationToken)
        {
            return await SearchAsync(query, cancellationToken, false).ConfigureAwait(false);
        }

        public void SetPluginProviders(IEnumerable<ISearchProvider> updatedProviders)
        {
            ISearchProvider[] snapshot = updatedProviders == null
                ? new ISearchProvider[0]
                : updatedProviders.ToArray();
            if (snapshot.Any(provider => provider == null))
                throw new ArgumentException("Список поиска плагинов содержит null-провайдер.", "updatedProviders");
            CancellationTokenSource active;
            lock (sync)
            {
                pluginProviders = snapshot;
                active = activeSearch;
            }
            Cancel(active);
        }

        private async Task<IReadOnlyList<SearchResultItem>> SearchAsync(
            string query,
            CancellationToken cancellationToken,
            bool debounce)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                CancelActiveSearch();
                return EmptyResults;
            }

            CancellationTokenSource request = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            CancellationTokenSource previous;
            lock (sync)
            {
                previous = activeSearch;
                activeSearch = request;
            }

            Cancel(previous);
            try
            {
                if (debounce)
                {
                    await Task.Delay(TimeSpan.FromMilliseconds(150), request.Token).ConfigureAwait(false);
                }

                Task<IReadOnlyList<SearchResultItem>>[] searches = GetProviders()
                    .Select(provider => SearchProviderAsync(provider, query, request.Token))
                    .ToArray();
                IReadOnlyList<SearchResultItem>[] results = await Task.WhenAll(searches).ConfigureAwait(false);
                request.Token.ThrowIfCancellationRequested();

                return results
                    .Where(items => items != null)
                    .SelectMany(items => items)
                    .Where(item => item != null)
                    .OrderByDescending(item => item.Score)
                    .ToList()
                    .AsReadOnly();
            }

            finally
            {
                lock (sync)
                {
                    if (ReferenceEquals(activeSearch, request))
                    {
                        activeSearch = null;
                    }
                }

                request.Dispose();
            }
        }

        private ISearchProvider[] GetProviders()
        {
            lock (sync)
            {
                return providers.Concat(pluginProviders).ToArray();
            }
        }

        private async Task<IReadOnlyList<SearchResultItem>> SearchProviderAsync(
            ISearchProvider provider,
            string query,
            CancellationToken cancellationToken)
        {
            try
            {
                return await provider.SearchAsync(query, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.Warn("Провайдер поиска \"" + provider.Name + "\" завершился с ошибкой: " + ex.Message);
                return EmptyResults;
            }
        }

        private void CancelActiveSearch()
        {
            CancellationTokenSource previous;
            lock (sync)
            {
                previous = activeSearch;
                activeSearch = null;
            }

            Cancel(previous);
        }

        private static void Cancel(CancellationTokenSource cancellation)
        {
            if (cancellation == null)
            {
                return;
            }

            try
            {
                cancellation.Cancel();
            }
            catch (ObjectDisposedException)
            {
            }
        }
    }
}
