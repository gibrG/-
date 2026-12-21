using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Models;

namespace Hub7.Core.Abstractions
{
    /// <summary>Объединяет результаты поиска от провайдеров.</summary>
    public interface ISearchService
    {
        Task<IReadOnlyList<SearchResultItem>> SearchAsync(string query, CancellationToken cancellationToken);

        Task<IReadOnlyList<SearchResultItem>> SearchImmediateAsync(
            string query,
            CancellationToken cancellationToken);
    }
}
