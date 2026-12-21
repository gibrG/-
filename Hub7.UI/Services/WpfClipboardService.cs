using System;
using System.Windows;
using Hub7.Core.Abstractions;

namespace Hub7.UI.Services
{
    /// <summary>Работает с буфером обмена WPF-потока.</summary>
    public sealed class WpfClipboardService : IClipboardService
    {
        public void SetText(string text)
        {
            if (!Application.Current.Dispatcher.CheckAccess())
            {
                Application.Current.Dispatcher.Invoke(() => Clipboard.SetText(text ?? string.Empty));
                return;
            }

            Clipboard.SetText(text ?? string.Empty);
        }

        public string GetText()
        {
            if (!Application.Current.Dispatcher.CheckAccess())
            {
                return Application.Current.Dispatcher.Invoke(new Func<string>(GetTextOnDispatcher));
            }

            return GetTextOnDispatcher();
        }

        private static string GetTextOnDispatcher()
        {
            return Clipboard.ContainsText(TextDataFormat.UnicodeText)
                ? Clipboard.GetText(TextDataFormat.UnicodeText)
                : null;
        }
    }
}
