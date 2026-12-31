using Frosty.Core;

namespace FrostyEditor.Scenery
{
    internal class SceneryEditorMenuExtension : MenuExtension
    {
        public override string TopLevelMenuName => "View";
        public override string SubLevelMenuName => null;
        public override string MenuItemName => "Scenery Editor";

        public override RelayCommand MenuItemClicked => new RelayCommand(o => SceneryEditorWindow.Open());
    }

    internal class SceneryReportMenuExtension : MenuExtension
    {
        public override string TopLevelMenuName => "Help";
        public override string SubLevelMenuName => null;
        public override string MenuItemName => "Scenery Editor Report";

        public override RelayCommand MenuItemClicked => new RelayCommand(o => SceneryReport.Save());
    }
}
