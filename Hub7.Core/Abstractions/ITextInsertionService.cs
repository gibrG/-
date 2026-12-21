namespace Hub7.Core.Abstractions
{
    /// <summary>Вставляет текст в окно, активное до открытия Hub7.</summary>
    public interface ITextInsertionService
    {
        void CaptureTargetWindow();

        void PasteToCapturedWindow();
    }
}
