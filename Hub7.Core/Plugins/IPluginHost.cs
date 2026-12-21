using Hub7.Core.Abstractions;
using Hub7.Core.Models;

namespace Hub7.Core.Plugins
{
    public interface IPluginHost
    {
        ILogger Logger { get; }

        IProcessService ProcessService { get; }

        IMediaService MediaService { get; }

        IVpnProvider VpnProvider { get; }

        IClipboardService ClipboardService { get; }

        Hub7Config Config { get; }

        void RegisterSearchProvider(ISearchProvider provider);

        void RegisterTrayItem(string title, System.Action onClick);

        void RegisterModeAction(PluginAction action);
    }
}
