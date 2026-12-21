using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using System.Security;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Hub7.Core.Abstractions;
using Hub7.Core.Services;

namespace Hub7.UI.Services
{
    /// <summary>Отслеживает текст буфера через Win32 listener и резервный опрос.</summary>
    public sealed class ClipboardMonitorService : IDisposable
    {
        private const int ClipboardUpdateMessage = 0x031D;
        private readonly HwndSource source;
        private readonly IntPtr windowHandle;
        private readonly ClipboardHistoryService historyService;
        private readonly IClipboardService clipboardService;
        private readonly ILogger logger;
        private readonly DispatcherTimer pollingTimer;
        private uint lastSequenceNumber;
        private uint lastReadFailureSequence;
        private bool listenerRegistered;
        private bool disposed;

        public ClipboardMonitorService(
            Window owner,
            ClipboardHistoryService historyService,
            IClipboardService clipboardService,
            ILogger logger)
        {
            if (owner == null)
            {
                throw new ArgumentNullException("owner");
            }

            this.historyService = historyService ?? throw new ArgumentNullException("historyService");
            this.clipboardService = clipboardService ?? throw new ArgumentNullException("clipboardService");
            this.logger = logger ?? new NullLogger();

            windowHandle = new WindowInteropHelper(owner).EnsureHandle();
            source = HwndSource.FromHwnd(windowHandle);
            if (source == null)
            {
                throw new InvalidOperationException("Не удалось создать источник сообщений для буфера обмена.");
            }

            source.AddHook(WindowHook);
            lastSequenceNumber = GetClipboardSequenceNumber();
            listenerRegistered = AddClipboardFormatListener(windowHandle);
            if (!listenerRegistered)
            {
                logger.Warn(
                    "AddClipboardFormatListener недоступен; история буфера использует опрос каждые 500 мс. Win32 " +
                    Marshal.GetLastWin32Error() + ".");
            }

            pollingTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(500)
            };
            pollingTimer.Tick += OnPollingTick;
            pollingTimer.Start();
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            pollingTimer.Stop();
            pollingTimer.Tick -= OnPollingTick;
            source.RemoveHook(WindowHook);
            if (listenerRegistered)
            {
                RemoveClipboardFormatListener(windowHandle);
                listenerRegistered = false;
            }
        }

        private IntPtr WindowHook(
            IntPtr hwnd,
            int message,
            IntPtr wParam,
            IntPtr lParam,
            ref bool handled)
        {
            if (message == ClipboardUpdateMessage)
            {
                CaptureIfChanged();
                handled = true;
            }

            return IntPtr.Zero;
        }

        private void OnPollingTick(object sender, EventArgs e)
        {
            CaptureIfChanged();
        }

        private void CaptureIfChanged()
        {
            uint sequenceNumber = GetClipboardSequenceNumber();
            if (sequenceNumber == lastSequenceNumber)
            {
                return;
            }

            string text;
            try
            {
                text = clipboardService.GetText();
            }
            catch (ExternalException ex)
            {
                LogReadFailureOnce(sequenceNumber, "Не удалось прочитать буфер обмена: " + ex.Message);
                return;
            }
            catch (InvalidOperationException ex)
            {
                LogReadFailureOnce(sequenceNumber, "Буфер обмена временно недоступен: " + ex.Message);
                return;
            }

            lastSequenceNumber = sequenceNumber;
            lastReadFailureSequence = 0;
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            try
            {
                historyService.Add(text);
            }
            catch (Exception ex) when (
                ex is IOException ||
                ex is UnauthorizedAccessException ||
                ex is SecurityException ||
                ex is SerializationException)
            {
                logger.Error("Не удалось сохранить историю буфера: " + ex.Message);
            }
        }

        private void LogReadFailureOnce(uint sequenceNumber, string message)
        {
            if (lastReadFailureSequence != sequenceNumber)
            {
                logger.Warn(message);
                lastReadFailureSequence = sequenceNumber;
            }
        }

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AddClipboardFormatListener(IntPtr window);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool RemoveClipboardFormatListener(IntPtr window);

        [DllImport("user32.dll")]
        private static extern uint GetClipboardSequenceNumber();
    }
}
