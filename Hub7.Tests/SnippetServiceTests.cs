using System;
using System.IO;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Services;
using Xunit;

namespace Hub7.Tests
{
    public class SnippetServiceTests : IDisposable
    {
        private readonly string directory;
        private readonly string configPath;

        public SnippetServiceTests()
        {
            directory = Path.Combine(Path.GetTempPath(), "Hub7.SnippetTests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            configPath = Path.Combine(directory, "config.json");
        }

        [Fact]
        public void AddUpdateAndRemove_PersistSnippetChanges()
        {
            ConfigService configService = new ConfigService(configPath);
            Hub7Config config = new Hub7Config();
            config.Settings.SnippetTemplatesSeeded = true;
            FakeClipboardService clipboard = new FakeClipboardService();
            SnippetService service = CreateService(config, configService, clipboard, new FakeTextInsertionService());

            Snippet added = service.Add(new Snippet
            {
                Tag = "git",
                Title = "Status",
                Text = "git status"
            });

            Assert.False(string.IsNullOrWhiteSpace(added.Id));
            Assert.True(service.Update(new Snippet
            {
                Id = added.Id,
                Tag = "git",
                Title = "Status short",
                Text = "git status --short"
            }));
            Assert.Equal("Status short", Assert.Single(configService.Load().Snippets).Title);
            Assert.True(service.Remove(added.Id));
            Assert.Empty(configService.Load().Snippets);
            Assert.False(service.Remove(added.Id));
        }

        [Fact]
        public void InsertSnippet_CopiesTextAndPastesIntoCapturedWindow()
        {
            FakeClipboardService clipboard = new FakeClipboardService();
            FakeTextInsertionService insertion = new FakeTextInsertionService();
            SnippetService service = CreateService(
                new Hub7Config(),
                new ConfigService(configPath),
                clipboard,
                insertion);

            service.CaptureTargetWindow();
            service.InsertSnippet("inserted text");

            Assert.Equal("inserted text", clipboard.Text);
            Assert.Equal(1, insertion.CaptureCount);
            Assert.Equal(1, insertion.PasteCount);
        }

        [Fact]
        public void Constructor_SeedsDefaultTemplatesOnceIntoExistingConfig()
        {
            ConfigService configService = new ConfigService(configPath);
            Hub7Config config = new Hub7Config();
            config.Snippets.Add(new Snippet
            {
                Id = "custom",
                Tag = "custom",
                Title = "Custom",
                Text = "custom text"
            });

            SnippetService service = CreateService(
                config,
                configService,
                new FakeClipboardService(),
                new FakeTextInsertionService());

            Assert.Contains(service.GetAll(), snippet => snippet.Id == "custom");
            Assert.Contains(service.GetAll(), snippet => snippet.Id == "snippet-deepseek-review");
            Assert.Contains(service.GetAll(), snippet => snippet.Id == "snippet-git-check");
            Assert.True(config.Settings.SnippetTemplatesSeeded);
            Assert.True(configService.Load().Settings.SnippetTemplatesSeeded);

            Assert.True(service.Remove("snippet-deepseek-review"));
            SnippetService reopened = CreateService(
                configService.Load(),
                configService,
                new FakeClipboardService(),
                new FakeTextInsertionService());
            Assert.DoesNotContain(reopened.GetAll(), snippet => snippet.Id == "snippet-deepseek-review");
        }

        private SnippetService CreateService(
            Hub7Config config,
            ConfigService configService,
            IClipboardService clipboard,
            ITextInsertionService insertion)
        {
            return new SnippetService(config, configService, clipboard, insertion, new NullLogger());
        }

        public void Dispose()
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, true);
            }
        }

        private sealed class FakeClipboardService : IClipboardService
        {
            public string Text { get; private set; }

            public void SetText(string text)
            {
                Text = text;
            }

            public string GetText()
            {
                return Text;
            }
        }

        private sealed class FakeTextInsertionService : ITextInsertionService
        {
            public int CaptureCount { get; private set; }

            public int PasteCount { get; private set; }

            public void CaptureTargetWindow()
            {
                CaptureCount++;
            }

            public void PasteToCapturedWindow()
            {
                PasteCount++;
            }
        }
    }
}
