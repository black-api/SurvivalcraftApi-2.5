using Comms;

namespace Game;

public abstract class Message {
    internal bool IsInPool;

    internal int ReturnCount;

    public abstract void Write(Writer writer);

    public abstract void Read(Reader reader);

    public virtual void Reset() {
    }
}
