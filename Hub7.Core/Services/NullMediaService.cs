using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;

namespace Hub7.Core.Services
{
    /// <summary>Заглушка медиасервиса до появления платформенной реализации.</summary>
    public sealed class NullMediaService : IMediaService
    {
        private readonly ILogger logger;

        public NullMediaService(ILogger logger)
        {
            this.logger = logger ?? new NullLogger();
        }

        public bool IsAuthorized
        {
            get { return false; }
        }

        public Task<bool> PlayAsync(CancellationToken cancellationToken)
        {
            return Unsupported(cancellationToken);
        }

        public Task<bool> PauseAsync(CancellationToken cancellationToken)
        {
            return Unsupported(cancellationToken);
        }

        public Task<bool> NextAsync(CancellationToken cancellationToken)
        {
            return Unsupported(cancellationToken);
        }

        public Task<bool> PrevAsync(CancellationToken cancellationToken)
        {
            return Unsupported(cancellationToken);
        }

        public Task<bool> PlayPlaylistAsync(string playlistUrlOrId, CancellationToken cancellationToken)
        {
            return Unsupported(cancellationToken);
        }

        public Task<MediaState> GetStateAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new MediaState { StatusMessage = "Медиасервис не настроен." });
        }

        public Task<bool> PlayAsync(string playlist, CancellationToken cancellationToken)
        {
            return string.IsNullOrWhiteSpace(playlist)
                ? PlayAsync(cancellationToken)
                : PlayPlaylistAsync(playlist, cancellationToken);
        }

        public Task<bool> ExecuteCommandAsync(string command, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            logger.Warn("Управление музыкой не реализовано; команда пропущена.");
            return Task.FromResult(false);
        }

        private Task<bool> Unsupported(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            logger.Warn("Управление музыкой не реализовано; действие пропущено.");
            return Task.FromResult(false);
        }
    }
}
