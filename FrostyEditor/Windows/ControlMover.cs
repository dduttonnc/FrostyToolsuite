using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;

namespace FrostyEditor.Windows
{
    // [Fork] moves controls to another place and back, so both layouts run the same controls and the same code
    public class ControlMover
    {
        private class Move
        {
            public FrameworkElement Element;
            public DependencyObject Parent;
            public int Index;
        }

        private class Value
        {
            public DependencyObject Target;
            public DependencyProperty Property;
            public object Old;
        }

        private readonly List<Move> moves = new List<Move>();
        private readonly List<Value> values = new List<Value>();

        // taken out of its parent, for the caller to put somewhere else
        public T Take<T>(T element) where T : FrameworkElement
        {
            Move move = new Move { Element = element, Parent = element.Parent };
            if (element.Parent is Panel panel)
                move.Index = panel.Children.IndexOf(element);
            moves.Add(move);
            Detach(element);
            return element;
        }

        // a tab in front hands its content to the control that shows it, which follows the tab again once it has its content back
        public T TakeContent<T>(ContentControl owner, T element) where T : FrameworkElement
        {
            moves.Add(new Move { Element = element, Parent = owner });
            owner.Content = null;
            Detach(element);
            return element;
        }

        public void MoveTo(FrameworkElement element, Decorator target)
        {
            Take(element);
            target.Child = element;
        }

        public void Set(DependencyObject target, DependencyProperty property, object value)
        {
            object old = target.ReadLocalValue(property);
            // a DynamicResource value can't be set again as it is read, only its key can
            if (old is Expression && !(old is BindingExpressionBase))
                old = new ResourceReferenceExpressionConverter().ConvertTo(null, CultureInfo.InvariantCulture, old, typeof(MarkupExtension));
            values.Add(new Value { Target = target, Property = property, Old = old });
            if (value is ResourceKeyName key)
                ((FrameworkElement)target).SetResourceReference(property, key.Key);
            else
                target.SetValue(property, value);
        }

        // for Set: the value of a resource, following the theme
        public static object Resource(string key) => new ResourceKeyName { Key = key };

        private class ResourceKeyName
        {
            public string Key;
        }

        public void Restore()
        {
            for (int i = values.Count - 1; i >= 0; i--)
            {
                Value value = values[i];
                if (value.Old == DependencyProperty.UnsetValue)
                    value.Target.ClearValue(value.Property);
                else if (value.Old is BindingExpressionBase binding)
                    BindingOperations.SetBinding(value.Target, value.Property, binding.ParentBindingBase);
                else if (value.Old is DynamicResourceExtension resource)
                    ((FrameworkElement)value.Target).SetResourceReference(value.Property, resource.ResourceKey);
                else
                    value.Target.SetValue(value.Property, value.Old);
            }
            values.Clear();

            for (int i = moves.Count - 1; i >= 0; i--)
            {
                Move move = moves[i];
                Detach(move.Element);
                if (move.Parent is Panel panel)
                    panel.Children.Insert(Math.Min(move.Index, panel.Children.Count), move.Element);
                else if (move.Parent is Decorator decorator)
                    decorator.Child = move.Element;
                else if (move.Parent is ContentControl content)
                    content.Content = move.Element;
            }
            moves.Clear();
        }

        public static void Detach(FrameworkElement element)
        {
            if (element.Parent is Panel panel)
                panel.Children.Remove(element);
            else if (element.Parent is Decorator decorator)
                decorator.Child = null;
            else if (element.Parent is ContentControl content)
                content.Content = null;
        }
    }
}
