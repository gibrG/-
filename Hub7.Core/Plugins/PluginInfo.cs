using System.Collections.Generic;

namespace Hub7.Core.Plugins
{
    public sealed class PluginInfo
    {
        public string PluginId { get; set; }

        public string Name { get; set; }

        public string Version { get; set; }

        public string Description { get; set; }

        public string AssemblyPath { get; set; }

        public string Status { get; set; }

        public IReadOnlyList<PluginAction> Actions { get; set; }
    }
}
