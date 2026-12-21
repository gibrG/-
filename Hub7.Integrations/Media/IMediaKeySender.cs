namespace Hub7.Integrations.Media
{
    public enum MediaKeyCommand
    {
        PlayPause,
        Next,
        Previous
    }

    public interface IMediaKeySender
    {
        bool Send(MediaKeyCommand command);
    }
}
