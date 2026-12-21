using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Models;

namespace Hub7.Core.Abstractions
{
    /// <summary>Выполняет действия режима.</summary>
    public interface IModeService
    {
        Task<ModeExecutionResult> ExecuteAsync(Mode mode, CancellationToken cancellationToken);

        void UpdateConfig(Hub7Config config);
    }
}
