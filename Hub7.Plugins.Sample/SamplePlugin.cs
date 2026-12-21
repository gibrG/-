using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Plugins;

namespace Hub7.Plugins.Sample
{
    public sealed class SamplePlugin : IHub7Plugin
    {
        private IPluginHost host;

        public string Name { get { return "Sample"; } }

        public string Version { get { return "1.0"; } }

        public string Description { get { return "Пример действия режима, команды поиска и пункта трея."; } }

        public void Initialize(IPluginHost pluginHost)
        {
            host = pluginHost ?? throw new ArgumentNullException("pluginHost");
            host.RegisterTrayItem("Пример плагина", OnTrayClick);
            host.RegisterSearchProvider(new SampleSearchProvider(host.Logger));
        }

        public IReadOnlyList<PluginAction> GetActions()
        {
            return new[]
            {
                new PluginAction
                {
                    Id = "show-message",
                    Type = "notification",
                    Name = "Показать сообщение в журнале",
                    Description = "Проверяет вызов action из режима.",
                    ExecuteAsync = cancellationToken =>
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        host.Logger.Info("Примерное действие плагина выполнено.");
                        return Task.FromResult(true);
                    }
                }
            };
        }

        public void Dispose()
        {
            host = null;
        }

        private void OnTrayClick()
        {
            host.Logger.Info("Нажат пункт меню примера плагина.");
        }
    }

    public sealed class SampleSearchProvider : ISearchProvider
    {
        private readonly ILogger logger;

        public SampleSearchProvider(ILogger logger)
        {
            this.logger = logger ?? throw new ArgumentNullException("logger");
        }

        public string Name { get { return "Sample plugin"; } }

        public Task<IReadOnlyList<SearchResultItem>> SearchAsync(
            string query,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!string.Equals(query, ">sample", StringComparison.OrdinalIgnoreCase))
                return Task.FromResult<IReadOnlyList<SearchResultItem>>(new SearchResultItem[0]);

            return Task.FromResult<IReadOnlyList<SearchResultItem>>(new[]
            {
                new SearchResultItem
                {
                    Id = "plugin:sample:search",
                    Title = "Пример команды плагина",
                    Subtitle = "Проверить подключение ISearchProvider",
                    Kind = SearchResultKind.Command,
                    Score = 100,
                    Action = _ => logger.Info("Команда поиска примера плагина выполнена.")
                }
            });
        }
    }
}
