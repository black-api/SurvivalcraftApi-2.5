using System.Globalization;
using System.Xml;
using System.Xml.Linq;

namespace Engine.Serialization {
    public class XmlInputArchive : InputArchive {
        public XElement Node { get; private set; }

        public XmlInputArchive(XElement node, int version = 0, object context = null) : base(version, context) {
            ArgumentNullException.ThrowIfNull(node);
            Node = node;
        }

        public void Reset(XElement node, int version = 0, object context = null) {
            Node = node ?? throw new ArgumentNullException(nameof(node));
            Reset(version, context);
        }

        public override void Serialize(string name, ref sbyte value) {
            string value2 = null;
            Serialize(name, ref value2);
            value = sbyte.Parse(value2, CultureInfo.InvariantCulture);
        }

        public override void Serialize(string name, ref byte value) {
            string value2 = null;
            Serialize(name, ref value2);
            value = byte.Parse(value2, CultureInfo.InvariantCulture);
        }

        public override void Serialize(string name, ref short value) {
            string value2 = null;
            Serialize(name, ref value2);
            value = short.Parse(value2, CultureInfo.InvariantCulture);
        }

        public override void Serialize(string name, ref ushort value) {
            string value2 = null;
            Serialize(name, ref value2);
            value = ushort.Parse(value2, CultureInfo.InvariantCulture);
        }

        public override void Serialize(string name, ref int value) {
            string value2 = null;
            Serialize(name, ref value2);
            value = int.Parse(value2, CultureInfo.InvariantCulture);
        }

        public override void Serialize(string name, ref uint value) {
            string value2 = null;
            Serialize(name, ref value2);
            value = uint.Parse(value2, CultureInfo.InvariantCulture);
        }

        public override void Serialize(string name, ref long value) {
            string value2 = null;
            Serialize(name, ref value2);
            value = long.Parse(value2, CultureInfo.InvariantCulture);
        }

        public override void Serialize(string name, ref ulong value) {
            string value2 = null;
            Serialize(name, ref value2);
            value = ulong.Parse(value2, CultureInfo.InvariantCulture);
        }

        public override void Serialize(string name, ref float value) {
            string value2 = null;
            Serialize(name, ref value2);
            value = float.Parse(value2, CultureInfo.InvariantCulture);
        }

        public override void Serialize(string name, ref double value) {
            string value2 = null;
            Serialize(name, ref value2);
            value = double.Parse(value2, CultureInfo.InvariantCulture);
        }

        public override void Serialize(string name, ref bool value) {
            string value2 = null;
            Serialize(name, ref value2);
            if (string.Equals(value2, "False", StringComparison.OrdinalIgnoreCase)) {
                value = false;
                return;
            }
            if (string.Equals(value2, "True", StringComparison.OrdinalIgnoreCase)) {
                value = true;
                return;
            }
            throw new InvalidOperationException($"Cannot convert string \"{value2}\" to a Boolean.");
        }

        public override void Serialize(string name, ref char value) {
            string value2 = null;
            Serialize(name, ref value2);
            if (value2.Length == 1) {
                value = value2[0];
                return;
            }
            throw new InvalidOperationException($"Cannot convert string \"{value2}\" to a Char.");
        }

        public override void Serialize(string name, ref string value) {
            if (name == null) {
                value = Node.Value;
                return;
            }
            if (name.StartsWith("_value:", StringComparison.Ordinal)) {
                string childName = name["_value:".Length..];
                EnterNode(childName);
                try {
                    Serialize(null, ref value);
                }
                finally {
                    LeaveNode(childName);
                }
                return;
            }
            if (name == "_name") {
                value = Node.Name.LocalName;
                return;
            }
            if (name == "_comment") {
                value = string.Empty;
                return;
            }
            XAttribute xAttribute = Node.Attribute(name);
            if (xAttribute != null) {
                value = xAttribute.Value;
                return;
            }
            throw new InvalidOperationException($"Required XML node \"{name}\" not found.");
        }

        public override void Serialize(string name, ref byte[] value) {
            string value2 = null;
            Serialize(name, ref value2);
            value = Convert.FromBase64String(value2);
        }

