namespace Engine.Serialization {
    public abstract class InputArchive : Archive {
        Dictionary<int, object> m_objectById = [];

        DynamicArray<object> m_stack = new();

        public ReadOnlyList<object> Stack => new(m_stack);

        protected InputArchive(int version, object context) : base(version, context) { }

        protected new void Reset(int version, object context) {
            base.Reset(version, context);
            m_objectById.Clear();
            m_stack.Clear();
            GetExternalObjectFunc = null;
        }

        // 表内未命中时按负 id 回调 GetExternalObjectFunc 解析外部对象，仍无则抛
        public object GetObjectById(int id) {
            if (!m_objectById.TryGetValue(id, out object value)) {
                value = GetExternalObjectFunc?.Invoke(-id);
            }
            if (value == null) {
                throw new InvalidOperationException($"Object with id {id} not found when deserializing.");
            }
            return value;
        }

        public void AssignObjectToId(int id, object value) {
            m_objectById.Add(id, value);
        }

        public abstract void Serialize(string name, ref sbyte value);

        public abstract void Serialize(string name, ref byte value);

        public abstract void Serialize(string name, ref short value);

        public abstract void Serialize(string name, ref ushort value);

        public abstract void Serialize(string name, ref int value);

        public abstract void Serialize(string name, ref uint value);

        public abstract void Serialize(string name, ref long value);

        public abstract void Serialize(string name, ref ulong value);

        public abstract void Serialize(string name, ref float value);

        public abstract void Serialize(string name, ref double value);

        public abstract void Serialize(string name, ref bool value);

        public abstract void Serialize(string name, ref char value);

        public abstract void Serialize(string name, ref string value);

        public abstract void Serialize(string name, ref byte[] value);

        public abstract void Serialize(string name, int length, ref byte[] value);

        public abstract void Serialize<T>(string name, ref T? value) where T : struct;

        public abstract void SerializeCollection<T>(string name, ICollection<T> collection);

        public abstract void SerializeDictionary<K, V>(string name, IDictionary<K, V> dictionary);

        public void Serialize(string name, Type type, ref object value) {
            ReadObject(name, GetSerializeData(type, true), ref value, true);
        }

        public void Serialize(string name, Type type, object value) {
            if (value == null) {
                throw new InvalidOperationException("Value cannot be null");
            }
            ReadObject(name, GetSerializeData(type, true), ref value, false);
        }

        public void Serialize<T>(string name, T value) where T : class {
            ReadObject(name, GetSerializeData(typeof(T), true), ref value, false);
        }

        public void Serialize<T>(string name, ref T value) {
            ReadObject(name, GetSerializeData(typeof(T), true), ref value, true);
        }

        public virtual void Serialize<T>(string name, Action<T> setter) {
            T value = default;
            ReadObject(name, GetSerializeData(typeof(T), true), ref value, true);
            setter(value);
        }

        public T Serialize<T>(string name) {
            T value = default;
            ReadObject(name, GetSerializeData(typeof(T), true), ref value, true);
            return value;
        }

        public object Serialize(string name, Type type) {
            object value = null;
            Serialize(name, type, ref value);
            return value;
        }

        public List<T> SerializeCollection<T>(string name) {
            List<T> list = new();
            SerializeCollection(name, list);
            return list;
        }

        public void SerializeCollection<T>(string name, Action<T> adder) {
            List<T> list = new();
            SerializeCollection(name, list);
            foreach (T item in list) {
                adder(item);
            }
        }

        public Dictionary<K, V> SerializeDictionary<K, V>(string name) {
            Dictionary<K, V> dictionary = new();
            SerializeDictionary(name, dictionary);
            return dictionary;
        }

        public T FindParentObject<T>(bool throwIfNotFound = true) where T : class {
            for (int num = m_stack.Count - 1; num >= 0; num--) {
                if (m_stack[num] is T result) {
                    return result;
                }
            }
            if (throwIfNotFound) {
                throw new InvalidOperationException($"Required parent object of type {typeof(T).FullName} not found on serialization stack.");
            }
            return null;
        }

        public abstract void ReadObjectInfo(out int? objectId, out bool isReference, out Type runtimeType);

        protected virtual void ReadObject(string name, SerializeData staticSerializeData, ref object value, bool allowOverwriteOfExistingObject) {
            if (!staticSerializeData.UseObjectInfo
                || !UseObjectInfos) {
                ReadObjectWithoutObjectInfo(staticSerializeData, ref value);
            }
            else {
                ReadObjectWithObjectInfo(staticSerializeData, ref value, allowOverwriteOfExistingObject);
            }
        }

        protected virtual void ReadObject<T>(string name, SerializeData staticSerializeData, ref T value, bool allowOverwriteOfExistingObject) {
            if (staticSerializeData.IsValueType) {
                staticSerializeData.VerifySerializable();
                ((SerializeData<T>)staticSerializeData).ReadGeneric(this, ref value);
            }
            else {
                object value2 = value;
                ReadObject(name, staticSerializeData, ref value2, allowOverwriteOfExistingObject);
                value = (T)value2;
            }
        }

        void ReadObjectWithoutObjectInfo(SerializeData staticSerializeData, ref object value) {
            Type type = value?.GetType();
            SerializeData serializeData = !(type == null) && !(staticSerializeData.Type == type)
                ? GetSerializeData(type, false)
                : staticSerializeData;
            if (serializeData.AutoConstruct == AutoConstructMode.Yes
                && value == null) {
                value = serializeData.CreateInstance();
            }
            serializeData.VerifySerializable();
            ReadBody(serializeData, ref value);
        }

        void ReadBody(SerializeData serializeData, ref object value) {
            m_stack.Add(value);
            try {
                serializeData.Read(this, ref value);
            }
            finally {
                m_stack.RemoveAtEnd();
            }
        }

        void ReadObjectWithObjectInfo(SerializeData staticSerializeData, ref object value, bool allowOverwriteOfExistingObject) {
            ReadObjectInfo(out int? objectId, out bool isReference, out Type runtimeType);
            if (objectId == 0) {
                if (!allowOverwriteOfExistingObject
                    && value != null) {
                    throw new InvalidOperationException("Serializing null reference into an existing object.");
                }
                return;
            }
            if (isReference) {
                if (!allowOverwriteOfExistingObject
                    && value != null) {
                    throw new InvalidOperationException("Serializing a reference into an existing object.");
                }
                value = GetObjectById(objectId.Value);
                return;
            }
            Type type = value?.GetType();
            SerializeData serializeData;
            if (!(type != null)) {
                serializeData = !(runtimeType != null) ? staticSerializeData : GetSerializeData(runtimeType, false);
            }
            else {
                if (runtimeType != null
                    && runtimeType != type) {
                    throw new InvalidOperationException("Serialized object has different type than existing object.");
                }
                serializeData = GetSerializeData(type, false);
            }
            if (serializeData.AutoConstruct == AutoConstructMode.Yes
                && value == null) {
                value = serializeData.CreateInstance();
            }
            serializeData.VerifySerializable();
            // 已有实例在读 body 之前即注册，循环引用回指才能命中；null 实例读完后注册
            bool hasExistingValue = value != null;
            if (objectId.HasValue
                && hasExistingValue) {
                AssignObjectToId(objectId.Value, value);
            }
            ReadBody(serializeData, ref value);
            if (objectId.HasValue
                && !hasExistingValue) {
                AssignObjectToId(objectId.Value, value);
            }
        }

        public Func<int, object> GetExternalObjectFunc;
    }
}
