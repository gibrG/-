using System;
using System.Threading;
using System.Threading.Tasks;

namespace Hub7.Core.Plugins
{
    public sealed class PluginAction
    {
        public string Id { get; set; }

        public string Type { get; set; }

        public string Name { get; set; }

        public string Description { get; set; }

        public Func<CancellationToken, Task<bool>> ExecuteAsync { get; set; }
    }
}
