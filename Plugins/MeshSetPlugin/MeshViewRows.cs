using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using MeshSetPlugin.Resources;

namespace MeshSetPlugin
{
    // [Fork] what the 3D view and its panels list in the Unreal layout
    public class MeshViewRow : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected bool Set<T>(ref T field, T value, [CallerMemberName] string name = "")
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
                return false;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            return true;
        }
    }

    public class MeshLodRow : MeshViewRow
    {
        public int Index { get; set; }
        public string FullName { get; set; }
        public long Triangles { get; set; }
        public long Vertices { get; set; }
        public int Bones { get; set; }
        public int Parts { get; set; }
        public List<MeshSectionRow> Sections { get; } = new List<MeshSectionRow>();
        public ICommand Show { get; set; }

        public string Name => "LOD " + Index;
        public string TrianglesText => Triangles.ToString("N0");
        public string Detail => Triangles == 1 ? "1 triangle" : TrianglesText + " triangles";

        public bool IsShown { get => isShown; set => Set(ref isShown, value); }
        public bool IsOpen { get => isOpen; set => Set(ref isOpen, value); }

        private bool isShown;
        private bool isOpen;
    }

    public class MeshSectionRow : MeshViewRow
    {
        public MeshLodRow Lod { get; set; }
        public int Index { get; set; }
        public MeshSetSection Section { get; set; }
        public PreviewMeshSectionData Data { get; set; }
        public string Material { get; set; }
        public string MaterialPath { get; set; }
        public FrostyMeshSetEditor Owner { get; set; }

        public string Name => string.IsNullOrEmpty(Section.Name) ? "(no name)" : Section.Name;
        public string TrianglesText => Section.PrimitiveCount.ToString("N0");
        public string ToolTip => Name + ", " + TrianglesText + " triangles, " + Section.VertexCount.ToString("N0") + " vertices. Click for its material and channels";
        public int BonesPerVertex => Data.MaxBonesPerVertex;
        public int UvChannels => Data.NumUVChannels;
        public int ColorChannels => Data.NumColorChannels;
        public string MoreChannels => string.Join(", ", Data.AdditionalChannels);

        public bool IsVisible
        {
            get => Data.Visible;
            set
            {
                if (Data.Visible == value)
                    return;
                Data.Visible = value;
                Owner.ApplySection(this);
                Refresh();
            }
        }

        public bool IsHighlighted
        {
            get => Data.Highlight;
            set
            {
                if (Data.Highlight == value)
                    return;
                Data.Highlight = value;
                Owner.ApplySection(this);
                Refresh();
            }
        }

        public bool IsPicked { get => isPicked; set => Set(ref isPicked, value); }

        public void Refresh() => Set(ref version, version + 1, "");

        private bool isPicked;
        private int version;
    }

    public class MeshVariationRow : MeshViewRow
    {
        public MeshSetVariationDetails Details { get; set; }
        public string MeshName { get; set; }
        public string Name => Details.Name == "Default" ? "Its own look" : IsNamedAfterMesh ? Details.Name.Substring(CommonName.Length).TrimStart('_') : Details.Name;
        public bool IsPreviewed { get => isPreviewed; set => Set(ref isPreviewed, value); }

        private string CommonName => MeshName.EndsWith("_mesh", StringComparison.OrdinalIgnoreCase) ? MeshName.Substring(0, MeshName.Length - 5) : MeshName;
        private bool IsNamedAfterMesh => Details.Name.Length > CommonName.Length + 1 && Details.Name.StartsWith(CommonName + "_", StringComparison.OrdinalIgnoreCase);
        private bool isPreviewed;
    }

    // two parts under each other: the first gets the height it needs, up to half of the panel, the second gets the rest
    public class HalfAndRestPanel : Panel
    {
        protected override Size MeasureOverride(Size size)
        {
            InternalChildren[0].Measure(new Size(size.Width, size.Height / 2));
            InternalChildren[1].Measure(new Size(size.Width, Math.Max(0, size.Height - InternalChildren[0].DesiredSize.Height)));
            return new Size(Math.Max(InternalChildren[0].DesiredSize.Width, InternalChildren[1].DesiredSize.Width), InternalChildren[0].DesiredSize.Height + InternalChildren[1].DesiredSize.Height);
        }

        protected override Size ArrangeOverride(Size size)
        {
            double top = Math.Min(InternalChildren[0].DesiredSize.Height, size.Height);
            InternalChildren[0].Arrange(new Rect(0, 0, size.Width, top));
            InternalChildren[1].Arrange(new Rect(0, top, size.Width, size.Height - top));
            return size;
        }
    }
}
