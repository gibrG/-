using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;

namespace Hub7.Core.Services
{
    /// <summary>Заглушка DND до появления платформенной реализации.</summary>
    public sealed class NullDndService : IDndService
    {
        private readonly ILogger logger;

        public NullDndService(ILogger logger)
        {
            this.logger = logger ?? new NullLogger();
        }

        public Task<bool> SetEnabledAsync(bool enabled, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            logger.Warn("Управление режимом «Не беспокоить» не реализовано; действие пропущено.");
            return Task.FromResult(false);
        }
    }
}
