namespace Engine.Serialization {
    internal class ValueTupleSerializer<T1, T2, T3, T4> : ISerializer<ValueTuple<T1, T2, T3, T4>> {
        public void Serialize(InputArchive archive, ref ValueTuple<T1, T2, T3, T4> value) {
            T1 item1 = default;
            T2 item2 = default;
            T3 item3 = default;
            T4 item4 = default;
            archive.Serialize<T1>("Item1", ref item1);
            archive.Serialize<T2>("Item2", ref item2);
            archive.Serialize<T3>("Item3", ref item3);
            archive.Serialize<T4>("Item4", ref item4);
            value = new ValueTuple<T1, T2, T3, T4>(item1, item2, item3, item4);
        }

        public void Serialize(OutputArchive archive, ValueTuple<T1, T2, T3, T4> value) {
            archive.Serialize<T1>("Item1", value.Item1);
            archive.Serialize<T2>("Item2", value.Item2);
            archive.Serialize<T3>("Item3", value.Item3);
            archive.Serialize<T4>("Item4", value.Item4);
        }
    }
}
