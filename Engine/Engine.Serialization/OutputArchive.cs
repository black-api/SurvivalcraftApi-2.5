namespace Engine.Serialization {
    public abstract class OutputArchive : Archive {
        int m_nextObjectId = 1;

        Dictionary<object, int> m_idByObject = [];

        DynamicArray<object> m_stack = [];

        public ReadOnlyList<object> Stack => new(m_stack);

        protected OutputArchive(int version, object context) : base(version, context) { }

        protected new void Reset(int version, object context) {
            base.Reset(version, context);
            m_idByObject.Clear();
            m_stack.Clear();
            m_nextObjectId = 1;
            GetExternalIdFunc = null;
        }

        // 表内未命中时回调 GetExternalIdFunc 拿外部 id，以负数编码返回（0 保留给 null 引用）
        public int? GetIdByObject(object value) {
            if (m_idByObject.TryGetValue(value, out int id)) {
                return id;
            }
            int? externalId = GetExternalIdFunc?.Invoke(value);
            if (externalId < 0) {
                throw new InvalidOperationException("External object id must be >= 0");
            }
            return externalId == null ? null : -externalId.Value;
        }

        // 对象 id 在写 body 之前即注册，序列化循环引用时第二次遇到只会命中引用而不再递归
        public int AssignIdToObject(object value) {
            int id = m_nextObjectId++;
            m_idByObject.Add(value, id);
            return id;
        }

        public abstract void Serialize(string name, sbyte value);

        public abstract void Serialize(string name, byte value);

        public abstract void Serialize(string name, short value);

        public abstract void Serialize(string name, ushort value);

        public abstract void Serialize(string name, int value);

        public abstract void Serialize(string name, uint value);

        public abstract void Serialize(string name, long value);

        public abstract void Serialize(string name, ulong value);

        public abstract void Serialize(string name, float value);

        public abstract void Serialize(string name, double value);

        public abstract void Serialize(string name, bool value);

        public abstract void Serialize(string name, char value);

        public abstract void Serialize(string name, string value);

        public abstract void Serialize(string name, byte[] value);

        public abstract void Serialize(string name, int length, byte[] value);

        public abstract void Serialize<T>(string name, T? value) where T : struct;

        public void Serialize(string name, Type type, object value) {
            WriteObject(name, GetSerializeData(type, true), value);
        }

        public abstract void SerializeCollection<T>(string name, Func<T, string> itemNameFunc, IEnumerable<T> collection);

        public void SerializeCollection<T>(string name, IEnumerable<T> collection) {
            SerializeCollection(name, null, collection);
        }

        public abstract void SerializeDictionary<K, V>(string name, IDictionary<K, V> dictionary);

        public void Serialize<T>(string name, T value) {
            Serialize(name, typeof(T), value);
        }

        public T FindParentObject<T>(bool throwIfNotFound = true) where T : class {
            for (int i = m_stack.Count - 1; i >= 0; i--) {
                if (m_stack[i] is T result) {
                    return result;
                }
            }
            if (throwIfNotFound) {
                throw new InvalidOperationException($"Required parent object of type {typeof(T).FullName} not found on serialization stack.");
            }
            return default;
        }

        public abstract void WriteObjectInfo(int? objectId, bool isReference, Type runtimeType);

        protected virtual void WriteObject(string name, SerializeData staticSerializeData, object value) {
            SerializeData serializeData = staticSerializeData;
            if (staticSerializeData.UseObjectInfo && UseObjectInfos) {
                if (value == null) {
                    WriteObjectInfo(0, true, null);
                    return;
                }
                int? id = GetIdByObject(value);
                if (id.HasValue) {
                    WriteObjectInfo(id, true, null);
                    return;
                }
                Type type = value.GetType();
                if (type != staticSerializeData.Type) {
                    serializeData = GetSerializeData(type, false);
                }
                id = serializeData.UseObjectInfo ? AssignIdToObject(value) : null;
                WriteObjectInfo(id, false, type == staticSerializeData.Type ? null : type);
            }
            serializeData.VerifySerializable();
            m_stack.Add(value);
            try {
                serializeData.Write(this, value);
            }
            finally {
                m_stack.RemoveAtEnd();
            }
        }

        protected virtual void WriteObject<T>(string name, SerializeData staticSerializeData, T value) {
            if (staticSerializeData.IsValueType) {
                staticSerializeData.VerifySerializable();
                ((SerializeData<T>)staticSerializeData).WriteGeneric(this, value);
            }
            else {
                WriteObject(name, staticSerializeData, (object)value);
            }
        }

        public Func<object, int?> GetExternalIdFunc;
    }
}
