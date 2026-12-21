using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;

namespace Hub7.Core.Services
{
    /// <summary>Ищет сниппеты по тегу, заголовку и содержимому.</summary>
    public sealed class SnippetsProvider : ISearchProvider
    {
        private readonly SnippetService snippetService;

        public SnippetsProvider(SnippetService snippetService)
        {
            this.snippetService = snippetService ?? throw new ArgumentNullException("snippetService");
        }

        public string Name
        {
            get { return "Snippets"; }
        }

        public Task<IReadOnlyList<SearchResultItem>> SearchAsync(
            string query,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            List<SearchResultItem> results = new List<SearchResultItem>();
            if (string.IsNullOrWhiteSpace(query))
            {
                return Task.FromResult<IReadOnlyList<SearchResultItem>>(results);
            }

            foreach (Snippet snippet in snippetService.GetAll())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (snippet == null)
                {
                    continue;
                }

                bool tagMatch = Contains(snippet.Tag, query);
                bool titleMatch = Contains(snippet.Title, query);
                bool textMatch = Contains(snippet.Text, query);
                if (!tagMatch && !titleMatch && !textMatch)
                {
                    continue;
                }

                Snippet captured = snippet;
                results.Add(new SearchResultItem
                {
                    Id = "snippet:" + snippet.Id,
                    Title = snippet.Title ?? snippet.Tag ?? "Сниппет",
                    Subtitle = snippet.Tag ?? string.Empty,
                    Kind = SearchResultKind.Snippet,
                    Score = titleMatch ? 70 : tagMatch ? 60 : 40,
                    Action = _ =>
                    {
                        snippetService.InsertSnippet(captured.Text ?? string.Empty);
                    }
                });
            }

            return Task.FromResult<IReadOnlyList<SearchResultItem>>(results);
        }

        private static bool Contains(string value, string query)
        {
            return !string.IsNullOrEmpty(value) &&
                   value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
