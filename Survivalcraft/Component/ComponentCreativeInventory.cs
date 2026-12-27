using Comms;
using System.Globalization;
using Engine;
using GameEntitySystem;
using TemplatesDatabase;

namespace Game {
    public class ComponentCreativeInventory : Component, INetworkComponent, INetworkInventory {
        private CreativeInventoryNetState m_committedNetworkState;

        private bool m_isNetworkActiveSlotReceived;

        public int DroppedNetworkValues { get; private set; }

        public NetComponentKind NetworkKind => NetComponentKind.CreativeInventory;

        internal static int UnlimitedCount => NetworkManager.Role == NetworkRole.None ? m_largeNumber : 9999;

        internal static int UnlimitedCapacity => NetworkManager.Role == NetworkRole.None ? m_largeNumber << 1 : 9999 * 9999;

        internal class Order {
            public Block block;
            public int order;
            public int value;

            public Order(Block b, int o, int v) {
                block = b;
                order = o;
                value = v;
            }
        }

        public List<int> m_slots = [];

        public int m_activeSlotIndex;

        public int m_visibleSlotsCount = 10;

        public const int m_largeNumber = 0x1fffffff;
        public int OpenSlotsCount { get; set; }

        public int CategoryIndex { get; set; }

        public int PageIndex { get; set; }

        Project IInventory.Project => Project;

        public int ActiveSlotIndex {
            get => m_activeSlotIndex;
            set => m_activeSlotIndex = Math.Clamp(value, 0, VisibleSlotsCount - 1);
        }

        public int SlotsCount => m_slots.Count;

        public int VisibleSlotsCount {
            get => m_visibleSlotsCount;
            set {
                value = Math.Clamp(value, 0, 10);
                if (value == m_visibleSlotsCount) {
                    return;
                }
                m_visibleSlotsCount = value;
                ActiveSlotIndex = ActiveSlotIndex;
                ComponentFrame componentFrame = Entity.FindComponent<ComponentFrame>();
                if (componentFrame != null && NetScopes.IsAuthority) {
                    Vector3 position = componentFrame.Position + new Vector3(0f, 0.5f, 0f);
                    Vector3 velocity = 1f * componentFrame.Rotation.GetForwardVector();
                    for (int i = m_visibleSlotsCount; i < 10; i++) {
                        ComponentInventoryBase.DropSlotItems(this, i, position, velocity);
                    }
                }
            }
        }

        public override void Load(ValuesDictionary valuesDictionary, IdToEntityMap idToEntityMap) {
            m_activeSlotIndex = valuesDictionary.GetValue<int>("ActiveSlotIndex");
            OpenSlotsCount = valuesDictionary.GetValue<int>("OpenSlotsCount");
            CategoryIndex = valuesDictionary.GetValue<int>("CategoryIndex");
            PageIndex = valuesDictionary.GetValue<int>("PageIndex");
            for (int i = 0; i < OpenSlotsCount; i++) {
                m_slots.Add(0);
            }
            List<Order> orders = [];
            foreach (Block item in BlocksManager.Blocks) {
                foreach (int creativeValue in item.GetCreativeValues()) {
                    orders.Add(new Order(item, item.GetDisplayOrder(creativeValue), creativeValue));
                }
            }
            IOrderedEnumerable<Order> orderList = orders.OrderBy(o => o.order);
            foreach (Order c in orderList) {
                m_slots.Add(c.value);
            }
            ValuesDictionary value = valuesDictionary.GetValue<ValuesDictionary>("Slots", null);
            if (value == null) {
                CommitNetworkState();
                return;
            }
            for (int j = 0; j < OpenSlotsCount; j++) {
                ValuesDictionary value2 = value.GetValue<ValuesDictionary>($"Slot{j.ToString(CultureInfo.InvariantCulture)}", null);
                if (value2 != null) {
                    m_slots[j] = value2.GetValue<int>("Contents");
                }
            }
            CommitNetworkState();
        }

        public override void Save(ValuesDictionary valuesDictionary, EntityToIdMap entityToIdMap) {
            valuesDictionary.SetValue("ActiveSlotIndex", m_activeSlotIndex);
            valuesDictionary.SetValue("CategoryIndex", CategoryIndex);
            valuesDictionary.SetValue("PageIndex", PageIndex);
            ValuesDictionary valuesDictionary2 = new();
            valuesDictionary.SetValue("Slots", valuesDictionary2);
            for (int i = 0; i < OpenSlotsCount; i++) {
                if (m_slots[i] != 0) {
                    ValuesDictionary valuesDictionary3 = new();
                    valuesDictionary2.SetValue($"Slot{i.ToString(CultureInfo.InvariantCulture)}", valuesDictionary3);
                    valuesDictionary3.SetValue("Contents", m_slots[i]);
                }
            }
        }

        public virtual int GetSlotValue(int slotIndex) {
            if (slotIndex >= 0
                && slotIndex < m_slots.Count) {
                return m_slots[slotIndex];
            }
            return 0;
        }

        public virtual int GetSlotCount(int slotIndex) {
            if (slotIndex >= 0
                && slotIndex < m_slots.Count) {
                if (m_slots[slotIndex] == 0) {
                    return 0;
                }
                return UnlimitedCount;
            }
            return 0;
        }

