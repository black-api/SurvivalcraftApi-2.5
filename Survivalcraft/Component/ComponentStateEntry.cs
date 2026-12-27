namespace Game {
    public struct ComponentStateEntry {
        public NetComponentKind Kind;
        public byte[] Bytes;
        public int Offset;
        public int Count;

        public ComponentStateEntry(NetComponentKind kind, byte[] payload) : this(kind, payload, 0, payload?.Length ?? 0) { }

        public ComponentStateEntry(NetComponentKind kind, byte[] payload, int offset, int length) {
            Kind = kind;
            Bytes = payload ?? Array.Empty<byte>();
            Offset = offset;
            Count = length;
        }
    }
}
