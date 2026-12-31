using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace FrostyEditor.Docking
{
    // [Fork] one panel of the Unreal layout. It knows its name and what it shows, never where it sits
    public class DockPiece
    {
        public string Id { get; }
        public string Title { get; }
        public string Kind { get; }
        public string About { get; }
        public ImageSource Picture { get; set; }
        public Size FloatSize { get; set; } = new Size(560, 620);
        public double MinWidth { get; set; } = 150;
        public double MinHeight { get; set; } = 80;

        // the documents have no tab of their own, their tabs are the open assets
        public bool IsDocuments { get; set; }

        // a layout that doesn't know this panel yet puts it beside that one
        public string Neighbor { get; set; } = "log";

        // false while the piece has nothing to show, such as the parts of a mesh when a texture is open
        public Func<bool> Fits { get; set; }

        // set while the piece is alone in a window and its first row is that window's title bar
        public bool InCaption
        {
            get => inCaption;
            set
            {
                if (inCaption == value)
                    return;
                inCaption = value;
                CaptionChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        public event EventHandler CaptionChanged;

        // shown somewhere else for a moment, such as the Content Browser sliding up from the status row
        public bool IsBorrowed { get; set; }

        public Grid Host { get; } = new Grid { ClipToBounds = true };

        public UIElement Content
        {
            get => holder.Child;
            set => holder.Child = value;
        }

        // a row above the content, such as the name of the asset it is about
        public UIElement Header
        {
            get => header.Child;
            set => header.Child = value;
        }

        // a window of its own stays open with a line of text while there is nothing to show
        public string EmptyText
        {
            get => empty.Text;
            set => empty.Text = value;
        }

        private readonly Border holder = new Border();
        private readonly Border header = new Border();
        private readonly TextBlock empty = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16), Visibility = Visibility.Collapsed };
        private bool inCaption;

        public bool IsFitting => Fits == null || Fits();

        internal void Refresh()
        {
            bool fits = IsFitting;
            holder.Visibility = header.Visibility = fits ? Visibility.Visible : Visibility.Collapsed;
            empty.Visibility = fits ? Visibility.Collapsed : Visibility.Visible;
        }

        public DockPiece(string id, string title, string kind, string about)
        {
            Id = id;
            Title = title;
            Kind = kind;
            About = about;
            EmptyText = title + " fills when a mesh is open.";
            empty.SetResourceReference(TextBlock.ForegroundProperty, "SecondaryFontBrush");
            Host.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Host.RowDefinitions.Add(new RowDefinition());
            Grid.SetRow(holder, 1);
            Grid.SetRow(empty, 1);
            Host.Children.Add(header);
            Host.Children.Add(holder);
            Host.Children.Add(empty);
        }
    }
}
