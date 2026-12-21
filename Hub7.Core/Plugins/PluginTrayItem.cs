using System;

namespace Hub7.Core.Plugins
{
    public sealed class PluginTrayItem
    {
        public string Title { get; set; }

        public Action OnClick { get; set; }
    }
}
