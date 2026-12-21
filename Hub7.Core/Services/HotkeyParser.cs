using System;
using System.Globalization;

namespace Hub7.Core.Services
{
    /// <summary>Разбирает поддерживаемые глобальные сочетания клавиш.</summary>
    public static class HotkeyParser
    {
        public const uint ModAlt = 0x0001;
        public const uint ModControl = 0x0002;
        public const uint ModShift = 0x0004;
        public const uint ModWin = 0x0008;

        public static bool TryParse(string gesture, out uint modifiers, out uint virtualKey)
        {
            modifiers = 0;
            virtualKey = 0;
            if (string.IsNullOrWhiteSpace(gesture))
            {
                return false;
            }

            string[] parts = gesture.Split('+');
            if (parts.Length < 2)
            {
                return false;
            }

            bool hasKey = false;
            foreach (string rawPart in parts)
            {
                string part = rawPart.Trim();
                if (part.Length == 0)
                {
                    return false;
                }

                uint modifier;
                if (TryGetModifier(part, out modifier))
                {
                    if ((modifiers & modifier) != 0)
                    {
                        return false;
                    }

                    modifiers |= modifier;
                    continue;
                }

                if (hasKey || !TryGetVirtualKey(part, out virtualKey))
                {
                    return false;
                }

                hasKey = true;
            }

            return hasKey && modifiers != 0;
        }

        private static bool TryGetModifier(string value, out uint modifier)
        {
            switch (value.ToUpperInvariant())
            {
                case "CTRL":
                case "CONTROL":
                    modifier = ModControl;
                    return true;
                case "ALT":
                    modifier = ModAlt;
                    return true;
                case "SHIFT":
                    modifier = ModShift;
                    return true;
                case "WIN":
                case "WINDOWS":
                    modifier = ModWin;
                    return true;
                default:
                    modifier = 0;
                    return false;
            }
        }

        private static bool TryGetVirtualKey(string value, out uint virtualKey)
        {
            virtualKey = 0;
            if (string.Equals(value, "Space", StringComparison.OrdinalIgnoreCase))
            {
                virtualKey = 0x20;
                return true;
            }

            if (value.Length == 1)
            {
                char character = char.ToUpperInvariant(value[0]);
                if (character >= 'A' && character <= 'Z')
                {
                    virtualKey = character;
                    return true;
                }

                if (character >= '0' && character <= '9')
                {
                    virtualKey = character;
                    return true;
                }
            }

            if (value.Length >= 2 &&
                char.ToUpperInvariant(value[0]) == 'F' &&
                int.TryParse(value.Substring(1), NumberStyles.None, CultureInfo.InvariantCulture, out int functionKey) &&
                functionKey >= 1 &&
                functionKey <= 24)
            {
                virtualKey = (uint)(0x70 + functionKey - 1);
                return true;
            }

            return false;
        }
    }
}
