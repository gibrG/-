using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Security;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;

namespace Hub7.Core.Services
{
    /// <summary>Управляет сниппетами и вставляет выбранный текст в целевое окно.</summary>
    public sealed class SnippetService
    {
        private readonly object sync = new object();
        private readonly ConfigService configService;
        private readonly IClipboardService clipboardService;
        private readonly ITextInsertionService textInsertionService;
        private readonly ILogger logger;
        private Hub7Config config;

        public SnippetService(
            Hub7Config config,
            ConfigService configService,
            IClipboardService clipboardService,
            ITextInsertionService textInsertionService,
            ILogger logger)
        {
            this.config = config ?? throw new ArgumentNullException("config");
            this.configService = configService ?? throw new ArgumentNullException("configService");
            this.clipboardService = clipboardService ?? throw new ArgumentNullException("clipboardService");
            this.textInsertionService = textInsertionService ?? throw new ArgumentNullException("textInsertionService");
            this.logger = logger ?? new NullLogger();
            if (this.config.Snippets == null)
            {
                this.config.Snippets = new List<Snippet>();
            }

            if (this.config.Settings == null)
            {
                this.config.Settings = new Hub7Settings();
            }

            SeedDefaultTemplates();
        }

        public IReadOnlyList<Snippet> GetAll()
        {
            lock (sync)
            {
                List<Snippet> result = new List<Snippet>();
                foreach (Snippet snippet in config.Snippets)
                {
                    if (snippet != null)
                    {
                        result.Add(Clone(snippet));
                    }
                }

                return result.AsReadOnly();
            }
        }

        public Snippet Add(Snippet snippet)
        {
            if (snippet == null)
            {
                throw new ArgumentNullException("snippet");
            }

            lock (sync)
            {
                List<Snippet> previous = CloneSnippets(config.Snippets);
                Snippet added = Clone(snippet);
                if (string.IsNullOrWhiteSpace(added.Id))
                {
                    added.Id = Guid.NewGuid().ToString("N");
                }

                if (FindIndex(added.Id) >= 0)
                {
                    throw new ArgumentException("Сниппет с таким Id уже существует.", "snippet");
                }

                config.Snippets.Add(added);
                SaveWithRollback(previous);
                logger.Info("Добавлен сниппет \"" + added.Title + "\".");
                return Clone(added);
            }
        }

        public bool Update(Snippet snippet)
        {
            if (snippet == null)
            {
                throw new ArgumentNullException("snippet");
            }

            if (string.IsNullOrWhiteSpace(snippet.Id))
            {
                throw new ArgumentException("Для изменения сниппета нужен Id.", "snippet");
            }

            lock (sync)
            {
                int index = FindIndex(snippet.Id);
                if (index < 0)
                {
                    return false;
                }

                List<Snippet> previous = CloneSnippets(config.Snippets);
                config.Snippets[index] = Clone(snippet);
                SaveWithRollback(previous);
                logger.Info("Изменён сниппет \"" + snippet.Title + "\".");
                return true;
            }
        }

        public bool Remove(string id)
        {
            lock (sync)
            {
                int index = FindIndex(id);
                if (index < 0)
                {
                    return false;
                }

                List<Snippet> previous = CloneSnippets(config.Snippets);
                string title = config.Snippets[index].Title;
                config.Snippets.RemoveAt(index);
                SaveWithRollback(previous);
                logger.Info("Удалён сниппет \"" + title + "\".");
                return true;
            }
        }

        public void UpdateConfig(Hub7Config updatedConfig)
        {
            if (updatedConfig == null)
            {
                throw new ArgumentNullException("updatedConfig");
            }

            lock (sync)
            {
                if (updatedConfig.Snippets == null)
                {
                    updatedConfig.Snippets = new List<Snippet>();
                }

                config = updatedConfig;
            }
        }

        public void CaptureTargetWindow()
        {
            textInsertionService.CaptureTargetWindow();
        }

        public void InsertSnippet(string text)
        {
            if (text == null)
            {
                throw new ArgumentNullException("text");
            }

            clipboardService.SetText(text);
            textInsertionService.PasteToCapturedWindow();
            logger.Info("Сниппет вставлен в активное окно.");
        }

        private int FindIndex(string id)
        {
            return config.Snippets.FindIndex(snippet =>
                snippet != null &&
                string.Equals(snippet.Id, id, StringComparison.OrdinalIgnoreCase));
        }

        private void SeedDefaultTemplates()
        {
            if (config.Settings.SnippetTemplatesSeeded)
            {
                return;
            }

            foreach (Snippet template in ConfigService.CreateDefault().Snippets)
            {
                if (FindIndex(template.Id) < 0)
                {
                    config.Snippets.Add(Clone(template));
                }
            }

            config.Settings.SnippetTemplatesSeeded = true;
            try
            {
                configService.Save(config);
            }
            catch (Exception ex) when (
                ex is IOException ||
                ex is UnauthorizedAccessException ||
                ex is SecurityException ||
                ex is SerializationException)
            {
                config.Settings.SnippetTemplatesSeeded = false;
                logger.Error("Не удалось сохранить стандартные сниппеты: " + ex.Message);
                return;
            }

            logger.Info("Добавлены стандартные сниппеты DeepSeek и Git.");
        }

        private void SaveWithRollback(List<Snippet> previous)
        {
            try
            {
                configService.Save(config);
            }
            catch
            {
                config.Snippets = previous;
                throw;
            }
        }

        private static List<Snippet> CloneSnippets(IEnumerable<Snippet> snippets)
        {
            List<Snippet> result = new List<Snippet>();
            foreach (Snippet snippet in snippets)
            {
                result.Add(snippet == null ? null : Clone(snippet));
            }

            return result;
        }

        private static Snippet Clone(Snippet snippet)
        {
            return new Snippet
            {
                Id = snippet.Id,
                Tag = snippet.Tag,
                Title = snippet.Title,
                Text = snippet.Text
            };
        }
    }
}
