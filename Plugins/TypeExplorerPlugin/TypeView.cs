using Frosty.Core;
using Frosty.Core.Controls;
using FrostySdk;
using FrostySdk.Attributes;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows.Input;
using System.Windows.Media;

namespace TypeExplorerPlugin
{
    // [Fork] the Type Explorer in the Unreal layout: a list of types, and the fields of the picked one as a table
    public class TypeRow
    {
        public Type Type { get; }
        public string Name => Type.Name;
        public string BaseName => Type.IsEnum ? "enum" : TypeView.BaseOf(Type)?.Name ?? (Type.IsValueType ? "struct" : "");
        public string IconName => Type.IsEnum ? "list" : Type.IsValueType ? "box" : "braces";
        public Brush Brush { get; }

        public TypeRow(Type type)
        {
            Type = type;
            Brush = FrostyTypeExplorer.GetTypeColor(type);
        }
    }

    public class TypeFieldRow
    {
        public string Name { get; set; }
        public string TypeName { get; set; }
        public Type Link { get; set; }
        public string Tip => Name + "\r\n" + TypeName + (Link == null ? "" : "\r\nDouble-click to go to " + Link.Name);
    }

    public class TypeView : ViewPane<TypeRow>
    {
        public Type Base => Picked == null ? null : BaseOf(Picked.Type);
        public string Title => Picked?.Name ?? "Pick a type";
        public string TypeHead => Picked != null && Picked.Type.IsEnum ? "Value" : "Type";
        public List<TypeFieldRow> Fields { get; private set; } = new List<TypeFieldRow>();
        public TypeFieldRow PickedField { get; set; }
        public string FieldsEmptyText => Picked == null ? "Pick a type on the left to see its fields." : Fields.Count == 0 ? "No fields of its own." : "";

        public ICommand OpenBaseCommand { get; }
        public ICommand OpenFieldCommand { get; }
        public ICommand CopyNameCommand { get; }
        public ICommand CopyFieldCommand { get; }
        public ICommand CopyAllCommand { get; }

        public TypeView() : base("type", Search)
        {
            Column("Name", row => row.Name);
            IsModified = row => row.Type.IsEnum || FieldsOf(row.Type).Any();
            SetAll(TypeLibrary.GetConcreteTypes().Select(type => new TypeRow(type)));
            PickedChanged += ShowFields;

            OpenBaseCommand = new RelayCommand(o => Go(Base), o => Base != null);
            OpenFieldCommand = new RelayCommand(o => Go(PickedField.Link), o => PickedField?.Link != null);
            CopyNameCommand = new RelayCommand(o => FrostyClipboard.Current.SetText(Picked.Name), o => Picked != null);
            CopyFieldCommand = new RelayCommand(o => FrostyClipboard.Current.SetText(PickedField.Name), o => PickedField != null);
            CopyAllCommand = new RelayCommand(o => FrostyClipboard.Current.SetText(Describe()), o => Picked != null);
        }

        public static Type BaseOf(Type type) => type.IsEnum || type.IsValueType || type.BaseType == null || type.BaseType == typeof(object) ? null : type.BaseType;

        private static IEnumerable<PropertyInfo> FieldsOf(Type type) => type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly).Where(field => !field.Name.StartsWith("_"));

        // the name of a type also finds everything that comes from it
        private static Func<TypeRow, bool> Search(string text)
        {
            Type type = TypeLibrary.GetType(text);
            return row => row.Name.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0 || type != null && row.Type.IsSubclassOf(type);
        }

        public void Go(Type type) => Show(row => row.Type == type);

        private void ShowFields()
        {
            Fields = Picked == null ? new List<TypeFieldRow>() : Picked.Type.IsEnum ? ReadValues(Picked.Type).ToList() : FieldsOf(Picked.Type).Select(ReadField).ToList();
            PickedField = null;
            foreach (string name in new[] { nameof(Fields), nameof(PickedField), nameof(Base), nameof(Title), nameof(TypeHead), nameof(FieldsEmptyText) })
                Changed(name);
        }

        private static IEnumerable<TypeFieldRow> ReadValues(Type type)
        {
            foreach (object value in type.GetEnumValues())
                yield return new TypeFieldRow { Name = value.ToString(), TypeName = Convert.ChangeType(value, Enum.GetUnderlyingType(type)).ToString() };
        }

        private TypeFieldRow ReadField(PropertyInfo field)
        {
            Type type = field.PropertyType;
            bool isList = type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>);
            if (isList)
                type = type.GetGenericArguments()[0];
            string name = type.Name == "Single" ? "Float32" : type.Name == "Double" ? "Float64" : type.Name;
            if (type.Name == "PointerRef")
            {
                type = field.GetCustomAttribute<EbxFieldMetaAttribute>()?.BaseType;
                name = "PointerRef<" + type?.Name + ">";
            }
            return new TypeFieldRow { Name = field.Name, TypeName = isList ? "List<" + name + ">" : name, Link = All.Any(row => row.Type == type) ? type : null };
        }

        private string Describe()
        {
            bool isEnum = Picked.Type.IsEnum;
            return Picked.Name + (Base == null ? "" : " : " + Base.Name) + "\r\n{\r\n" + string.Join("\r\n", Fields.Select(field => isEnum ? "    " + field.Name + " = " + field.TypeName + "," : "    " + field.TypeName + " " + field.Name + ";")) + "\r\n}";
        }
    }
}
