using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;

namespace Hub7.Core.Services
{
    /// <summary>Ищет приложения, описанные в конфигурации Hub7.</summary>
    public sealed class AppsProvider : ISearchProvider
    {
        private readonly Hub7Config config;
        private readonly IProcessService processService;
        private readonly ILogger logger;

        public AppsProvider(Hub7Config config, IProcessService processService, ILogger logger)
        {
            this.config = config ?? throw new ArgumentNullException("config");
            this.processService = processService ?? throw new ArgumentNullException("processService");
            this.logger = logger ?? new NullLogger();
        }

        public string Name
        {
            get { return "Apps"; }
        }

        public Task<IReadOnlyList<SearchResultItem>> SearchAsync(
            string query,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(query))
            {
                return Task.FromResult<IReadOnlyList<SearchResultItem>>(new List<SearchResultItem>());
            }

            List<SearchResultItem> results = new List<SearchResultItem>();
            foreach (AppEntry app in config.Apps ?? new List<AppEntry>())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (app == null)
                {
                    continue;
                }

                bool nameMatch = Contains(app.Name, query);
                bool pathMatch = Contains(app.Path, query);
                if (!nameMatch && !pathMatch)
                {
                    continue;
                }

                int score = string.Equals(app.Name, query, StringComparison.OrdinalIgnoreCase)
                    ? 100
                    : nameMatch && app.Name.StartsWith(query, StringComparison.OrdinalIgnoreCase)
                        ? 80
                        : nameMatch ? 60 : 35;
                AppEntry captured = app;
                results.Add(new SearchResultItem
                {
                    Id = "app:" + app.Id,
                    Title = app.Name ?? app.Path,
                    Subtitle = app.Path ?? string.Empty,
                    Kind = SearchResultKind.App,
                    Score = score,
                    Action = _ =>
                    {
                        if (!processService.Start(captured))
                        {
                            logger.Warn("Не удалось запустить приложение \"" + captured.Name + "\".");
                        }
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