        public override void Serialize(string name, int length, ref byte[] value) {
            string value2 = null;
            Serialize(name, ref value2);
            value = Convert.FromBase64String(value2);
            if (value.Length != length) {
                throw new InvalidOperationException("Invalid fixed array length.");
            }
        }

        public override void Serialize<T>(string name, ref T? value) {
            EnterNode(name);
            bool hasValue = false;
            Serialize("HasValue", ref hasValue);
            if (hasValue) {
                T inner = value != null ? value.Value : default;
                base.Serialize<T>("Value", ref inner);
                value = inner;
            }
            else {
                value = null;
            }
            LeaveNode(name);
        }

        public override void SerializeCollection<T>(string name, ICollection<T> collection) {
            EnterNode(name);
            SerializeData serializeData = GetSerializeData(typeof(T), true);
            using (IEnumerator<T> enumerator = collection.Count > 0 ? collection.GetEnumerator() : null) {
                foreach (XElement item in Node.Elements()) {
                    Node = item;
                    if (enumerator != null
                        && enumerator.MoveNext()) {
                        T value = enumerator.Current;
                        ReadObject(null, serializeData, ref value, false);
                    }
                    else {
                        T value2 = default;
                        ReadObject(null, serializeData, ref value2, true);
                        collection.Add(value2);
                    }
                    Node = Node.Parent;
                }
            }
            LeaveNode(name);
        }

        public override void SerializeDictionary<K, V>(string name, IDictionary<K, V> dictionary) {
            EnterNode(name);
            SerializeData serializeData = GetSerializeData(typeof(K), true);
            SerializeData serializeData2 = GetSerializeData(typeof(V), true);
            XElement container = Node;
            try {
                foreach (XElement child in container.Elements()) {
                    Node = child;
                    K key = default;
                    if (serializeData.IsHumanReadableSupported) {
                        key = (K)HumanReadableConverter.ConvertFromString(typeof(K), XmlConvert.DecodeName(child.Name.LocalName));
                    }
                    else {
                        ReadObject("k", serializeData, ref key, true);
                    }
                    bool existing = dictionary.TryGetValue(key, out V value);
                    ReadObject(serializeData.IsHumanReadableSupported ? null : "v", serializeData2, ref value, !existing);
                    if (!existing) {
                        dictionary.Add(key, value);
                    }
                }
            }
            finally {
                Node = container;
                LeaveNode(name);
            }
        }

        public override void ReadObjectInfo(out int? objectId, out bool isReference, out Type runtimeType) {
            XAttribute xAttribute = Node.Attribute("_ref");
            if (xAttribute != null) {
                runtimeType = null;
                isReference = true;
                objectId = int.Parse(xAttribute.Value);
                return;
            }
            XAttribute xAttribute2 = Node.Attribute("_def");
            objectId = !string.IsNullOrEmpty(xAttribute2?.Value) ? int.Parse(xAttribute2.Value, CultureInfo.InvariantCulture) : null;
            XAttribute xAttribute3 = Node.Attribute("_type");
            if (xAttribute3 != null) {
                runtimeType = TypeCache.FindType(xAttribute3.Value, false, true);
            }
            else {
                runtimeType = null;
            }
            isReference = false;
        }

        protected override void ReadObject(string name, SerializeData staticSerializeData, ref object value, bool allowOverwriteOfExistingObject) {
            if (staticSerializeData.IsHumanReadableSupported) {
                string value2 = null;
                Serialize(name, ref value2);
                value = HumanReadableConverter.ConvertFromString(staticSerializeData.Type, value2);
            }
            else {
                EnterNode(name);
                try {
                    base.ReadObject(name, staticSerializeData, ref value, allowOverwriteOfExistingObject);
                }
                finally {
                    LeaveNode(name);
                }
            }
        }

        protected override void ReadObject<T>(string name, SerializeData staticSerializeData, ref T value, bool allowOverwriteOfExistingObject) {
            object value2 = value;
            ReadObject(name, staticSerializeData, ref value2, allowOverwriteOfExistingObject);
            value = (T)value2;
        }

        void EnterNode(string name) {
            if (name != null) {
                XElement xElement = Node.Element(name);
                Node = xElement ?? throw new InvalidOperationException($"XML element \"{name}\" not found.");
            }
        }

        void LeaveNode(string name) {
            if (name != null) {
                Node = Node.Parent;
            }
        }
    }
}
