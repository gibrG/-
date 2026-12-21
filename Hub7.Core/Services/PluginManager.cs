using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Hub7.Core.Abstractions;
using Hub7.Core.Models;
using Hub7.Core.Plugins;

namespace Hub7.Core.Services
{
    public sealed class PluginManager : IDisposable
    {
        private readonly string pluginDirectory;
        private readonly ILogger logger;
        private readonly IProcessService processService;
        private readonly IMediaService mediaService;
        private readonly IVpnProvider vpnProvider;
        private readonly IClipboardService clipboardService;
        private readonly Dictionary<string, PluginAction> actions =
            new Dictionary<string, PluginAction>(StringComparer.OrdinalIgnoreCase);
        private readonly List<IHub7Plugin> instances = new List<IHub7Plugin>();
        private readonly List<PluginInfo> pluginInfos = new List<PluginInfo>();
        private readonly List<ISearchProvider> searchProviders = new List<ISearchProvider>();
        private readonly List<PluginTrayItem> trayItems = new List<PluginTrayItem>();
        private Hub7Config config;
        private bool disposed;

        public PluginManager(
            Hub7Config config,
            IProcessService processService,
            IMediaService mediaService,
            IVpnProvider vpnProvider,
            IClipboardService clipboardService,
            ILogger logger,
            string pluginDirectory = null)
        {
            this.config = config ?? throw new ArgumentNullException("config");
            this.processService = processService ?? throw new ArgumentNullException("processService");
            this.mediaService = mediaService ?? throw new ArgumentNullException("mediaService");
            this.vpnProvider = vpnProvider ?? throw new ArgumentNullException("vpnProvider");
            this.clipboardService = clipboardService ?? throw new ArgumentNullException("clipboardService");
            this.logger = logger ?? new NullLogger();
            this.pluginDirectory = Path.GetFullPath(pluginDirectory ??
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "Hub7",
                    "plugins"));
        }

        public event EventHandler Reloaded;

        public event EventHandler Reloading;

        public string PluginDirectory
        {
            get { return pluginDirectory; }
        }

        public IReadOnlyList<PluginInfo> Plugins
        {
            get { return pluginInfos.AsReadOnly(); }
        }

        public IReadOnlyList<ISearchProvider> SearchProviders
        {
            get { return searchProviders.ToArray(); }
        }

        public IReadOnlyList<PluginTrayItem> TrayItems
        {
            get { return trayItems.ToArray(); }
        }

        public IReadOnlyList<PluginAction> GetActions()
        {
            return actions.Values.ToArray();
        }

        public void UpdateConfig(Hub7Config updatedConfig)
        {
            config = updatedConfig ?? throw new ArgumentNullException("updatedConfig");
        }

