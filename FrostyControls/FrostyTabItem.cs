using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Frosty.Controls
{
    [TemplatePart(Name = PART_CloseButton, Type = typeof(ButtonBase))]
    [TemplatePart(Name = PART_PinButton, Type = typeof(ButtonBase))]
    [TemplatePart(Name = PART_DragLabel, Type = typeof(Label))]
    public class FrostyTabItem : TabItem
    {
        private const string PART_CloseButton = "PART_CloseButton";
        private const string PART_PinButton = "PART_PinButton";
        private const string PART_DragLabel = "PART_DragLabel";

        #region -- Properties --

        #region -- Icon --

        public static readonly DependencyProperty IconProperty = DependencyProperty.Register("Icon", typeof(ImageSource), typeof(FrostyTabItem), new FrameworkPropertyMetadata(null));
        public ImageSource Icon
        {
            get => (ImageSource)GetValue(IconProperty);
            set => SetValue(IconProperty, value);
        }

        #endregion

        #region -- SvgIcon --

        public static readonly DependencyProperty SvgIconProperty = DependencyProperty.Register("SvgIcon", typeof(Geometry), typeof(FrostyTabItem), new FrameworkPropertyMetadata(null));
        public Geometry SvgIcon
        {
            get => (Geometry)GetValue(SvgIconProperty);
            set => SetValue(SvgIconProperty, value);
        }

        #endregion

        #region -- CloseButtonVisibile --

        public static readonly DependencyProperty CloseButtonVisibleProperty = DependencyProperty.Register("CloseButtonVisible", typeof(bool), typeof(FrostyTabItem), new FrameworkPropertyMetadata(false));
        public bool CloseButtonVisible
        {
            get => (bool)GetValue(CloseButtonVisibleProperty);
            set => SetValue(CloseButtonVisibleProperty, value);
        }

        #endregion

        #endregion

        #region -- IsPreview --

        // [Fork] the name in italics: the next asset takes this tab's place
        public static readonly DependencyProperty IsPreviewProperty = DependencyProperty.Register("IsPreview", typeof(bool), typeof(FrostyTabItem), new FrameworkPropertyMetadata(false));
        public bool IsPreview
        {
            get => (bool)GetValue(IsPreviewProperty);
            set => SetValue(IsPreviewProperty, value);
        }

        // whether the tab has a pin, which switches between the two
        public static readonly DependencyProperty HasPinProperty = DependencyProperty.Register("HasPin", typeof(bool), typeof(FrostyTabItem), new FrameworkPropertyMetadata(false));
        public bool HasPin
        {
            get => (bool)GetValue(HasPinProperty);
            set => SetValue(HasPinProperty, value);
        }

        public event RoutedEventHandler PinClick;

        #endregion

        public string TabId { get; set; }

        private ButtonBase closeButton;
        private Label dragLabel;

        private event RoutedEventHandler closeButtonClick;
        public event RoutedEventHandler CloseButtonClick
        {
            add => closeButtonClick += value;
            remove => closeButtonClick -= value;
        }

        private event MouseEventHandler middleMouseButtonClick;
        public event MouseEventHandler MiddleMouseButtonClick
        {
            add => middleMouseButtonClick += value;
            remove => middleMouseButtonClick -= value;
        }

        private event MouseEventHandler rightMouseButtonClick;
        public event MouseEventHandler RightMouseButtonClick
        {
            add => rightMouseButtonClick += value;
            remove => rightMouseButtonClick -= value;
        }

        // only on the tab itself, the tab item also gets the clicks in its content
        public event MouseButtonEventHandler HeaderDoubleClick;

        static FrostyTabItem()
        {
            DefaultStyleKeyProperty.OverrideMetadata(typeof(FrostyTabItem), new FrameworkPropertyMetadata(typeof(FrostyTabItem)));
        }

        // [Fork] a template that hides the drag label still gets the clicks of the middle and the right mouse button
        private void Header_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (dragLabel?.Visibility == Visibility.Visible)
                return;
            if (e.ChangedButton == MouseButton.Middle)
                middleMouseButtonClick?.Invoke(sender, e);
            else if (e.ChangedButton == MouseButton.Right)
                rightMouseButtonClick?.Invoke(sender, e);
        }

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
                HeaderDoubleClick?.Invoke(this, e);
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();

            if (VisualChildrenCount > 0 && GetVisualChild(0) is UIElement header)
            {
                header.MouseUp += Header_MouseUp;
                header.MouseLeftButtonDown += Header_MouseLeftButtonDown;
            }
            closeButton = GetTemplateChild(PART_CloseButton) as ButtonBase;
            dragLabel = GetTemplateChild(PART_DragLabel) as Label;
            if (GetTemplateChild(PART_PinButton) is ButtonBase pinButton)
                pinButton.Click += (s, e) => PinClick?.Invoke(this, e);

            if (closeButton != null && closeButtonClick != null)
                closeButton.Click += closeButtonClick;
            if(dragLabel != null)
                dragLabel.MouseUp += (s, o) =>
                {
                    if (o.ChangedButton == MouseButton.Right)
                        rightMouseButtonClick?.Invoke(s, o);
                    else if (o.ChangedButton == MouseButton.Middle)
                        middleMouseButtonClick?.Invoke(s, o);
                };
        }
    }
}
