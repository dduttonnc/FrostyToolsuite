using FrostySdk.IO;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;

namespace Frosty.Core.Controls
{
    // [Fork] stands in for the asset's editor above controls that are shown outside of its tab
    [ContentProperty("Child")]
    public class FrostyAssetPanel : FrostyAssetEditor
    {
        private readonly Decorator host = new Decorator();

        public FrostyAssetEditor Owner { get; }

        public UIElement Child
        {
            get => host.Child;
            set => host.Child = value;
        }

        public FrostyAssetPanel(FrostyAssetEditor owner)
            : base(App.Logger)
        {
            Owner = owner;
            ShareAsset(owner);
            Focusable = false;
            DefaultStyleKey = null;
            AddVisualChild(host);
            AddLogicalChild(host);

            SetBinding(DataContextProperty, new Binding("DataContext") { Source = owner });
            SetBinding(IsReadOnlyProperty, new Binding("IsReadOnly") { Source = owner });
            CommandBindings.AddRange(owner.CommandBindings);
        }

        public override EbxAsset GetDependentObject(Guid guid) => Owner.GetDependentObject(guid);
        public override EbxAsset RefreshDependentObject(Guid guid) => Owner.RefreshDependentObject(guid);
        public override void AddObject(object obj) => Owner.AddObject(obj);
        public override void RemoveObject(object obj) => Owner.RemoveObject(obj);
        public override List<ToolbarItem> RegisterToolbarItems() => Owner.RegisterToolbarItems();

        // styles and inherited values only get past this control through both lists
        protected override IEnumerator LogicalChildren => new[] { host }.GetEnumerator();
        protected override int VisualChildrenCount => 1;
        protected override System.Windows.Media.Visual GetVisualChild(int index) => host;

        protected override Size MeasureOverride(Size constraint)
        {
            host.Measure(constraint);
            return host.DesiredSize;
        }

        protected override Size ArrangeOverride(Size arrangeBounds)
        {
            host.Arrange(new Rect(arrangeBounds));
            return arrangeBounds;
        }
    }
}
