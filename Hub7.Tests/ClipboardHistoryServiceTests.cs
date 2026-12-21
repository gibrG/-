using System;
using System.IO;
using System.Linq;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Services;
using Xunit;

namespace Hub7.Tests
{
    public class ClipboardHistoryServiceTests : IDisposable
    {
        private readonly string directory;

        public ClipboardHistoryServiceTests()
        {
            directory = Path.Combine(Path.GetTempPath(), "Hub7.ClipboardTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
        }

        [Fact]
        public void Add_DeduplicatesTextAndMovesExistingEntryToFront()
        {
            ClipboardHistoryService service = CreateService(10);

            ClipboardEntry first = service.Add("same text");
            ClipboardEntry second = service.Add("newer text");
            ClipboardEntry duplicate = service.Add("same text");

            Assert.Equal(first.Id, duplicate.Id);
            Assert.Equal("same text", service.GetHistory()[0].Text);
            Assert.Equal(2, service.GetHistory().Count);
            Assert.True(duplicate.Timestamp >= first.Timestamp);
            Assert.NotEqual(second.Id, duplicate.Id);
        }

        [Fact]
        public void Add_EnforcesLimitWithoutEvictingPinnedEntries()
        {
            ClipboardHistoryService service = CreateService(3);
            ClipboardEntry pinned = service.Add("pinned");
            service.Add("older");
            service.Pin(pinned.Id);
            service.Add("middle");

            service.Add("new");
            service.Add("newest");

            Assert.Equal(3, service.GetHistory().Count);
            Assert.Contains(service.GetHistory(), entry => entry.Id == pinned.Id);
            Assert.Equal(new[] { "newest", "new", "pinned" },
                service.GetHistory().Select(entry => entry.Text).ToArray());
        }

        [Theory]
        [InlineData("https://example.com", ClipboardEntryKind.Url)]
        [InlineData("class Example { }", ClipboardEntryKind.Code)]
        [InlineData("git status", ClipboardEntryKind.Text)]
        public void Add_DetectsClipboardEntryKind(string text, ClipboardEntryKind expected)
        {
            ClipboardEntry entry = CreateService(10).Add(text);

            Assert.Equal(expected, entry.Kind);
        }

        [Fact]
        public void PinUnpinRemoveAndClear_UpdateStoredHistory()
        {
            ClipboardHistoryService service = CreateService(10);
            ClipboardEntry first = service.Add("first");
            ClipboardEntry second = service.Add("second");

            Assert.True(service.Pin(first.Id));
            Assert.True(service.GetHistory().Single(entry => entry.Id == first.Id).IsPinned);
            Assert.True(service.Unpin(first.Id));
            Assert.False(service.GetHistory().Single(entry => entry.Id == first.Id).IsPinned);
            Assert.True(service.Remove(second.Id));
            Assert.False(service.Remove("missing"));
            service.Pin(first.Id);
            service.Clear();

            Assert.Empty(service.GetHistory());
        }

        [Fact]
        public void History_PersistsEntriesAcrossServiceInstances()
        {
            ClipboardHistoryService service = CreateService(10);
            ClipboardEntry original = service.Add("persist this code { value; }");
            service.Pin(original.Id);

            ClipboardHistoryService loaded = CreateService(10);

            ClipboardEntry restored = Assert.Single(loaded.GetHistory());
            Assert.Equal(original.Id, restored.Id);
            Assert.Equal(original.Text, restored.Text);
            Assert.Equal(ClipboardEntryKind.Code, restored.Kind);
            Assert.True(restored.IsPinned);
        }

        private ClipboardHistoryService CreateService(int maximum)
        {
            return new ClipboardHistoryService(
                Path.Combine(directory, "clipboard.json"),
                maximum,
                new NullLogger());
        }

        public void Dispose()
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }
    }
}
