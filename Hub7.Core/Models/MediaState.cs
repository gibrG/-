using System;

namespace Hub7.Core.Models
{
    /// <summary>Доступное состояние текущего медиатрэка.</summary>
    public sealed class MediaState
    {
        public string TrackTitle { get; set; }

        public string Artist { get; set; }

        public bool? IsPlaying { get; set; }

        public TimeSpan? Position { get; set; }

        public TimeSpan? Duration { get; set; }

        public string StatusMessage { get; set; }
    }
}
