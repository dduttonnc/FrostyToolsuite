using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace FrostyEditor.Scenery
{
    // the Scene list: the level, its rooms, and under the picked one what is in it
    public class SceneTree
    {
        private readonly ListBox list;
        private readonly LevelRow top;
        private readonly ObservableCollection<SceneRow> rows = new ObservableCollection<SceneRow>();

        // the second click of a double click takes the map there instead
        private readonly DispatcherTimer letGo = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        private RoomRow room;
        private Piece piece;
        private bool isChanging;

        public List<RoomRow> Rooms { get; private set; } = new List<RoomRow>();

        // everything in the picked room
        public List<Piece> Things { get; set; } = new List<Piece>();

        // what the search and Changes only leave of them
        public Func<RoomRow, bool> ListsRoom { get; set; } = r => true;
        public Func<Piece, bool> ListsThing { get; set; } = p => true;

        // clicks, not what the editor picks itself
        public event Action LevelClicked;
        public event Action<RoomRow> RoomClicked;
        public event Action RoomLetGo;
        public event Action PieceClicked;
        public event Action PieceLetGo;
        public event Action<Piece> EyeClicked;
        public event Action<Piece> MenuAsked;
        public event Action RoomDoubleClicked;
        public event Action PieceDoubleClicked;

        // the caller lists the things in it afterwards
        public RoomRow Room
        {
            get => room;
            set
            {
                if (room == value)
                    return;
                foreach (RoomRow row in new[] { room, value }.Where(r => r != null))
                {
                    row.IsPicked = row == value;
                    row.IsOpen = true;
                }
                RoomRow old = room;
                room = value;
                piece = null;
                old?.Tell();
                room?.Tell();
                ShowPicked();
            }
        }

        public Piece Piece
        {
            get => piece;
            set
            {
                piece = value;
                ShowPicked();
            }
        }

        public bool IsShown(SceneRow row) => rows.Contains(row);

        public bool HasRooms => rows.Any(r => r is RoomRow);

        public SceneTree(ListBox inList, Level level)
        {
            list = inList;
            top = new LevelRow(level);
            list.ItemsSource = rows;
            letGo.Tick += (s, e) =>
            {
                letGo.Stop();
                RoomLetGo?.Invoke();
            };
            list.SelectionChanged += (s, e) => Pick(list.SelectedItem as SceneRow);
            list.PreviewMouseLeftButtonDown += List_PreviewMouseLeftButtonDown;
            list.MouseDoubleClick += (s, e) =>
            {
                SceneRow row = RowOf(e.OriginalSource);
                if (row is Piece && row == piece && !IsOn(e.OriginalSource, "eye"))
                    PieceDoubleClicked?.Invoke();
                else if (row is RoomRow && row == room && !IsOn(e.OriginalSource, "arrow"))
                    RoomDoubleClicked?.Invoke();
            };
            list.MouseRightButtonUp += (s, e) =>
            {
                if (RowOf(e.OriginalSource) is Piece asked && asked == piece)
                    MenuAsked?.Invoke(asked);
            };
        }

        public void SetRooms(IEnumerable<RoomRow> rooms)
        {
            Rooms = rooms.ToList();
            Things = new List<Piece>();
            room = null;
            piece = null;
            Refresh();
        }

        private void Pick(SceneRow row)
        {
            if (isChanging || row == null)
                return;
            letGo.Stop();
            if (row is Piece picked)
            {
                piece = picked;
                PieceClicked?.Invoke();
            }
            else if (row is RoomRow other && other != room)
            {
                RoomClicked?.Invoke(other);
            }
            else if (row is RoomRow)
            {
                piece = null;
                PieceLetGo?.Invoke();
            }
            else
            {
                LevelClicked?.Invoke();
            }
            ShowPicked();
        }

        private void List_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            letGo.Stop();
            SceneRow row = RowOf(e.OriginalSource);
            if (row is Piece thing && thing.Eye != "" && IsOn(e.OriginalSource, "eye"))
            {
                e.Handled = true;
                // a double click would hide it and bring it right back
                if (e.ClickCount == 1)
                    EyeClicked?.Invoke(thing);
            }
            else if (row != null && row == room && IsOn(e.OriginalSource, "arrow"))
            {
                e.Handled = true;
                room.IsOpen = !room.IsOpen;
                room.Tell();
                Refresh(room);
            }
            else if (e.ClickCount == 1 && row != null && row == list.SelectedItem)
            {
                // a click on the picked row lets go of it
                e.Handled = true;
                if (row is Piece)
                {
                    piece = null;
                    PieceLetGo?.Invoke();
                    ShowPicked();
                }
                else
                {
                    letGo.Start();
                }
            }
        }

        private SceneRow RowOf(object source) => source is DependencyObject clicked && ItemsControl.ContainerFromElement(list, clicked) is ListBoxItem item ? item.Content as SceneRow : null;

        private static bool IsOn(object source, string part)
        {
            for (DependencyObject at = source as DependencyObject; at != null && !(at is ListBoxItem); at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
            {
                if ((at as FrameworkElement)?.Name == part)
                    return true;
            }
            return false;
        }

        private void ShowPicked()
        {
            bool wasChanging = isChanging;
            isChanging = true;
            list.SelectedItem = piece != null && rows.Contains(piece) ? piece : room != null && rows.Contains(room) ? room : (SceneRow)null;
            isChanging = wasChanging;
        }

        // lists what is to be seen now. New rows take long to show, so those that stay are left alone
        public void Refresh(SceneRow stays = null)
        {
            List<SceneRow> wanted = new List<SceneRow> { top };
            foreach (RoomRow row in Rooms.Where(ListsRoom))
            {
                wanted.Add(row);
                if (row == room && row.IsOpen)
                    wanted.AddRange(Things.Where(ListsThing));
            }
            if (wanted.SequenceEqual(rows))
            {
                ShowPicked();
                return;
            }

            ScrollViewer scroller = Scroller(list);
            int offset = (int)(scroller?.VerticalOffset ?? 0);
            // a room above the one that was clicked closes, and the clicked one stays under the mouse
            stays = stays != null && rows.Contains(stays) ? stays : null;
            int place = stays != null ? rows.IndexOf(stays) - offset : 0;
            isChanging = true;
            list.SelectedItem = null;
            HashSet<SceneRow> kept = new HashSet<SceneRow>(wanted);
            for (int i = rows.Count - 1; i >= 0; i--)
            {
                if (!kept.Contains(rows[i]))
                    rows.RemoveAt(i);
            }
            kept.IntersectWith(rows);
            for (int i = 0; i < wanted.Count; i++)
            {
                if (i < rows.Count && rows[i] == wanted[i])
                    continue;
                if (kept.Contains(wanted[i]))
                    rows.Move(rows.IndexOf(wanted[i]), i);
                else
                    rows.Insert(i, wanted[i]);
            }
            isChanging = false;
            ShowPicked();
            if (stays == null || scroller == null)
                return;
            list.UpdateLayout();
            scroller.ScrollToVerticalOffset(Math.Max(0, rows.IndexOf(stays) - place));
        }

        // opens the room for it
        public void RevealPicked()
        {
            if (room != null && !room.IsOpen)
            {
                room.IsOpen = true;
                room.Tell();
                Refresh();
            }
            Reveal(piece);
        }

        public void Reveal(SceneRow row)
        {
            if (row != null && rows.Contains(row))
                list.ScrollIntoView(row);
        }

        public void ScrollToTop() => Scroller(list)?.ScrollToTop();

        private static ScrollViewer Scroller(DependencyObject within)
        {
            while (within != null && !(within is ScrollViewer))
                within = VisualTreeHelper.GetChildrenCount(within) != 0 ? VisualTreeHelper.GetChild(within, 0) : null;
            return within as ScrollViewer;
        }
    }
}
