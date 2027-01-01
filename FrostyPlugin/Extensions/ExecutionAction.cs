using FrostySdk.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Frosty.Core
{
    public abstract class ExecutionAction
    {
        public virtual Action<ILogger, PluginManagerType, CancellationToken> PreLaunchAction { get; }
        public virtual Action<ILogger, PluginManagerType, CancellationToken> PostLaunchAction { get; }

        // [DAV fix] runs just before a mod is written, so a plugin can put right what the project holds
        public virtual Action<ILogger, PluginManagerType, CancellationToken> PreExportAction { get; }

        // [DAV fix] a plugin that can rebuild a game mesh hands its routine over here; the Mod Manager reads it
        // because it cannot reference the plugin
        public virtual Func<MeshRepairService.Request, MeshRepairService.Result> MeshRepair { get; }

        // [DAV fix] the same for a routine that gives empty mesh parts a triangle
        public virtual Func<MeshRepairService.Request, MeshRepairService.Result> EmptyPartFill { get; }

        public ExecutionAction()
        {
        }
    }
}
