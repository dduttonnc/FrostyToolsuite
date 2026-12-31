using Frosty.Hash;
using FrostySdk.Attributes;
using FrostySdk.Ebx;
using FrostySdk.Managers;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace FrostySdk.IO
{
    // [Fork] reads an ebx XML export (EbxXmlWriter) back into an asset. Only values in the XML change; the whole file is
    // checked before anything is changed, so a bad file leaves the asset as it was.
    public class EbxXmlReader
    {
        private const BindingFlags PropertyBindingFlags = BindingFlags.Public | BindingFlags.Instance;

        public int ChangedValues { get; private set; }
        public int AddedObjects { get; private set; }

        private readonly Func<string, Guid?> findEbxGuid;
        private readonly Dictionary<string, ObjectPlan> objectsByKey = new Dictionary<string, ObjectPlan>();
        private readonly HashSet<object> claimed = new HashSet<object>(new ReferenceComparer());
        private Dictionary<object, string> assetPaths;
        private Dictionary<string, object> assetByPath;
        private Dictionary<string, object> assetById;
        private Dictionary<string, object> assetByStableId;
        private Dictionary<string, string> xmlPaths;
        private bool exactNumbers;
        private bool layoutChanged;
        private bool rebuildNumbered;

        public EbxXmlReader(AssetManager am)
            : this(name => am.GetEbxEntry(name)?.Guid)
        {
        }

        public EbxXmlReader(Func<string, Guid?> inFindEbxGuid)
        {
            findEbxGuid = inFindEbxGuid;
        }

        public void Apply(EbxAsset asset, Stream xmlStream)
        {
            XDocument doc;
            try
            {
                XmlReaderSettings settings = new XmlReaderSettings { CheckCharacters = false, DtdProcessing = DtdProcessing.Prohibit };
                using (StreamReader sr = new StreamReader(xmlStream, Encoding.UTF8, true))
                using (XmlReader xr = XmlReader.Create(sr, settings))
                    doc = XDocument.Load(xr, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo);
            }
            catch (XmlException ex)
            {
                throw new InvalidDataException("This isn't a readable XML file: " + ex.Message);
            }

            XElement root = doc.Root;
            if (root == null || root.Name.LocalName != "File")
                throw new InvalidDataException("This isn't an ebx XML export from Frosty (it should start with <File Guid=...>).");

            if (!Guid.TryParse((string)root.Attribute("Guid"), out Guid fileGuid))
                throw Error(root, "the File element has no Guid.");
            if (fileGuid != asset.FileGuid)
                throw Error(root, "this XML was exported from a different asset (file Guid " + fileGuid + ", this asset is " + asset.FileGuid + ").");

            exactNumbers = (string)root.Attribute("Format") == EbxXmlWriter.FormatVersion;

            List<ObjectPlan> plans = PlanObjects(asset, root);
            foreach (ObjectPlan plan in plans)
                plan.Properties = PlanProperties(plan.Element, plan.Type, plan.Target, TypeLabel(plan));

            // nothing above changes the asset
            foreach (ObjectPlan plan in plans.Where(p => p.IsNew))
            {
                asset.AddObject(plan.Target);
                AddedObjects++;
            }

            foreach (ObjectPlan plan in plans)
                ApplyProperties(plan.Target, plan.Properties);
        }

        private List<ObjectPlan> PlanObjects(EbxAsset asset, XElement root)
        {
            Dictionary<string, XElement> elements = new Dictionary<string, XElement>();
            foreach (XElement element in root.Elements())
            {
                string typeName = element.Name.LocalName;
                string guidText = (string)element.Attribute("Guid");
                if (guidText == null)
                    throw Error(element, "object " + typeName + " has no Guid.");
                if (!Guid.TryParse(guidText, out Guid guid))
                    throw Error(element, "object " + typeName + " has a Guid that can't be read: " + guidText);
                if (elements.ContainsKey(guid.ToString()))
                    throw Error(element, "object " + guidText + " is in the file twice.");
                elements.Add(guid.ToString(), element);
            }
            if (elements.Count == 0)
                throw Error(root, "there are no objects in the file.");

            // older exports wrote the load order number, so those objects are matched by the field that first points at them
            if (!exactNumbers && elements.Keys.Any(IsInternalId) && elements.Count < asset.Objects.Count())
                throw Error(root, "this XML comes from an older Frosty export and leaves out some of the asset's objects. Export the asset again with this version and edit that file.");
            assetPaths = exactNumbers ? new Dictionary<object, string>() : AssetPaths(asset);
            xmlPaths = exactNumbers ? new Dictionary<string, string>() : XmlPaths(elements);
            assetByPath = new Dictionary<string, object>();
            foreach (KeyValuePair<object, string> kv in assetPaths)
                assetByPath[kv.Value] = kv.Key;

            assetByStableId = new Dictionary<string, object>();
            layoutChanged = false;
            if (exactNumbers)
            {
                Dictionary<object, int> stableIds = StableIds(asset, out string layout);
                foreach (KeyValuePair<object, int> kv in stableIds)
                    assetByStableId[InternalIdPrefix + kv.Value.ToString("x12")] = kv.Key;
                layoutChanged = (string)root.Attribute("Layout") != layout;
            }

            assetById = new Dictionary<string, object>();
            int nextId = 0;
            foreach (object obj in asset.Objects)
            {
                AssetClassGuid acg = GetGuid(obj);
                assetById[acg.ToString()] = obj;
                nextId = Math.Max(nextId, acg.InternalId + 1);
            }
            foreach (string key in elements.Keys.Where(IsInternalId))
                nextId = Math.Max(nextId, ParseInternalId(key) + 1);

            // numbers only find the right objects while the asset is as it was at export; after a change a full export can
            // still be imported by building its numbered objects anew, the old ones are then dropped as nothing points at them
            rebuildNumbered = layoutChanged && elements.Keys.Any(IsInternalId);
            if (rebuildNumbered && (asset.Objects.Any(o => GetGuid(o).IsExported && !elements.ContainsKey(GetGuid(o).ToString())) || HasLooseNumberedObjects(asset)))
                throw Error(root, ChangedSinceExport);
            if (rebuildNumbered)
            {
                // rebuilt objects start from defaults and old objects stay where a field is left out, so every field must be there
                foreach (XElement element in elements.Values)
                {
                    Type type = TypeLibrary.GetType(element.Name.LocalName);
                    string missing = type == null ? null : MissingField(element, type, type.Name);
                    if (missing != null)
                        throw Error(element, "the asset has changed since this XML was exported, and " + missing + " was left out of the file. Export the asset again and redo the edit in the new file, or import a full export.");
                }
            }

            HashSet<int> usedIds = new HashSet<int>(asset.Objects.Select(o => GetGuid(o).InternalId));
            List<ObjectPlan> plans = new List<ObjectPlan>();

            foreach (KeyValuePair<string, XElement> kv in elements)
            {
                XElement element = kv.Value;
                string typeName = element.Name.LocalName;
                object match = null;

                if (!IsInternalId(kv.Key) && assetById.TryGetValue(kv.Key, out match) && match.GetType().Name != typeName)
                    throw Error(element, "object " + kv.Key + " is a " + match.GetType().Name + " in the asset but a " + typeName + " in the XML.");

                match = rebuildNumbered && IsInternalId(kv.Key) ? null : FindInAsset(kv.Key, typeName);

                if (match != null)
                {
                    claimed.Add(match);
                    ObjectPlan existing = new ObjectPlan { Target = match, Type = match.GetType(), Element = element };
                    objectsByKey.Add(kv.Key, existing);
                    plans.Add(existing);
                    continue;
                }

                Type type = TypeLibrary.GetType(typeName);
                if (type == null || type.GetField("__Guid", BindingFlags.NonPublic | BindingFlags.Instance) == null)
                    throw Error(element, typeName + " isn't an object type this game knows.");

                dynamic obj = TypeLibrary.CreateObject(type);
                if (IsInternalId(kv.Key))
                {
                    int id = ParseInternalId(kv.Key);
                    obj.SetInstanceGuid(new AssetClassGuid(id < 0 || usedIds.Contains(id) ? nextId++ : id));

                    // a rebuilt object keeps the name it had in the Editor
                    PropertyInfo idProperty = type.GetProperty("__Id");
                    if (rebuildNumbered && idProperty != null && idProperty.CanWrite && assetByStableId.TryGetValue(kv.Key, out object old) && old.GetType() == type)
                        idProperty.SetValue(obj, idProperty.GetValue(old));
                }
                else
                    obj.SetInstanceGuid(new AssetClassGuid(Guid.Parse(kv.Key), nextId++));

                usedIds.Add(((AssetClassGuid)obj.GetInstanceGuid()).InternalId);
                ObjectPlan plan = new ObjectPlan { Target = obj, Type = type, Element = element, IsNew = true };
                objectsByKey.Add(kv.Key, plan);
                plans.Add(plan);
            }

            return plans;
        }

        // the asset's object for an object key from the XML, or null
        private object FindInAsset(string key, string typeName)
        {
            object match = null;
            if (!IsInternalId(key))
                assetById.TryGetValue(key, out match);
            else if (exactNumbers)
                assetByStableId.TryGetValue(key, out match);
            else if (!(xmlPaths.TryGetValue(key, out string path) && assetByPath.TryGetValue(path, out match))
                && assetById.TryGetValue(key, out object byId) && !assetPaths.ContainsKey(byId))
            {
                // nothing in the asset points at it, so only its number is left to go by
                match = byId;
            }

            if (match != null && (match.GetType().Name != typeName || claimed.Contains(match)))
                return null;
            return match;
        }

        // the first field, as a path, that an object or struct element leaves out, or null
        private static string MissingField(XElement element, Type type, string path)
        {
            foreach (PropertyInfo pi in WrittenProperties(type).Where(p => p.CanWrite))
            {
                XElement child = element.Element(pi.Name);
                string childPath = path + "." + pi.Name;
                if (child == null)
                    return childPath;

                Type valueType = pi.PropertyType;
                bool isList = valueType.IsGenericType && valueType.GetGenericTypeDefinition() == typeof(List<>);
                if (isList)
                    valueType = valueType.GetGenericArguments()[0];
                if (!IsStruct(valueType))
                    continue;

                List<XElement> values = isList ? child.Elements().ToList() : new List<XElement> { child };
                for (int i = 0; i < values.Count; i++)
                {
                    string valuePath = isList ? childPath + "[" + i + "]" : childPath;
                    XElement inner = values[i].Elements().FirstOrDefault();
                    string missing = inner == null ? valuePath : MissingField(inner, valueType, valuePath);
                    if (missing != null)
                        return missing;
                }
            }
            return null;
        }

        private const string ChangedSinceExport = "the asset has changed since this XML was exported, and the file leaves out some objects that have no exported guid. Export the asset again and redo the edit in the new file, or import a full export.";

        // objects the asset keeps although nothing points at them; a rebuild would leave these behind unchanged
        private static bool HasLooseNumberedObjects(EbxAsset asset)
        {
            List<object> objects = asset.Objects.ToList();
            for (int i = 0; i < objects.Count; i++)
            {
                if (!GetGuid(objects[i]).IsExported && (i == 0 || asset.refCounts[i] == 0))
                    return true;
            }
            return false;
        }

        internal const string InternalIdPrefix = "00000000-0000-0000-0000-";

        private static bool IsInternalId(string key) => key.StartsWith(InternalIdPrefix);

        private static int ParseInternalId(string key) => int.TryParse(key.Substring(InternalIdPrefix.Length), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int id) ? id : -1;

        // numbers objects without an exported guid by where they are reached from the root and the exported objects, so
        // the numbers stay the same when the load order changes; EbxXmlWriter writes them, the import looks them up.
        // layout is a hash of where each number was found and what those objects hold, so an import can tell when they changed
        internal static Dictionary<object, int> StableIds(EbxAsset asset, out string layout)
        {
            Dictionary<object, int> ids = new Dictionary<object, int>(new ReferenceComparer());
            List<object> objects = asset.Objects.ToList();
            HashSet<object> inAsset = new HashSet<object>(objects, new ReferenceComparer());
            Queue<KeyValuePair<object, string>> queue = new Queue<KeyValuePair<object, string>>();
            StringBuilder trail = new StringBuilder();

            IEnumerable<object> starts = objects.Take(1).Concat(objects.Skip(1).Where(o => GetGuid(o).IsExported).OrderBy(o => GetGuid(o).ToString(), StringComparer.Ordinal));
            // nothing points at the leftovers, so load order is all there is for them
            IEnumerable<object> leftovers = objects.Where(o => !GetGuid(o).IsExported);
            foreach (object start in starts.Concat(leftovers))
            {
                AssetClassGuid guid = GetGuid(start);
                if (!guid.IsExported && ids.ContainsKey(start))
                    continue;

                string path = guid.IsExported ? guid.ToString() : "#" + ids.Count;
                if (!guid.IsExported)
                    Number(start, path, ids, queue, trail);
                else
                {
                    trail.Append(path).Append('\n');
                    queue.Enqueue(new KeyValuePair<object, string>(start, path));
                }

                while (queue.Count > 0)
                {
                    KeyValuePair<object, string> next = queue.Dequeue();
                    NumberTargets(next.Key, next.Value, true, !GetGuid(next.Key).IsExported, ids, inAsset, queue, trail, 0);
                }
            }

            using (System.Security.Cryptography.SHA1 sha = System.Security.Cryptography.SHA1.Create())
                layout = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(trail.ToString())), 0, 8).Replace("-", "");
            return ids;
        }

        private static void Number(object obj, string path, Dictionary<object, int> ids, Queue<KeyValuePair<object, string>> queue, StringBuilder trail)
        {
            trail.Append(ids.Count).Append(' ').Append(obj.GetType().Name).Append(' ').Append(path).Append('\n');
            ids.Add(obj, ids.Count);
            queue.Enqueue(new KeyValuePair<object, string>(obj, path));
        }

        // record: the value belongs to an object without an exported guid, so its content goes into the layout too
        private static void NumberTargets(object value, string path, bool isObject, bool record, Dictionary<object, int> ids, HashSet<object> inAsset, Queue<KeyValuePair<object, string>> queue, StringBuilder trail, int depth)
        {
            if (value == null || depth > 100)
                return;

            if (value is PointerRef pr)
            {
                if (pr.Type == PointerRefType.Internal && pr.Internal != null && inAsset.Contains(pr.Internal) && !GetGuid(pr.Internal).IsExported && !ids.ContainsKey(pr.Internal))
                    Number(pr.Internal, path, ids, queue, trail);
                if (record)
                {
                    string target = pr.Type == PointerRefType.External ? pr.External.FileGuid + "/" + pr.External.ClassGuid
                        : pr.Type == PointerRefType.Internal && pr.Internal != null ? (ids.TryGetValue(pr.Internal, out int id) ? "#" + id : GetGuid(pr.Internal).ToString())
                        : "null";
                    trail.Append(path).Append('>').Append(target).Append('\n');
                }
                return;
            }

            if (value is IList list)
            {
                if (record)
                    trail.Append(path).Append('#').Append(list.Count).Append('\n');
                for (int i = 0; i < list.Count; i++)
                    NumberTargets(list[i], path + "[" + i + "]", false, record, ids, inAsset, queue, trail, depth + 1);
                return;
            }

            if (!isObject && !IsStruct(value.GetType()))
            {
                if (record)
                    trail.Append(path).Append('=').Append(EbxTextFormat.FormatValue(value)).Append('\n');
                return;
            }

            foreach (PropertyInfo pi in WrittenProperties(value.GetType()))
                NumberTargets(pi.GetValue(value), path + "." + pi.Name, false, record, ids, inAsset, queue, trail, depth + 1);
        }

        private static Dictionary<object, string> AssetPaths(EbxAsset asset)
        {
            Dictionary<object, string> paths = new Dictionary<object, string>(new ReferenceComparer());
            HashSet<object> inAsset = new HashSet<object>(asset.Objects, new ReferenceComparer());
            foreach (object obj in asset.Objects.Where(o => GetGuid(o).IsExported).OrderBy(o => GetGuid(o).ToString(), StringComparer.Ordinal))
                AssetPathsOf(obj, GetGuid(obj).ToString(), paths, inAsset, 0, true);
            return paths;
        }

        private static void AssetPathsOf(object value, string path, Dictionary<object, string> paths, HashSet<object> inAsset, int depth, bool isObject = false)
        {
            if (value == null || depth > 200)
                return;

            if (value is PointerRef pr)
            {
                if (pr.Type == PointerRefType.Internal && pr.Internal != null && inAsset.Contains(pr.Internal) && !GetGuid(pr.Internal).IsExported && !paths.ContainsKey(pr.Internal))
                {
                    paths.Add(pr.Internal, path);
                    AssetPathsOf(pr.Internal, path, paths, inAsset, depth + 1, true);
                }
                return;
            }

            if (value is IList list)
            {
                for (int i = 0; i < list.Count; i++)
                    AssetPathsOf(list[i], path + "[" + i + "]", paths, inAsset, depth + 1);
                return;
            }

            if (!isObject && !IsStruct(value.GetType()))
                return;

            foreach (PropertyInfo pi in WrittenProperties(value.GetType()))
                AssetPathsOf(pi.GetValue(value), path + "/" + pi.Name, paths, inAsset, depth + 1);
        }

        private static Dictionary<string, string> XmlPaths(Dictionary<string, XElement> elements)
        {
            Dictionary<string, string> paths = new Dictionary<string, string>();
            foreach (KeyValuePair<string, XElement> kv in elements.Where(e => !IsInternalId(e.Key)).OrderBy(e => e.Key, StringComparer.Ordinal))
            {
                Type type = TypeLibrary.GetType(kv.Value.Name.LocalName);
                if (type != null)
                    XmlPathsOf(kv.Value, type, kv.Key, elements, paths, 0);
            }
            return paths;
        }

        private static void XmlPathsOf(XElement element, Type type, string path, Dictionary<string, XElement> elements, Dictionary<string, string> paths, int depth)
        {
            if (depth > 200)
                return;

            foreach (XElement child in element.Elements())
            {
                PropertyInfo pi = FindProperty(type, child.Name.LocalName);
                if (pi != null)
                    XmlValuePathsOf(child, pi.PropertyType, path + "/" + pi.Name, elements, paths, depth + 1);
            }
        }

        private static void XmlValuePathsOf(XElement element, Type type, string path, Dictionary<string, XElement> elements, Dictionary<string, string> paths, int depth)
        {
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
            {
                Type itemType = type.GetGenericArguments()[0];
                int i = 0;
                foreach (XElement member in element.Elements())
                    XmlValuePathsOf(member, itemType, path + "[" + i++ + "]", elements, paths, depth + 1);
            }
            else if (IsStruct(type))
            {
                XElement inner = element.Elements().FirstOrDefault();
                if (inner != null)
                    XmlPathsOf(inner, type, path, elements, paths, depth + 1);
            }
            else if (type == typeof(PointerRef))
            {
                string text = element.Value.Trim();
                int close = text.IndexOf("] ", StringComparison.Ordinal);
                if (!text.StartsWith("[") || text.StartsWith("[Ebx] ") || close < 0 || !Guid.TryParse(text.Substring(close + 2), out Guid guid))
                    return;

                string key = guid.ToString();
                if (IsInternalId(key) && !paths.ContainsKey(key))
                {
                    paths.Add(key, path);
                    Type targetType = elements.TryGetValue(key, out XElement target) ? TypeLibrary.GetType(target.Name.LocalName) : null;
                    if (targetType != null)
                        XmlPathsOf(target, targetType, path, elements, paths, depth + 1);
                }
            }
        }

        // the fields EbxXmlWriter writes, in its order
        private static IEnumerable<PropertyInfo> WrittenProperties(Type type)
        {
            return type.GetProperties(PropertyBindingFlags)
                .Where(p => p.GetIndexParameters().Length == 0 && p.GetCustomAttribute<IsTransientAttribute>() == null)
                .OrderBy(p => p.MetadataToken);
        }

        private static PropertyInfo FindProperty(Type type, string name)
        {
            PropertyInfo found = null;
            foreach (PropertyInfo pi in type.GetProperties(PropertyBindingFlags))
            {
                if (pi.Name != name || pi.GetIndexParameters().Length != 0)
                    continue;
                if (found == null || pi.DeclaringType.IsSubclassOf(found.DeclaringType))
                    found = pi;
            }
            return found;
        }

        private List<PropertyPlan> PlanProperties(XElement element, Type type, object current, string path)
        {
            List<PropertyPlan> plans = new List<PropertyPlan>();
            HashSet<string> seen = new HashSet<string>();

            foreach (XElement child in element.Elements())
            {
                string name = child.Name.LocalName;
                PropertyInfo pi = FindProperty(type, name);
                if (pi == null)
                    throw Error(child, type.Name + " has no field named " + name + ".");
                if (!seen.Add(name))
                    throw Error(child, name + " is in " + path + " twice.");
                if (pi.GetCustomAttribute<IsTransientAttribute>() != null || !pi.CanWrite)
                    continue;

                object currentValue = current != null ? pi.GetValue(current) : null;
                ValuePlan value = PlanValue(child, pi.PropertyType, currentValue, path + " > " + name);
                if (value != null)
                    plans.Add(new PropertyPlan { Property = pi, Value = value });
            }

            return plans;
        }

        // returns null when the XML holds the value the field already has
        private ValuePlan PlanValue(XElement element, Type type, object current, string path)
        {
            if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
                return PlanList(element, type, current as IList, path);

            if (IsStruct(type))
                return PlanStruct(element, type, current, path);

            if (element.HasElements)
                throw Error(element, path + " should be a single value.");

            return PlanLeaf(element, type, element.Value, current, path);
        }

        private ValuePlan PlanList(XElement element, Type type, IList current, string path)
        {
            Type itemType = type.GetGenericArguments()[0];
            List<XElement> members = element.Elements().ToList();

            string countText = (string)element.Attribute("Count");
            if (countText != null && (!int.TryParse(countText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int count) || count != members.Count))
                throw Error(element, path + " says Count=\"" + countText + "\" but has " + members.Count + " members.");

            ListPlan plan = new ListPlan { ListType = type };
            bool changed = current == null || current.Count != members.Count;

            for (int i = 0; i < members.Count; i++)
            {
                XElement member = members[i];
                if (member.Name.LocalName != "member")
                    throw Error(member, path + " should only hold <member> elements, found <" + member.Name.LocalName + ">.");

                string indexText = (string)member.Attribute("Index");
                if (indexText != null && indexText != i.ToString(CultureInfo.InvariantCulture))
                    throw Error(member, path + " member Index=\"" + indexText + "\" is out of order, expected " + i + ".");

                object currentItem = current != null && i < current.Count ? current[i] : null;
                ValuePlan item = PlanValue(member, itemType, currentItem, path + " > member " + i);

                if (item != null)
                    changed = true;
                // a new member that holds a default value (a null pointer) is planned as "keep", so give it one
                if (item == null && currentItem == null && itemType.IsValueType)
                    currentItem = Activator.CreateInstance(itemType);
                plan.Items.Add(item ?? new KeepPlan { Value = currentItem });
            }

            return changed ? plan : null;
        }

        private ValuePlan PlanStruct(XElement element, Type type, object current, string path)
        {
            List<XElement> children = element.Elements().ToList();
            if (children.Count != 1 || children[0].Name.LocalName != type.Name)
                throw Error(element, path + " should hold one <" + type.Name + "> element.");

            List<PropertyPlan> properties = PlanProperties(children[0], type, current, path);
            if (current != null && properties.Count == 0)
                return null;

            return new StructPlan { Type = type, Properties = properties };
        }

        private ValuePlan PlanLeaf(XElement element, Type type, string text, object current, string path)
        {
            if (type == typeof(PointerRef))
                return PlanPointer(element, text, current, path);

            // a value written the same way as now is kept as it is (also keeps values this can't parse, like boxed values)
            if (current != null && LeafText(current) == text)
                return null;

            object value;
            if (type == typeof(float))
            {
                if (!EbxTextFormat.TryParseFloat(text, out float f))
                    throw Error(element, path + ": \"" + text + "\" isn't a number.");
                // exports from before the number fix kept 7 digits; a value that only differs by that rounding is unchanged
                if (current is float cf && (SameBits(cf, f) || !exactNumbers && EbxTextFormat.TryParseFloat(cf.ToString("G7", CultureInfo.InvariantCulture), out float rounded) && SameBits(rounded, f)))
                    return null;
                return new LeafPlan { Value = f };
            }
            else if (type == typeof(double))
            {
                if (!EbxTextFormat.TryParseDouble(text, out double d))
                    throw Error(element, path + ": \"" + text + "\" isn't a number.");
                if (current is double cd && (BitConverter.DoubleToInt64Bits(cd) == BitConverter.DoubleToInt64Bits(d)
                    || !exactNumbers && EbxTextFormat.TryParseDouble(cd.ToString("G15", CultureInfo.InvariantCulture), out double rd) && BitConverter.DoubleToInt64Bits(rd) == BitConverter.DoubleToInt64Bits(d)))
                    return null;
                return new LeafPlan { Value = d };
            }
            else if (type == typeof(CString))
            {
                value = new CString(text);
            }
            else if (type == typeof(FileRef))
            {
                value = new FileRef(Unquote(element, text, "FileRef", path));
            }
            else if (type == typeof(TypeRef))
            {
                string name = Unquote(element, text, "TypeRef", path);
                if (current is TypeRef tr && tr.Guid != Guid.Empty)
                    throw Error(element, path + ": changing a TypeRef isn't supported for this game.");
                // older exports named a list type by its item type
                if (!exactNumbers && current is TypeRef list && list.Name == "List<" + name + ">")
                    return null;
                value = name == "(null)" ? new TypeRef() : new TypeRef(name);
            }
            else if (type == typeof(ResourceRef))
            {
                value = new ResourceRef(ParseHex(element, text, 16, path));
            }
            else if (type == typeof(byte))
            {
                value = (byte)ParseHex(element, text, 2, path);
            }
            else if (type == typeof(ushort))
            {
                value = (ushort)ParseHex(element, text, 4, path);
            }
            else if (type == typeof(ulong))
            {
                value = ParseHex(element, text, 16, path);
            }
            else if (type == typeof(uint) || type == typeof(int))
            {
                uint u = ParseHashOrNumber(element, text, current, path);
                value = type == typeof(int) ? (object)unchecked((int)u) : u;
            }
            else if (type == typeof(sbyte) || type == typeof(short) || type == typeof(long))
            {
                if (!long.TryParse(text.Trim().Replace('\u2212', '-'), NumberStyles.Integer, CultureInfo.InvariantCulture, out long l))
                    throw Error(element, path + ": \"" + text + "\" isn't a whole number.");
                try { value = Convert.ChangeType(l, type, CultureInfo.InvariantCulture); }
                catch (OverflowException) { throw Error(element, path + ": " + text + " is too big for a " + type.Name + "."); }
            }
            else if (type == typeof(bool))
            {
                if (!bool.TryParse(text.Trim(), out bool b))
                    throw Error(element, path + ": \"" + text + "\" should be True or False.");
                value = b;
            }
            else if (type == typeof(Guid))
            {
                if (!Guid.TryParse(text.Trim(), out Guid g))
                    throw Error(element, path + ": \"" + text + "\" isn't a Guid.");
                value = g;
            }
            else if (type.IsEnum)
            {
                try { value = Enum.Parse(type, text.Trim()); }
                catch (Exception ex) when (ex is ArgumentException || ex is OverflowException) { throw Error(element, path + ": \"" + text + "\" isn't one of the " + type.Name + " values."); }
            }
            else
            {
                throw Error(element, path + ": changing a " + type.Name + " field isn't supported.");
            }

            if (current != null && Equals(current, value))
                return null;

            return new LeafPlan { Value = value };
        }

        private ValuePlan PlanPointer(XElement element, string text, object current, string path)
        {
            PointerRef currentRef = current is PointerRef pr ? pr : new PointerRef();
            string s = text.Trim();

            if (s == "nullptr")
                return currentRef.Type == PointerRefType.Null ? null : new LeafPlan { Value = new PointerRef() };

            if (s.StartsWith("[Ebx] "))
            {
                Guid fileGuid, classGuid;
                string rest = s.Substring(6);
                if (rest.StartsWith("BadRef "))
                {
                    string[] parts = rest.Substring(7).Split('/');
                    if (parts.Length != 2 || !Guid.TryParse(parts[0], out fileGuid) || !Guid.TryParse(parts[1], out classGuid))
                        throw Error(element, path + ": \"" + text + "\" isn't a reference this can read.");
                }
                else
                {
                    int open = rest.LastIndexOf(" [", StringComparison.Ordinal);
                    if (open < 0 || !rest.EndsWith("]") || !Guid.TryParse(rest.Substring(open + 2, rest.Length - open - 3), out classGuid))
                        throw Error(element, path + ": \"" + text + "\" should look like [Ebx] asset/name [object guid].");

                    string assetName = rest.Substring(0, open);
                    Guid? found = findEbxGuid(assetName);
                    if (found == null)
                        throw Error(element, path + ": there's no asset named " + assetName + ".");
                    fileGuid = found.Value;
                }

                if (currentRef.Type == PointerRefType.External && currentRef.External.FileGuid == fileGuid && currentRef.External.ClassGuid == classGuid)
                    return null;

                return new LeafPlan { Value = new PointerRef(new EbxImportReference { FileGuid = fileGuid, ClassGuid = classGuid }) };
            }

            if (s.StartsWith("["))
            {
                int close = s.IndexOf("] ", StringComparison.Ordinal);
                if (close < 0)
                    throw Error(element, path + ": \"" + text + "\" isn't a reference this can read.");

                string typeName = s.Substring(1, close - 1);
                string guidText = s.Substring(close + 2).Trim();
                if (!Guid.TryParse(guidText, out Guid guid))
                    throw Error(element, path + ": \"" + text + "\" isn't a reference this can read.");

                string key = guid.ToString();
                if (!objectsByKey.TryGetValue(key, out ObjectPlan target))
                {
                    // an object the XML leaves out: find it in the asset the same way as the objects in the XML
                    if (layoutChanged && IsInternalId(key))
                        throw Error(element, path + ": " + ChangedSinceExport);
                    object found = FindInAsset(key, typeName);
                    if (found == null)
                        throw Error(element, path + ": there's no " + typeName + " " + guidText + " in this asset or the XML.");
                    if (!exactNumbers && IsInternalId(key) && !(currentRef.Type == PointerRefType.Internal && ReferenceEquals(currentRef.Internal, found)))
                        throw Error(element, "this XML comes from an older Frosty export and leaves out some of the asset's objects. Export the asset again with this version and edit that file.");
                    claimed.Add(found);
                    target = new ObjectPlan { Target = found, Type = found.GetType() };
                    objectsByKey.Add(key, target);
                }
                if (target.Type.Name != typeName)
                    throw Error(element, path + ": object " + guidText + " is a " + target.Type.Name + ", not a " + typeName + ".");

                if (currentRef.Type == PointerRefType.Internal && ReferenceEquals(currentRef.Internal, target.Target))
                    return null;

                return new LeafPlan { Value = new PointerRef(target.Target) };
            }

            throw Error(element, path + ": \"" + text + "\" isn't a reference this can read.");
        }

        private void ApplyProperties(object target, List<PropertyPlan> properties)
        {
            foreach (PropertyPlan plan in properties)
            {
                object current = plan.Property.GetValue(target);
                plan.Property.SetValue(target, Build(plan.Value, current));
            }
        }

        private object Build(ValuePlan plan, object current)
        {
            switch (plan)
            {
                case KeepPlan keep:
                    return keep.Value;

                case LeafPlan leaf:
                    ChangedValues++;
                    return leaf.Value;

                case StructPlan sp:
                    object value = current ?? Activator.CreateInstance(sp.Type);
                    ApplyProperties(value, sp.Properties);
                    return value;

                case ListPlan lp:
                    IList oldList = current as IList;
                    IList list = (IList)Activator.CreateInstance(lp.ListType);
                    for (int i = 0; i < lp.Items.Count; i++)
                        list.Add(Build(lp.Items[i], oldList != null && i < oldList.Count ? oldList[i] : null));
                    if (oldList == null || oldList.Count != list.Count)
                        ChangedValues++;
                    return list;
            }
            throw new InvalidOperationException();
        }

        private static string LeafText(object value)
        {
            switch (value)
            {
                case CString _:
                case FileRef _:
                case TypeRef _:
                case BoxedValueRef _:
                case ResourceRef _:
                    return value.ToString() ?? "";
                case byte b: return b.ToString("X2");
                case ushort us: return us.ToString("X4");
                case ulong ul: return ul.ToString("X16");
                case uint u: return HashText(unchecked((int)u), u);
                case int i: return HashText(i, unchecked((uint)i));
                default: return EbxTextFormat.FormatValue(value);
            }
        }

        private static string HashText(int hash, uint value)
        {
            string name = Utils.GetString(hash);
            return name.StartsWith("0x") ? name : name + " [" + value.ToString("X8") + "]";
        }

        // "name [1234ABCD]" (a known string), "0x1234abcd" or a plain number someone typed
        private static uint ParseHashOrNumber(XElement element, string text, object current, string path)
        {
            string s = text.Trim();
            int open = s.LastIndexOf(" [", StringComparison.Ordinal);
            if (open >= 0 && s.EndsWith("]"))
            {
                string name = s.Substring(0, open);
                uint number = (uint)ParseHex(element, s.Substring(open + 2, s.Length - open - 3), 8, path);
                uint nameHash = unchecked((uint)Fnv1.HashString(name));
                uint? currentNumber = current is int ci ? unchecked((uint)ci) : current as uint?;

                if (nameHash == number || currentNumber.HasValue && name == Utils.GetString(unchecked((int)currentNumber.Value)) && number != currentNumber)
                    return number;
                // only the name was edited
                if (currentNumber == number)
                    return nameHash;
                throw Error(element, path + ": the name " + name + " and the number [" + number.ToString("X8") + "] don't match; change only one of them.");
            }
            else if (!s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                s = s.Replace('\u2212', '-');
                if (long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out long l) && l >= int.MinValue && l <= uint.MaxValue)
                    return unchecked((uint)l);
                throw Error(element, path + ": \"" + text + "\" isn't a number or a hash.");
            }

            return (uint)ParseHex(element, s, 8, path);
        }

        private static ulong ParseHex(XElement element, string text, int digits, string path)
        {
            string s = text.Trim();
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(2);
            if (s.Length == 0 || s.Length > digits || !ulong.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong value))
                throw Error(element, path + ": \"" + text + "\" should be a hex number of up to " + digits + " digits.");
            return value;
        }

        private static string Unquote(XElement element, string text, string kind, string path)
        {
            string prefix = kind + " '";
            if (!text.StartsWith(prefix) || !text.EndsWith("'") || text.Length < prefix.Length + 1)
                throw Error(element, path + ": should look like " + kind + " '...'.");
            return text.Substring(prefix.Length, text.Length - prefix.Length - 1);
        }

        private static bool IsStruct(Type type)
        {
            return type.Namespace == "FrostySdk.Ebx" && !type.IsEnum && type != typeof(CString) && type != typeof(ResourceRef)
                && type != typeof(FileRef) && type != typeof(TypeRef) && type != typeof(BoxedValueRef) && type != typeof(PointerRef);
        }

        private static bool SameBits(float a, float b) => BitConverter.ToInt32(BitConverter.GetBytes(a), 0) == BitConverter.ToInt32(BitConverter.GetBytes(b), 0);

        private static AssetClassGuid GetGuid(object obj)
        {
            FieldInfo fi = obj.GetType().GetField("__Guid", BindingFlags.NonPublic | BindingFlags.Instance);
            return (AssetClassGuid)fi.GetValue(obj);
        }

        private static string TypeLabel(ObjectPlan plan) => plan.Type.Name + " " + (string)plan.Element.Attribute("Guid");

        private static InvalidDataException Error(XElement element, string message)
        {
            IXmlLineInfo info = element;
            string where = info.HasLineInfo() ? "Line " + info.LineNumber + ": " : "";
            return new InvalidDataException(where + char.ToUpper(message[0]) + message.Substring(1));
        }

        private class ReferenceComparer : IEqualityComparer<object>
        {
            public new bool Equals(object a, object b) => ReferenceEquals(a, b);
            public int GetHashCode(object obj) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj);
        }

        private class ObjectPlan
        {
            public object Target;
            public Type Type;
            public XElement Element;
            public bool IsNew;
            public List<PropertyPlan> Properties = new List<PropertyPlan>();
        }

        private class PropertyPlan
        {
            public PropertyInfo Property;
            public ValuePlan Value;
        }

        private abstract class ValuePlan { }

        private class LeafPlan : ValuePlan { public object Value; }

        private class KeepPlan : ValuePlan { public object Value; }

        private class StructPlan : ValuePlan
        {
            public Type Type;
            public List<PropertyPlan> Properties;
        }

        private class ListPlan : ValuePlan
        {
            public Type ListType;
            public List<ValuePlan> Items = new List<ValuePlan>();
        }
    }
}
