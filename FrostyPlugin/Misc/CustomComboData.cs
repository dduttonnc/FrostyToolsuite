using System;
using System.Collections.Generic;

namespace Frosty.Core.Misc
{
    // [DAI fix] one line per choice of a dropdown setting; the property grid shows the picked one's under the setting's description
    [AttributeUsage(AttributeTargets.Property)]
    public class ChoiceDescriptionsAttribute : Attribute
    {
        public string[] Descriptions { get; }

        public ChoiceDescriptionsAttribute(params string[] descriptions)
        {
            Descriptions = descriptions;
        }
    }

    public class CustomComboData<T, U>
    {
        public T SelectedValue => Values[SelectedIndex];
        public U SelectedName => Names[SelectedIndex];

        public List<T> Values { get; set; }
        public List<U> Names { get; set; }
        public int SelectedIndex { get; set; }

        public CustomComboData(List<T> InValues, List<U> InNames)
        {
            Values = InValues;
            Names = InNames;
            SelectedIndex = 0;
        }
    }
}
