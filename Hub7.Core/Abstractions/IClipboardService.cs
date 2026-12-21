namespace Hub7.Core.Abstractions
{
    /// <summary>Записывает текст в системный буфер обмена.</summary>
    public interface IClipboardService
    {
        void SetText(string text);

        string GetText();
    }
}
