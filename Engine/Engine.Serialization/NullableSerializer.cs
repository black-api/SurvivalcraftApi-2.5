namespace Engine.Serialization {
    public class NullableSerializer<T> : ISerializer<T?> where T : struct {
        public void Serialize(InputArchive archive, ref T? value) {
            archive.Serialize<T>(null, ref value);
        }

        public void Serialize(OutputArchive archive, T? value) {
            archive.Serialize<T>(null, value);
        }
    }
}
