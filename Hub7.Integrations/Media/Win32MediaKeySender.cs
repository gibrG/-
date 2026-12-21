using System;
using System.Runtime.InteropServices;

namespace Hub7.Integrations.Media
{
    /// <summary>Отправляет стандартные мультимедийные клавиши Windows.</summary>
    public sealed class Win32MediaKeySender : IMediaKeySender
    {
        private const uint KeyUp = 0x0002;
        private const byte MediaNextTrack = 0xB0;
        private const byte MediaPreviousTrack = 0xB1;
        private const byte MediaPlayPause = 0xB3;

        public bool Send(MediaKeyCommand command)
        {
            byte key;
            switch (command)
            {
                case MediaKeyCommand.PlayPause:
                    key = MediaPlayPause;
                    break;
                case MediaKeyCommand.Next:
                    key = MediaNextTrack;
                    break;
                case MediaKeyCommand.Previous:
                    key = MediaPreviousTrack;
                    break;
                default:
                    return false;
            }

            try
            {
                keybd_event(key, 0, 0, UIntPtr.Zero);
                keybd_event(key, 0, KeyUp, UIntPtr.Zero);
                return true;
            }
            catch (DllNotFoundException)
            {
                return false;
            }
            catch (EntryPointNotFoundException)
            {
                return false;
            }
            catch (BadImageFormatException)
            {
                return false;
            }
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern void keybd_event(
            byte virtualKey,
            byte scanCode,
            uint flags,
            UIntPtr extraInfo);
    }
}
