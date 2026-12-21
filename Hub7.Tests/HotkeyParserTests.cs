using Hub7.Core.Services;
using Xunit;

namespace Hub7.Tests
{
    public class HotkeyParserTests
    {
        [Theory]
        [InlineData("Ctrl+Alt+1", HotkeyParser.ModControl | HotkeyParser.ModAlt, '1')]
        [InlineData("Ctrl+Shift+F5", HotkeyParser.ModControl | HotkeyParser.ModShift, 0x74)]
        [InlineData("Win+D", HotkeyParser.ModWin, 'D')]
        [InlineData("Ctrl+Space", HotkeyParser.ModControl, 0x20)]
        public void TryParse_ParsesSupportedGestures(string gesture, uint expectedModifiers, uint expectedKey)
        {
            uint modifiers;
            uint virtualKey;

            bool parsed = HotkeyParser.TryParse(gesture, out modifiers, out virtualKey);

            Assert.True(parsed);
            Assert.Equal(expectedModifiers, modifiers);
            Assert.Equal(expectedKey, virtualKey);
        }

        [Theory]
        [InlineData("")]
        [InlineData("Ctrl")]
        [InlineData("Ctrl+")]
        [InlineData("Ctrl+Alt+1+A")]
        [InlineData("Ctrl+Ctrl+1")]
        [InlineData("Unknown+A")]
        [InlineData("F25+Ctrl")]
        public void TryParse_RejectsMalformedGestures(string gesture)
        {
            uint modifiers;
            uint virtualKey;

            Assert.False(HotkeyParser.TryParse(gesture, out modifiers, out virtualKey));
        }
    }
}
