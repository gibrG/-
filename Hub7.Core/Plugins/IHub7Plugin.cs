using System;
using System.Collections.Generic;

namespace Hub7.Core.Plugins
{
    public interface IHub7Plugin : IDisposable
    {
        string Name { get; }

        string Version { get; }

        string Description { get; }

        void Initialize(IPluginHost host);

        IReadOnlyList<PluginAction> GetActions();
    }
}
