using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Hub7.Core.Abstractions;

namespace Hub7.UI.Services
{
    /// <summary>Возвращает фокус в ранее активное окно и отправляет Ctrl+V.</summary>
    public sealed class Win32TextInsertionService : ITextInsertionService
    {
        private const uint InputKeyboard = 1;
        private const uint KeyUp = 0x0002;
        private const ushort VirtualKeyControl = 0x11;
        private const ushort VirtualKeyV = 0x56;
        private IntPtr targetWindow;

        public void CaptureTargetWindow()
        {
            targetWindow = GetForegroundWindow();
            if (targetWindow == IntPtr.Zero)
            {
                throw new InvalidOperationException("Не удалось определить окно для вставки.");
            }
        }

        public void PasteToCapturedWindow()
        {
            if (targetWindow == IntPtr.Zero)
            {
                throw new InvalidOperationException("Сначала выберите окно для вставки текста.");
            }

            if (!SetForegroundWindow(targetWindow) && GetForegroundWindow() != targetWindow)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Не удалось активировать окно для вставки.");
            }

            INPUT[] inputs =
            {
                CreateKeyboardInput(VirtualKeyControl, 0),
                CreateKeyboardInput(VirtualKeyV, 0),
                CreateKeyboardInput(VirtualKeyV, KeyUp),
                CreateKeyboardInput(VirtualKeyControl, KeyUp)
            };
            uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
            if (sent != inputs.Length)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Не удалось отправить сочетание Ctrl+V.");
            }
        }

        private static INPUT CreateKeyboardInput(ushort virtualKey, uint flags)
        {
            return new INPUT
            {
                Type = InputKeyboard,
                Union = new InputUnion
                {
                    Keyboard = new KEYBDINPUT
                    {
                        VirtualKey = virtualKey,
                        Flags = flags
                    }
                }
            };
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct INPUT
        {
            public uint Type;
            public InputUnion Union;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)]
            public MOUSEINPUT Mouse;

            [FieldOffset(0)]
            public KEYBDINPUT Keyboard;

            [FieldOffset(0)]
            public HARDWAREINPUT Hardware;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MOUSEINPUT
        {
            public int X;
            public int Y;
            public uint MouseData;
            public uint Flags;
            public uint Time;
            public UIntPtr ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KEYBDINPUT
        {
            public ushort VirtualKey;
            public ushort ScanCode;
            public uint Flags;
            public uint Time;
            public UIntPtr ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct HARDWAREINPUT
        {
            public uint Message;
            public ushort ParameterLow;
            public ushort ParameterHigh;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetForegroundWindow(IntPtr window);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint numberOfInputs, INPUT[] inputs, int sizeOfInput);
    }
}
