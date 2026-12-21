using System.Threading;
using System.Threading.Tasks;

namespace Hub7.Core.Abstractions
{
    /// <summary>Управление режимом «Не беспокоить».</summary>
    public interface IDndService
    {
        Task<bool> SetEnabledAsync(bool enabled, CancellationToken cancellationToken);
    }
}