        public virtual int GetSlotCapacity(int slotIndex, int value) {
            if (slotIndex >= VisibleSlotsCount
                && slotIndex < 10) {
                return 0;
            }
            if (slotIndex >= 0
                && slotIndex < OpenSlotsCount) {
                return UnlimitedCapacity;
            }
            int num = Terrain.ExtractContents(value);
            if (BlocksManager.Blocks[num].IsNonDuplicable_(value)) {
                return UnlimitedCount;
            }
            return UnlimitedCapacity;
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
            if (slotIndex < OpenSlotsCount) {
                return 0;
            }
            return UnlimitedCount;
        }

        public virtual void AddSlotItems(int slotIndex, int value, int count) {
            InventorySlotHook.Before(this, slotIndex);
            if (slotIndex >= 0
                && slotIndex < OpenSlotsCount) {
                m_slots[slotIndex] = value;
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
            if (slotIndex >= OpenSlotsCount) {
                processedValue = 0;
                processedCount = 0;
            }
            else {
                processedValue = value;
                processedCount = count;
            }
        }

        internal int GetQuickTransferCount(int slotIndex) {
            int count = GetSlotCount(slotIndex);
            return NetworkManager.Role != NetworkRole.None && !SettingsManager.CreativeDragMaxStacking
                ? MathUtils.Min(count, 1) : count;
        }

        public virtual int RemoveSlotItems(int slotIndex, int count) =>
            RemoveSlotItemsCore(slotIndex, count, NetworkManager.Role == NetworkRole.None && SettingsManager.CreativeDragMaxStacking);

        internal int RemoveSlotItemsCore(int slotIndex, int count, bool allowStack) {
            if ((uint)slotIndex >= (uint)m_slots.Count || count <= 0) {
                return 0;
            }
            InventorySlotHook.Before(this, slotIndex);
            int num = Terrain.ExtractContents(m_slots[slotIndex]);
            if (slotIndex < OpenSlotsCount) {
                if (BlocksManager.Blocks[num].IsNonDuplicable_(m_slots[slotIndex])) {
                    m_slots[slotIndex] = 0;
                    return 1;
                }
                if (count >= UnlimitedCount) {
                    m_slots[slotIndex] = 0;
                    return 1;
                }
            }
            if (allowStack) {
                int maxStacking = BlocksManager.Blocks[num].GetMaxStacking(m_slots[slotIndex]);
                return MathUtils.Min(maxStacking, count);
            }
            return 1;
        }

        public virtual void DropAllItems(Vector3 position) { }

        private CreativeInventoryNetState GetNetworkState() {
            CreativeInventoryNetState result = CreativeInventoryNetState.Create(OpenSlotsCount);
            for (int i = 0; i < OpenSlotsCount; i++) {
                result.SetSlot(i, m_slots[i]);
            }
            result.ActiveSlotIndex = ((ActiveSlotIndex >= 0 && ActiveSlotIndex < OpenSlotsCount) ? ActiveSlotIndex : (-1));
            return result;
        }

        public NetworkChanges GetNetworkChanges() {
            if (m_committedNetworkState.SlotsCount != OpenSlotsCount) {
                return NetworkChanges.Privileged;
            }
            for (int i = 0; i < OpenSlotsCount; i++) {
                if (InventoryNetState.NormalizeValue(m_slots[i]) != m_committedNetworkState.Values[i]) {
                    return NetworkChanges.Privileged;
                }
            }
            return NetworkChanges.None;
        }

        public void CommitNetworkState() {
            m_committedNetworkState = GetNetworkState();
        }

        public void WriteNetworkState(Writer writer, bool includePublic, bool includePrivileged) {
            CreativeInventoryNetState networkState = GetNetworkState();
            CreativeInventoryNetState.Write(writer, networkState);
        }

        public void ReadNetworkState(Reader reader, bool includePublic, bool includePrivileged) {
            int rejectedCount = 0;
            CreativeInventoryNetState state = CreativeInventoryNetState.Read(reader, ComponentInventoryBase.IsValidNetworkValue, ref rejectedCount);
            if (state.SlotsCount != OpenSlotsCount) {
                throw new InvalidOperationException($"Creative inventory state of {state.SlotsCount} open slots for an inventory of {OpenSlotsCount}.");
            }
            if (rejectedCount > 0 && DroppedNetworkValues == 0) {
                Log.Warning($"Creative inventory state: {rejectedCount} slots of unknown contents emptied (Net/Entities)");
            }
            DroppedNetworkValues += rejectedCount;
            for (int i = 0; i < state.Values.Length; i++) {
                int num = state.Values[i];
                if (!InventorySlotHook.DeferServerSlot(this, i, num, (num != 0) ? 9999 : 0)) {
                    m_slots[i] = num;
                }
            }
            if (!m_isNetworkActiveSlotReceived) {
                m_isNetworkActiveSlotReceived = true;
                if (state.ActiveSlotIndex >= 0) {
                    ActiveSlotIndex = state.ActiveSlotIndex;
                }
            }
        }

        public void SetNetworkSlot(int index, int value, int count) {
            if (index >= 0 && index < OpenSlotsCount) {
                m_slots[index] = ((count > 0) ? value : 0);
            }
        }
    }
}
