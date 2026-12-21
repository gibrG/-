using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Hub7.Core.Abstractions;
using Hub7.Core.Services;

namespace Hub7.UI.Services
{
    /// <summary>Регистрирует Win32-хоткеи для WPF-окна-владельца.</summary>
    public sealed class HotkeyService : IHotkeyService
    {
        private const int WmHotkey = 0x0312;
        private readonly Dictionary<string, Registration> registrations =
            new Dictionary<string, Registration>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<int, Registration> registrationsByNativeId =
            new Dictionary<int, Registration>();
        private readonly HwndSource source;
        private readonly IntPtr handle;
        private readonly ILogger logger;
        private int nextNativeId = 1;

        public HotkeyService(Window window, ILogger logger)
        {
            if (window == null)
            {
                throw new ArgumentNullException("window");
            }

            this.logger = logger ?? new NullLogger();
            handle = new WindowInteropHelper(window).EnsureHandle();
            source = HwndSource.FromHwnd(handle);
            if (source == null)
            {
                throw new InvalidOperationException("Не удалось получить WPF HwndSource.");
            }

            source.AddHook(WindowHook);
        }

        public bool Register(string id, string gesture, Action callback)
        {
            if (string.IsNullOrWhiteSpace(id) || callback == null)
            {
                logger.Warn("Хоткей не зарегистрирован: не задан идентификатор или callback.");
                return false;
            }

            if (registrations.ContainsKey(id))
            {
                logger.Warn("Хоткей с идентификатором \"" + id + "\" уже зарегистрирован.");
                return false;
            }

            uint modifiers;
            uint virtualKey;
            if (!HotkeyParser.TryParse(gesture, out modifiers, out virtualKey))
            {
                logger.Warn("Некорректный формат хоткея \"" + gesture + "\".");
                return false;
            }

            int nativeId = nextNativeId++;
            if (!RegisterHotKey(handle, nativeId, modifiers, virtualKey))
            {
                logger.Warn(
                    "Не удалось зарегистрировать хоткей \"" + gesture +
                    "\" (Win32 " + Marshal.GetLastWin32Error() + ").");
                return false;
            }

            Registration registration = new Registration(nativeId, callback);
            registrations.Add(id, registration);
            registrationsByNativeId.Add(nativeId, registration);
            return true;
        }

        public void Unregister(string id)
        {
            Registration registration;
            if (id == null || !registrations.TryGetValue(id, out registration))
            {
                return;
            }

            UnregisterNative(registration.NativeId);
            registrations.Remove(id);
            registrationsByNativeId.Remove(registration.NativeId);
        }

        public void UnregisterAll()
        {
            foreach (Registration registration in registrations.Values)
            {
                UnregisterNative(registration.NativeId);
            }

            registrations.Clear();
            registrationsByNativeId.Clear();
        }

        public void Dispose()
        {
            UnregisterAll();
            source.RemoveHook(WindowHook);
        }

        private IntPtr WindowHook(
            IntPtr hwnd,
            int message,
            IntPtr wParam,
            IntPtr lParam,
            ref bool handled)
        {
            if (message == WmHotkey)
            {
                Registration registration;
                if (registrationsByNativeId.TryGetValue(wParam.ToInt32(), out registration))
                {
                    handled = true;
                    try
                    {
                        registration.Callback();
                    }
                    catch (Exception ex)
                    {
                        logger.Error("Ошибка callback хоткея: " + ex.Message);
                    }
                }
            }

            return IntPtr.Zero;
        }

        private void UnregisterNative(int nativeId)
        {
            if (!UnregisterHotKey(handle, nativeId))
            {
                logger.Warn(
                    "Не удалось снять регистрацию хоткея (Win32 " +
                    Marshal.GetLastWin32Error() + ").");
            }
        }

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private sealed class Registration
        {
            public Registration(int nativeId, Action callback)
            {
                NativeId = nativeId;
                Callback = callback;
            }

            public int NativeId { get; private set; }

            public Action Callback { get; private set; }
        }
    }
}
