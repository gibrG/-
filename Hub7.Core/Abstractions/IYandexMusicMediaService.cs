using System;
using System.Threading;
using System.Threading.Tasks;

namespace Hub7.Core.Abstractions
{
    /// <summary>OAuth-операции медиасервиса Яндекс.Музыки.</summary>
    public interface IYandexMusicMediaService : IMediaService, IDisposable
    {
        event EventHandler TokenStatusChanged;

        string LastError { get; }

        string TokenStatus { get; }

        Task<bool> AuthorizeAsync(
            string clientId,
            string clientSecret,
            Action<string, string> verificationRequired,
            CancellationToken cancellationToken);

        Task<bool> ValidateTokenAsync(CancellationToken cancellationToken);

        void Logout();

        void SaveTokenManually(string token);

        void ClearToken();

        void UpdateSettings(string defaultPlaylist);
    }
}
