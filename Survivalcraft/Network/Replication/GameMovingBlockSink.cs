using System.Collections.Generic;
using Engine;

namespace Game;

public class GameMovingBlockSink {
    private readonly SubsystemMovingBlocks m_subsystem;

    public GameMovingBlockSink(SubsystemMovingBlocks subsystem) {
        m_subsystem = subsystem;
    }

    public IMovingBlockSet Add(MovingBlockSetAddMessage message) {
        List<MovingBlock> list = new List<MovingBlock>(message.Blocks.Length);
        for (int i = 0; i < message.Blocks.Length; i++) {
            MovingBlock item = message.Blocks[i];
            if (IsKnown(item.Value)) {
                list.Add(item);
            }
        }
        return m_subsystem.AddMirroredSet(message, list);
    }

    public void Change(IMovingBlockSet set, Point3 offset, int value) {
        int value2 = (IsKnown(value) ? value : 0);
        set.SetBlock(offset, value2);
    }

    public void Remove(IMovingBlockSet set, Vector3 position) {
        m_subsystem.RemoveMirroredSet(set, position);
    }

    public void Clear(IMovingBlockSet set) {
        m_subsystem.ClearMirroredSet(set);
    }

    private static bool IsKnown(int value) {
        int num = Terrain.ExtractContents(value);
        if (num > 0 && num < BlocksManager.Blocks.Length) {
            return BlocksManager.Blocks[num] != null;
        }
        return false;
    }
}
