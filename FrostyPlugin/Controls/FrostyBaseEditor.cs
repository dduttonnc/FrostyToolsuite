using FrostySdk.Managers.Entries;
using System.Windows.Controls;
using System.Windows.Media;

namespace Frosty.Core.Controls
{
    public class FrostyBaseEditor : Control
    {
        public virtual ImageSource Icon => null;

        public virtual void Closed()
        {
        }

        // [Fork] a file that this tool may show was reverted somewhere else
        public virtual void Reload()
        {
        }

        // [Fork] true for a tool that shows values of an asset, and wants Reload after an undo of those too
        public virtual bool ShowsValues => false;

        // [Fork] called right after the tab was opened for this file, or came to the front for it
        public virtual void ShowFile(AssetEntry entry)
        {
        }
    }
}
