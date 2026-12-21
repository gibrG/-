using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Models;

namespace Hub7.Core.Abstractions
{
    /// <summary>Управление воспроизведением музыки.</summary>
    public interface IMediaService
    {
        bool IsAuthorized { get; }

        Task<bool> PlayAsync(CancellationToken cancellationToken);

        Task<bool> PauseAsync(CancellationToken cancellationToken);

        Task<bool> NextAsync(CancellationToken cancellationToken);

        Task<bool> PrevAsync(CancellationToken cancellationToken);

        Task<bool> PlayPlaylistAsync(string playlistUrlOrId, CancellationToken cancellationToken);

        Task<MediaState> GetStateAsync(CancellationToken cancellationToken);

        Task<bool> PlayAsync(string playlist, CancellationToken cancellationToken);

        Task<bool> ExecuteCommandAsync(string command, CancellationToken cancellationToken);
    }
}
