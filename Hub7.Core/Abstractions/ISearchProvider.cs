using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Models;

namespace Hub7.Core.Abstractions
{
    /// <summary>Ищет результаты в одной области данных.</summary>
    public interface ISearchProvider
    {
        string Name { get; }

        Task<IReadOnlyList<SearchResultItem>> SearchAsync(string query, CancellationToken cancellationToken);
    }
}
