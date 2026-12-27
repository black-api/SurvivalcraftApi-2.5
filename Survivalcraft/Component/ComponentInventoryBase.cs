using Comms;
using System.Globalization;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game {
    public abstract class ComponentInventoryBase : Component, INetworkComponent, INetworkInventory {
        private InventoryNetState m_committedNetworkState;

        public ComponentPlayer InteractingPlayer { get; set; }

        public static Func<bool[]> NetworkKnownContentsProvider { get; set; }

        public int DroppedNetworkValues { get; private set; }

        // Existing mod inventories may derive directly from this class.
        public virtual NetComponentKind NetworkKind => NetComponentKind.Inventory;

        public static bool IsValidNetworkValue(int value) {
            bool[] knownContents = NetworkKnownContentsProvider?.Invoke() ?? ChunkCodec.GetKnownContents();
            int contents = Terrain.ExtractContents(value);
            return contents < knownContents.Length && knownContents[contents];
        }

        public class Slot {
            public int Value;

            public int Count;
        }

        public List<Slot> m_slots = [];

        public Random m_random = new();

        Project IInventory.Project => Project;

        public virtual int SlotsCount => m_slots.Count;

        public virtual int VisibleSlotsCount {
            get => SlotsCount;
            set { }
        }

        public virtual int ActiveSlotIndex {
            get => -1;
            set { }
        }

        public static int FindAcquireSlotForItem(IInventory inventory, int value) {
            for (int i = 0; i < inventory.SlotsCount; i++) {
                if (inventory.GetSlotCount(i) > 0
                    && inventory.GetSlotValue(i) == value
                    && inventory.GetSlotCount(i) < inventory.GetSlotCapacity(i, value)) {
                    return i;
                }
            }
            for (int j = 0; j < inventory.SlotsCount; j++) {
                if (inventory.GetSlotCount(j) == 0
                    && inventory.GetSlotCapacity(j, value) > 0) {
                    return j;
                }
            }
            return -1;
        }

        public static int AcquireItems(IInventory inventory, int value, int count) {
            while (count > 0) {
                int num = FindAcquireSlotForItem(inventory, value);
                if (num < 0) {
                    break;
                }
                inventory.AddSlotItems(num, value, 1);
                count--;
            }
            return count;
        }

        public ComponentPlayer FindInteractingPlayer() {
            if (InteractingPlayer != null) {
                return InteractingPlayer;
            }
            ComponentPlayer componentPlayer = Entity.FindComponent<ComponentPlayer>();
            if (componentPlayer == null) {
                ComponentBlockEntity componentBlockEntity = Entity.FindComponent<ComponentBlockEntity>();
                if (componentBlockEntity != null) {
                    Vector3 position = new(componentBlockEntity.Coordinates);
                    componentPlayer = Project.FindSubsystem<SubsystemPlayers>(true).FindNearestPlayer(position);
                }
            }
            return componentPlayer;
        }

        public static void DropSlotItems(IInventory inventory, int slotIndex, Vector3 position, Vector3 velocity) {
            int slotCount = inventory.GetSlotCount(slotIndex);
            if (slotCount > 0) {
                int slotValue = inventory.GetSlotValue(slotIndex);
                int num = inventory.RemoveSlotItems(slotIndex, slotCount);
                if (num > 0) {
                    Entity entity = null;
                    if (inventory is Component component) {
                        entity = component.Entity;
                    }
                    inventory.Project.FindSubsystem<SubsystemPickables>(true).AddPickable(slotValue, num, position, velocity, null, entity);
                }
            }
        }

        public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap) {
            int value = valuesDictionary.GetValue<int>("SlotsCount");
            for (int i = 0; i < value; i++) {
                m_slots.Add(new Slot());
            }
            ValuesDictionary value2 = valuesDictionary.GetValue<ValuesDictionary>("Slots");
            for (int j = 0; j < m_slots.Count; j++) {
                ValuesDictionary value3 = value2.GetValue<ValuesDictionary>($"Slot{j.ToString(CultureInfo.InvariantCulture)}", null);
                if (value3 != null) {
                    Slot slot = m_slots[j];
                    slot.Value = value3.GetValue<int>("Contents");
                    slot.Count = value3.GetValue<int>("Count");
                }
            }
            CommitNetworkState();
        }

        public override void Save(ValuesDictionary valuesDictionary, EntityToIdMap entityToIdMap) {
            ValuesDictionary valuesDictionary2 = new();
            valuesDictionary.SetValue("Slots", valuesDictionary2);
            for (int i = 0; i < m_slots.Count; i++) {
                Slot slot = m_slots[i];
                if (slot.Count > 0) {
                    ValuesDictionary valuesDictionary3 = new();
                    valuesDictionary2.SetValue($"Slot{i.ToString(CultureInfo.InvariantCulture)}", valuesDictionary3);
                    valuesDictionary3.SetValue("Contents", slot.Value);
                    valuesDictionary3.SetValue("Count", slot.Count);
                }
            }
        }

        public virtual int GetSlotValue(int slotIndex) {
            if (slotIndex >= 0
                && slotIndex < m_slots.Count) {
                if (m_slots[slotIndex].Count <= 0) {
                    return 0;
                }
                return m_slots[slotIndex].Value;
            }
            return 0;
        }

        public virtual int GetSlotCount(int slotIndex) {
            if (slotIndex >= 0
                && slotIndex < m_slots.Count) {
                return m_slots[slotIndex].Count;
            }
            return 0;
        }

        public virtual int GetSlotCapacity(int slotIndex, int value) {
            if (slotIndex >= 0
                && slotIndex < m_slots.Count) {
                return BlocksManager.Blocks[Terrain.ExtractContents(value)].GetMaxStacking(value);
            }
            return 0;
        }

        public virtual int GetSlotProcessCapacity(int slotIndex, int value) {
            int slotCount = GetSlotCount(slotIndex);
            int slotValue = GetSlotValue(slotIndex);
            if (slotCount > 0
                && slotValue != 0) {
                SubsystemBlockBehavior[] blockBehaviors = Project.FindSubsystem<SubsystemBlockBehaviors>(true)
                    .GetBlockBehaviors(Terrain.ExtractContents(slotValue));
                for (int i = 0; i < blockBehaviors.Length; i++) {
                    int processInventoryItemCapacity = blockBehaviors[i].GetProcessInventoryItemCapacity(this, slotIndex, value);
                    if (processInventoryItemCapacity > 0) {
                        return processInventoryItemCapacity;
                    }
                }
            }
            return 0;
        }

        public virtual void AddSlotItems(int slotIndex, int value, int count) {
            InventorySlotHook.Before(this, slotIndex);
            if (count > 0
                && slotIndex >= 0
                && slotIndex < m_slots.Count) {
                Slot slot = m_slots[slotIndex];
                int slotValue = GetSlotValue(slotIndex);
                int slotCount = GetSlotCount(slotIndex);
                int slotCapacity = GetSlotCapacity(slotIndex, value);
                if (slotCount != 0
                    && slotValue != value) {
                    throw new InvalidOperationException(
                        $"Cannot add slot items because items are different. Slot {slotIndex} Contains BlockValue {slotValue} with count {slotCount}. The value to add is {value} with count {count}. Slot capacity is {slotCapacity}"
                    );
                }
                if ((long)slotCount + count > slotCapacity) {
                    throw new InvalidOperationException(
                        $"Cannot add slot items because it exceeded capacity. Slot {slotIndex} Contains BlockValue {slotValue} with count {slotCount}. The value to add is {value} with count {count}. Slot capacity is {slotCapacity}"
                    );
                }
                slot.Value = value;
                slot.Count += count;
            }
        }

        public virtual void ProcessSlotItems(int slotIndex, int value, int count, int processCount, out int processedValue, out int processedCount) {
            InventorySlotHook.Before(this, slotIndex);
            int slotCount = GetSlotCount(slotIndex);
            int slotValue = GetSlotValue(slotIndex);
            if (slotCount > 0
                && slotValue != 0) {
                SubsystemBlockBehavior[] blockBehaviors = Project.FindSubsystem<SubsystemBlockBehaviors>(true)
                    .GetBlockBehaviors(Terrain.ExtractContents(slotValue));
                foreach (SubsystemBlockBehavior subsystemBlockBehavior in blockBehaviors) {
                    int processInventoryItemCapacity = subsystemBlockBehavior.GetProcessInventoryItemCapacity(this, slotIndex, value);
                    if (processInventoryItemCapacity > 0) {
                        subsystemBlockBehavior.ProcessInventoryItem(
                            this,
                            slotIndex,
                            value,
                            count,
                            MathUtils.Min(processInventoryItemCapacity, processCount),
                            out processedValue,
                            out processedCount
                        );
                        return;
                    }
                }
            }
            processedValue = value;
            processedCount = count;
        }

        public virtual int RemoveSlotItems(int slotIndex, int count) {
            if (count <= 0) {
                return 0;
            }
            InventorySlotHook.Before(this, slotIndex);
            if (slotIndex >= 0
                && slotIndex < m_slots.Count) {
                Slot slot = m_slots[slotIndex];
                count = MathUtils.Min(count, GetSlotCount(slotIndex));
                slot.Count -= count;
                return count;
            }
            return 0;
        }

        public virtual void DropAllItems(Vector3 position) {
            for (int i = 0; i < SlotsCount; i++) {
                DropSlotItems(
                    this,
                    i,
                    position,
                    m_random.Float(5f, 10f) * Vector3.Normalize(new Vector3(m_random.Float(-1f, 1f), m_random.Float(1f, 2f), m_random.Float(-1f, 1f)))
                );
            }
        }

        public virtual NetworkChanges GetNetworkChanges() {
            if (!AreNetworkSlotsCommitted()) {
                return NetworkChanges.Privileged;
            }
            return NetworkChanges.None;
        }

        protected InventoryNetState GetNetworkSlotsState() {
            InventoryNetState result = InventoryNetState.Create(m_slots.Count);
            for (int i = 0; i < m_slots.Count; i++) {
                Slot slot = m_slots[i];
                int value = slot.Value;
                int count = Math.Clamp(slot.Count, 0, 9999);
                result.SetSlot(i, value, count);
            }
            int num = ActiveSlotIndex;
            if (num < 0 || num >= m_slots.Count) {
                num = -1;
            }
            result.ActiveSlotIndex = num;
            return result;
        }

        protected bool AreNetworkSlotsCommitted() {
            if (m_committedNetworkState.SlotsCount != m_slots.Count) {
                return false;
            }
            for (int i = 0; i < m_slots.Count; i++) {
                Slot slot = m_slots[i];
                int num = Math.Clamp(slot.Count, 0, 9999);
                int num2 = ((num > 0) ? InventoryNetState.NormalizeValue(slot.Value) : 0);
                if (m_committedNetworkState.Counts[i] != num || m_committedNetworkState.Values[i] != num2) {
                    return false;
                }
            }
            return true;
        }

        public virtual void CommitNetworkState() {
            m_committedNetworkState = GetNetworkSlotsState();
        }

        public virtual void WriteNetworkState(Writer writer, bool includePublic, bool includePrivileged) {
            InventoryNetState.Write(writer, GetNetworkSlotsState());
        }

        public virtual void ReadNetworkState(Reader reader, bool includePublic, bool includePrivileged) {
            int rejectedCount = 0;
            InventoryNetState state = InventoryNetState.Read(reader, IsValidNetworkValue, ref rejectedCount);
            CheckNetworkState(state.SlotsCount, rejectedCount);
            ApplyNetworkSlots(state);
        }

        protected void CheckNetworkState(int slots, int rejected) {
            if (slots != m_slots.Count) {
                throw new InvalidOperationException($"Inventory state of {slots} slots for an inventory of {m_slots.Count}.");
            }
            if (rejected > 0 && DroppedNetworkValues == 0) {
                Log.Warning($"Inventory state: {rejected} slots of unknown contents emptied (Net/Entities)");
            }
            DroppedNetworkValues += rejected;
        }

        protected virtual void ApplyNetworkSlots(InventoryNetState state) {
            for (int i = 0; i < state.SlotsCount; i++) {
                if (!InventorySlotHook.DeferServerSlot(this, i, state.Values[i], state.Counts[i])) {
                    m_slots[i].Value = state.Values[i];
                    m_slots[i].Count = state.Counts[i];
                }
            }
        }

        public virtual void SetNetworkSlot(int index, int value, int count) {
            if (index >= 0 && index < m_slots.Count) {
                m_slots[index].Value = value;
                m_slots[index].Count = count;
            }
        }
    }
}
