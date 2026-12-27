namespace Engine.Serialization {
    internal class ValueTupleSerializer<T1, T2> : ISerializer<ValueTuple<T1, T2>> {
        public void Serialize(InputArchive archive, ref ValueTuple<T1, T2> value) {
            T1 item1 = default;
            T2 item2 = default;
            archive.Serialize<T1>("Item1", ref item1);
            archive.Serialize<T2>("Item2", ref item2);
            value = new ValueTuple<T1, T2>(item1, item2);
        }

        public void Serialize(OutputArchive archive, ValueTuple<T1, T2> value) {
            archive.Serialize<T1>("Item1", value.Item1);
            archive.Serialize<T2>("Item2", value.Item2);
        }
    }
}