        public void Reload()
        {
            if (disposed) throw new ObjectDisposedException("PluginManager");
            EventHandler reloading = Reloading;
            if (reloading != null) reloading(this, EventArgs.Empty);
            DisposeInstances();
            pluginInfos.Clear();
            searchProviders.Clear();
            trayItems.Clear();
            actions.Clear();

            try
            {
                Directory.CreateDirectory(pluginDirectory);
                foreach (string assemblyPath in Directory.GetFiles(
                    pluginDirectory,
                    "*.dll",
                    SearchOption.TopDirectoryOnly).OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
                {
                    LoadAssembly(assemblyPath);
                }
            }
            catch (Exception ex)
            {
                AddFailure(pluginDirectory, ex);
            }

            EventHandler handler = Reloaded;
            if (handler != null) handler(this, EventArgs.Empty);
        }

        public async Task<bool> ExecuteActionAsync(string actionId, CancellationToken cancellationToken)
        {
            PluginAction action;
            if (string.IsNullOrWhiteSpace(actionId) || !actions.TryGetValue(actionId, out action))
            {
                throw new InvalidOperationException("Действие плагина не найдено: " + actionId);
            }

            cancellationToken.ThrowIfCancellationRequested();
            return await action.ExecuteAsync(cancellationToken).ConfigureAwait(false);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            DisposeInstances();
            pluginInfos.Clear();
            searchProviders.Clear();
            trayItems.Clear();
            actions.Clear();
        }

        private void LoadAssembly(string assemblyPath)
        {
            Assembly assembly;
            Type[] types;
            try
            {
                assembly = Assembly.LoadFrom(assemblyPath);
                types = GetLoadableTypes(assembly);
            }
            catch (Exception ex)
            {
                AddFailure(assemblyPath, ex);
                return;
            }

            Type[] pluginTypes = types
                .Where(type => type != null && !type.IsAbstract && !type.IsInterface &&
                               typeof(IHub7Plugin).IsAssignableFrom(type))
                .ToArray();
            if (pluginTypes.Length == 0)
            {
                logger.Warn("В DLL плагина не найден IHub7Plugin: " + Path.GetFileName(assemblyPath));
                pluginInfos.Add(new PluginInfo
                {
                    Name = Path.GetFileName(assemblyPath),
                    AssemblyPath = assemblyPath,
                    Status = "Нет реализации IHub7Plugin",
                    Actions = new PluginAction[0]
                });
                return;
            }

            foreach (Type pluginType in pluginTypes)
            {
                LoadPlugin(assemblyPath, pluginType);
            }
        }

        private void LoadPlugin(string assemblyPath, Type pluginType)
        {
            IHub7Plugin plugin = null;
            try
            {
                plugin = (IHub7Plugin)Activator.CreateInstance(pluginType);
                if (plugin == null) throw new InvalidOperationException("Не удалось создать плагин.");

                PluginHost host = new PluginHost(
                    logger,
                    processService,
                    mediaService,
                    vpnProvider,
                    clipboardService,
                    () => config);
                plugin.Initialize(host);
                if (string.IsNullOrWhiteSpace(plugin.Name))
                    throw new InvalidDataException("Плагин не указал Name.");

                List<PluginAction> pluginActions = new List<PluginAction>();
                pluginActions.AddRange(host.ModeActions);
                IReadOnlyList<PluginAction> declaredActions = plugin.GetActions();
                if (declaredActions != null) pluginActions.AddRange(declaredActions);
                List<PluginAction> acceptedActions = new List<PluginAction>();
                string pluginId = Path.GetFileNameWithoutExtension(assemblyPath) + ":" + plugin.Name;
                foreach (PluginAction action in pluginActions)
                {
                    if (action == null || string.IsNullOrWhiteSpace(action.Id) ||
                        string.IsNullOrWhiteSpace(action.Name) || action.ExecuteAsync == null)
                    {
                        logger.Warn("Плагин \"" + plugin.Name + "\" объявил некорректное действие.");
                        continue;
                    }

                    PluginAction namespaced = new PluginAction
                    {
                        Id = pluginId + "/" + action.Id,
                        Type = action.Type,
                        Name = action.Name,
                        Description = action.Description,
                        ExecuteAsync = action.ExecuteAsync
                    };
                    if (actions.ContainsKey(namespaced.Id))
                    {
                        logger.Warn("Повторяющийся ID действия плагина: " + namespaced.Id);
                        continue;
                    }

                    actions.Add(namespaced.Id, namespaced);
                    acceptedActions.Add(namespaced);
                }

                searchProviders.AddRange(host.SearchProviders);
                trayItems.AddRange(host.TrayItems);
                instances.Add(plugin);
                pluginInfos.Add(new PluginInfo
                {
                    PluginId = pluginId,
                    Name = plugin.Name,
                    Version = plugin.Version,
                    Description = plugin.Description,
                    AssemblyPath = assemblyPath,
                    Status = "Загружен",
                    Actions = acceptedActions.AsReadOnly()
                });
            }
            catch (Exception ex)
            {
                DisposeFailedPlugin(plugin, pluginType.FullName);
                AddFailure(assemblyPath, ex, pluginType.FullName);
            }
        }

        private void AddFailure(string assemblyPath, Exception exception, string typeName = null)
        {
            string message = exception.GetBaseException().Message;
            string name = string.IsNullOrWhiteSpace(typeName)
                ? Path.GetFileName(assemblyPath)
                : typeName;
            logger.Error("Не удалось загрузить плагин \"" + name + "\": " + message);
            pluginInfos.Add(new PluginInfo
            {
                Name = name,
                AssemblyPath = assemblyPath,
                Status = "Ошибка: " + message,
                Actions = new PluginAction[0]
            });
        }

        private void DisposeInstances()
        {
            for (int index = instances.Count - 1; index >= 0; index--)
            {
                try
                {
                    instances[index].Dispose();
                }
                catch (Exception ex)
                {
                    logger.Warn("Ошибка Dispose плагина: " + ex.Message);
                }
            }

            instances.Clear();
        }

        private void DisposeFailedPlugin(IHub7Plugin plugin, string typeName)
        {
            if (plugin == null) return;
            try
            {
                plugin.Dispose();
            }
            catch (Exception ex)
            {
                logger.Warn("Ошибка Dispose плагина \"" + typeName + "\": " + ex.Message);
            }
        }

        private Type[] GetLoadableTypes(Assembly assembly)
        {
            try
            {
                return assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                foreach (Exception loaderException in ex.LoaderExceptions ?? new Exception[0])
                {
                    if (loaderException != null)
                        logger.Warn("Не удалось разрешить тип плагина: " + loaderException.Message);
                }

                return ex.Types;
            }
        }

        private sealed class PluginHost : IPluginHost
        {
            public PluginHost(
                ILogger logger,
                IProcessService processService,
                IMediaService mediaService,
                IVpnProvider vpnProvider,
                IClipboardService clipboardService,
                Func<Hub7Config> configProvider)
            {
                Logger = logger;
                ProcessService = processService;
                MediaService = mediaService;
                VpnProvider = vpnProvider;
                ClipboardService = clipboardService;
                this.configProvider = configProvider;
            }

            private readonly Func<Hub7Config> configProvider;

            public ILogger Logger { get; private set; }

            public IProcessService ProcessService { get; private set; }

            public IMediaService MediaService { get; private set; }

            public IVpnProvider VpnProvider { get; private set; }

            public IClipboardService ClipboardService { get; private set; }

            public Hub7Config Config { get { return configProvider(); } }

            public List<ISearchProvider> SearchProviders { get; private set; } =
                new List<ISearchProvider>();

            public List<PluginTrayItem> TrayItems { get; private set; } =
                new List<PluginTrayItem>();

            public List<PluginAction> ModeActions { get; private set; } =
                new List<PluginAction>();

            public void RegisterSearchProvider(ISearchProvider provider)
            {
                if (provider == null) throw new ArgumentNullException("provider");
                SearchProviders.Add(provider);
            }

            public void RegisterTrayItem(string title, Action onClick)
            {
                if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("Название пункта не задано.", "title");
                if (onClick == null) throw new ArgumentNullException("onClick");
                TrayItems.Add(new PluginTrayItem { Title = title, OnClick = onClick });
            }

            public void RegisterModeAction(PluginAction action)
            {
                if (action == null) throw new ArgumentNullException("action");
                ModeActions.Add(action);
            }
        }
    }
}
