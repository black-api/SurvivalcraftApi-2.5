using System.Xml.Linq;
using Engine;

namespace Game {
    public class FurnitureInventoryPanel : CanvasWidget {
        public CreativeInventoryWidget m_creativeInventoryWidget;

        public ComponentPlayer m_componentPlayer;

        public ListPanelWidget m_furnitureSetList;

        public GridPanelWidget m_inventoryGrid;

        public ButtonWidget m_addButton;

        public ButtonWidget m_moreButton;

        public int m_pagesCount;

        public int m_assignedPage;

        public bool m_ignoreSelectionChanged;

        public bool m_populateNeeded;
        private readonly bool m_isNetworkClient;
        private readonly FurnitureSetsPending m_pending;
        private int m_furnitureSetsVersion = -1;

        public static string fName = "FurnitureInventoryPanel";
        public SubsystemTerrain SubsystemTerrain { get; set; }

        public SubsystemFurnitureBlockBehavior SubsystemFurnitureBlockBehavior { get; set; }

        public ComponentFurnitureInventory ComponentFurnitureInventory { get; set; }

        public FurnitureInventoryPanel(CreativeInventoryWidget creativeInventoryWidget) {
            m_creativeInventoryWidget = creativeInventoryWidget;
            ComponentFurnitureInventory = creativeInventoryWidget.Entity.FindComponent<ComponentFurnitureInventory>(true);
            m_componentPlayer = creativeInventoryWidget.Entity.FindComponent<ComponentPlayer>(true);
            SubsystemFurnitureBlockBehavior = ComponentFurnitureInventory.Project.FindSubsystem<SubsystemFurnitureBlockBehavior>(true);
            SubsystemTerrain = ComponentFurnitureInventory.Project.FindSubsystem<SubsystemTerrain>(true);
            XElement node = ContentManager.Get<XElement>("Widgets/FurnitureInventoryPanel");
            LoadContents(this, node);
            m_furnitureSetList = Children.Find<ListPanelWidget>("FurnitureSetList");
            m_inventoryGrid = Children.Find<GridPanelWidget>("InventoryGrid");
            m_addButton = Children.Find<ButtonWidget>("AddButton");
            m_moreButton = Children.Find<ButtonWidget>("MoreButton");
            m_isNetworkClient = NetworkManager.Role == NetworkRole.Client;
            m_pending = new FurnitureSetsPending((m_componentPlayer.ActionRequests as ClientActionRequests)?.Actions);
            for (int i = 0; i < m_inventoryGrid.RowsCount; i++) {
                for (int j = 0; j < m_inventoryGrid.ColumnsCount; j++) {
                    InventorySlotWidget widget = new();
                    m_inventoryGrid.Children.Add(widget);
                    m_inventoryGrid.SetWidgetCell(widget, new Point2(j, i));
                }
            }
            m_furnitureSetList.ItemWidgetFactory = item => new FurnitureSetItemWidget(this, (FurnitureSet)item);
            m_furnitureSetList.SelectionChanged += delegate {
                if (!m_ignoreSelectionChanged
                    && ComponentFurnitureInventory.FurnitureSet != m_furnitureSetList.SelectedItem as FurnitureSet) {
                    ComponentFurnitureInventory.PageIndex = 0;
                    ComponentFurnitureInventory.FurnitureSet = m_furnitureSetList.SelectedItem as FurnitureSet;
                    if (ComponentFurnitureInventory.FurnitureSet == null) {
                        m_furnitureSetList.SelectedIndex = 0;
                    }
                    AssignInventorySlots();
                }
            };
            m_populateNeeded = true;
        }

        public void EditFurnitureSet(FurnitureSetRequestKind kind, FurnitureSet set, int designIndex, int delta, string name, Action local) {
            int index = set == null ? -1 : SubsystemFurnitureBlockBehavior.FurnitureSets.IndexOf(set);
            if (set != null && index < 0) {
                return;
            }
            if (m_componentPlayer.ActionRequests is ClientActionRequests client) {
                client.EditFurnitureSet((byte)kind, index, designIndex, delta, name);
            }
            else if (!m_isNetworkClient) {
                local();
            }
        }

        public override void Update() {
            if (m_furnitureSetsVersion != SubsystemFurnitureBlockBehavior.FurnitureSetsVersion) {
                ComponentFurnitureInventory.FurnitureSet = m_pending.OnTableChanged(
                    SubsystemFurnitureBlockBehavior.FurnitureSets, ComponentFurnitureInventory.FurnitureSet
                );
                Invalidate();
            }
            m_pending.Update();
            if (m_populateNeeded) {
                Populate();
                m_populateNeeded = false;
            }
            if (ComponentFurnitureInventory.PageIndex != m_assignedPage) {
                AssignInventorySlots();
            }
            m_creativeInventoryWidget.PageUpButton.IsEnabled = ComponentFurnitureInventory.PageIndex > 0;
            m_creativeInventoryWidget.PageDownButton.IsEnabled = ComponentFurnitureInventory.PageIndex < m_pagesCount - 1;
            m_creativeInventoryWidget.PageLabel.Text = m_pagesCount > 0
                ? $"{ComponentFurnitureInventory.PageIndex + 1}/{m_pagesCount}"
                : string.Empty;
            m_moreButton.IsEnabled = ComponentFurnitureInventory.FurnitureSet != null;
            if (Input.Scroll.HasValue
                && HitTestGlobal(Input.Scroll.Value.XY).IsChildWidgetOf(m_inventoryGrid)) {
                ComponentFurnitureInventory.PageIndex -= (int)Input.Scroll.Value.Z;
            }
            if (m_creativeInventoryWidget.PageUpButton.IsClicked) {
                --ComponentFurnitureInventory.PageIndex;
            }
            if (m_creativeInventoryWidget.PageDownButton.IsClicked) {
                ++ComponentFurnitureInventory.PageIndex;
            }
            ComponentFurnitureInventory.PageIndex = m_pagesCount > 0 ? Math.Clamp(ComponentFurnitureInventory.PageIndex, 0, m_pagesCount - 1) : 0;
            if (m_addButton.IsClicked) {
                List<Tuple<string, Action>> list = [
                    new(
                        LanguageControl.Get(fName, 6),
                        delegate {
                            if (SubsystemFurnitureBlockBehavior.FurnitureSets.Count < SubsystemFurnitureBlockBehavior.MaxFurnitureSets) {
                                NewFurnitureSet();
                            }
                            else {
                                DialogsManager.ShowDialog(
                                    m_componentPlayer.GuiWidget,
                                    new MessageDialog(LanguageControl.Get(fName, 24), LanguageControl.Get(fName, 25), LanguageControl.Ok, null, null)
                                );
                            }
                        }
                    )
                ];
                if (!m_isNetworkClient) {
                    list.Add(new(LanguageControl.Get(fName, 7), () => ImportFurnitureSet(SubsystemTerrain)));
                }
                DialogsManager.ShowDialog(
                    m_componentPlayer.GuiWidget,
                    new ListSelectionDialog(
                        LanguageControl.Get(fName, 8),
                        list,
                        64f,
                        t => ((Tuple<string, Action>)t).Item1,
                        delegate(object t) { ((Tuple<string, Action>)t).Item2(); }
                    )
                );
            }
            if (m_moreButton.IsClicked
                && ComponentFurnitureInventory.FurnitureSet is FurnitureSet selectedSet) {
                List<Tuple<string, Action>> list2 = [
                    new(LanguageControl.Get(fName, 9), RenameFurnitureSet),
                    new(
                        LanguageControl.Get(fName, 10),
                        delegate {
                            if (SubsystemFurnitureBlockBehavior.GetFurnitureSetDesigns(selectedSet).Any()) {
                                DialogsManager.ShowDialog(
                                    m_componentPlayer.GuiWidget,
                                    new MessageDialog(
                                        LanguageControl.Warning,
                                        LanguageControl.Get(fName, 26),
                                        LanguageControl.Get(fName, 27),
                                        LanguageControl.Get(fName, 28),
                                        delegate(MessageDialogButton b) {
                                            if (b == MessageDialogButton.Button1) {
                                                DeleteFurnitureSet(selectedSet);
                                            }
                                        }
                                    )
                                );
                            }
                            else {
                                DeleteFurnitureSet(selectedSet);
                            }
                        }
                    ),
                    new(LanguageControl.Get(fName, 11), delegate { MoveFurnitureSet(-1); }),
                    new(LanguageControl.Get(fName, 12), delegate { MoveFurnitureSet(1); }),
                    new(LanguageControl.Get(fName, 13), ExportFurnitureSet)
                ];
                DialogsManager.ShowDialog(
                    m_componentPlayer.GuiWidget,
                    new ListSelectionDialog(
                        LanguageControl.Get(fName, 14),
                        list2,
                        64f,
                        t => ((Tuple<string, Action>)t).Item1,
                        delegate(object t) { ((Tuple<string, Action>)t).Item2(); }
                    )
                );
            }
        }

        public override void UpdateCeases() {
            base.UpdateCeases();
            ComponentFurnitureInventory.ClearSlots();
            m_populateNeeded = true;
        }

        public void Invalidate() {
            m_populateNeeded = true;
        }

        public void Populate() {
            ComponentFurnitureInventory.FillSlots();
            m_furnitureSetsVersion = SubsystemFurnitureBlockBehavior.FurnitureSetsVersion;
            if (ComponentFurnitureInventory.FurnitureSet != null
                && SubsystemFurnitureBlockBehavior.FurnitureSets.IndexOf(ComponentFurnitureInventory.FurnitureSet) < 0) {
                ComponentFurnitureInventory.FurnitureSet = null;
            }
            try {
                m_ignoreSelectionChanged = true;
                m_furnitureSetList.ClearItems();
                m_furnitureSetList.AddItem(null);
                foreach (FurnitureSet furnitureSet in SubsystemFurnitureBlockBehavior.FurnitureSets) {
                    m_furnitureSetList.AddItem(furnitureSet);
                }
            }
            finally {
                m_ignoreSelectionChanged = false;
            }
            m_furnitureSetList.SelectedItem = ComponentFurnitureInventory.FurnitureSet;
            AssignInventorySlots();
        }

        public void AssignInventorySlots() {
            List<int> list = [];
            for (int i = 0; i < ComponentFurnitureInventory.SlotsCount; i++) {
                int slotValue = ComponentFurnitureInventory.GetSlotValue(i);
                int slotCount = ComponentFurnitureInventory.GetSlotCount(i);
                if (slotValue != 0
                    && slotCount > 0
                    && Terrain.ExtractContents(slotValue) == 227) {
                    int designIndex = FurnitureBlock.GetDesignIndex(Terrain.ExtractData(slotValue));
                    FurnitureDesign design = SubsystemFurnitureBlockBehavior.GetDesign(designIndex);
                    if (design != null
                        && design.FurnitureSet == ComponentFurnitureInventory.FurnitureSet) {
                        list.Add(i);
                    }
                }
            }
            List<InventorySlotWidget> list2 = new(from w in m_inventoryGrid.Children select w as InventorySlotWidget into w where w != null select w);
            int num = ComponentFurnitureInventory.PageIndex * list2.Count;
            for (int j = 0; j < list2.Count; j++) {
                if (num < list.Count) {
                    list2[j].AssignInventorySlot(ComponentFurnitureInventory, list[num]);
                }
                else {
                    list2[j].AssignInventorySlot(null, 0);
                }
                num++;
            }
            m_pagesCount = (list.Count + list2.Count - 1) / list2.Count;
            m_assignedPage = ComponentFurnitureInventory.PageIndex;
        }

        public void NewFurnitureSet() {
            ShowNameDialog(LanguageControl.Get(fName, 16), NewFurnitureSet);
        }

        private void ShowNameDialog(string initialName, Action<string> accepted) {
            void OnName(string name) {
                if (name != null) {
                    accepted(name);
                }
            }
            string title = LanguageControl.Get(fName, 15);
            if (NetworkManager.Role == NetworkRole.None) {
                DialogsManager.ShowDialog(m_componentPlayer.GuiWidget, new TextBoxDialog(title, initialName, 30, OnName));
            }
            else {
                WordInput.ShowName(m_componentPlayer.GuiWidget, title, initialName, SubsystemFurnitureBlockBehavior.MaxNetworkNameLength, OnName);
            }
        }

        internal void NewFurnitureSet(string name) {
            int count = SubsystemFurnitureBlockBehavior.FurnitureSets.Count;
            EditFurnitureSet(FurnitureSetRequestKind.Create, null, -1, 0, name, () => {
                FurnitureSet furnitureSet = SubsystemFurnitureBlockBehavior.NewFurnitureSet(name, null);
                ComponentFurnitureInventory.FurnitureSet = furnitureSet;
                Populate();
                m_furnitureSetList.ScrollToItem(furnitureSet);
            });
            if (m_isNetworkClient) {
                m_pending.CreateSent(count);
            }
        }

        public void DeleteFurnitureSet() {
            DeleteFurnitureSet(m_furnitureSetList.SelectedItem as FurnitureSet);
        }

        internal void DeleteFurnitureSet(FurnitureSet furnitureSet) {
            if (furnitureSet == null) {
                return;
            }
            EditFurnitureSet(FurnitureSetRequestKind.Delete, furnitureSet, -1, 0, null, () => {
                int index = SubsystemFurnitureBlockBehavior.FurnitureSets.IndexOf(furnitureSet);
                SubsystemFurnitureBlockBehavior.DeleteFurnitureSet(furnitureSet);
                SubsystemFurnitureBlockBehavior.GarbageCollectDesigns();
                ComponentFurnitureInventory.FurnitureSet = index > 0 ? SubsystemFurnitureBlockBehavior.FurnitureSets[index - 1] : null;
                Invalidate();
            });
        }

        public void RenameFurnitureSet() {
            if (m_furnitureSetList.SelectedItem is FurnitureSet furnitureSet) {
                ShowNameDialog(furnitureSet.Name, name => RenameFurnitureSet(furnitureSet, name));
            }
        }

        internal void RenameFurnitureSet(FurnitureSet furnitureSet, string name) {
            if (furnitureSet == null) {
                return;
            }
            EditFurnitureSet(FurnitureSetRequestKind.Rename, furnitureSet, -1, 0, name, () => {
                SubsystemFurnitureBlockBehavior.RenameFurnitureSet(furnitureSet, name);
                Invalidate();
            });
        }

        public void MoveFurnitureSet(int move) {
            MoveFurnitureSet(m_furnitureSetList.SelectedItem as FurnitureSet, move);
        }

        internal void MoveFurnitureSet(FurnitureSet furnitureSet, int move) {
            if (furnitureSet == null) {
                return;
            }
            int index = SubsystemFurnitureBlockBehavior.FurnitureSets.IndexOf(furnitureSet);
            EditFurnitureSet(FurnitureSetRequestKind.MoveSet, furnitureSet, -1, move, null, () => {
                SubsystemFurnitureBlockBehavior.MoveFurnitureSet(furnitureSet, move);
                Invalidate();
            });
            if (m_isNetworkClient && index >= 0) {
                m_pending.MoveSent(Math.Clamp(index + move, 0, SubsystemFurnitureBlockBehavior.FurnitureSets.Count - 1), furnitureSet.Name);
            }
        }

        public void DropDesign(FurnitureDesign design, FurnitureSet furnitureSet) {
            EditFurnitureSet(FurnitureSetRequestKind.SetDesignSet, furnitureSet, design.Index, 0, null, () => {
                SubsystemFurnitureBlockBehavior.AddToFurnitureSet(design, furnitureSet);
                Invalidate();
            });
        }

        public void ImportFurnitureSet(SubsystemTerrain subsystemTerrain) {
            if (m_isNetworkClient) {
                return;
            }
            FurniturePacksManager.UpdateFurniturePacksList();
            if (!FurniturePacksManager.FurniturePackNames.Any()) {
                DialogsManager.ShowDialog(
                    m_componentPlayer.GuiWidget,
                    new MessageDialog(LanguageControl.Get(fName, 18), LanguageControl.Get(fName, 19), LanguageControl.Ok, null, null)
                );
            }
            else {
                DialogsManager.ShowDialog(
                    m_componentPlayer.GuiWidget,
                    new ListSelectionDialog(
                        LanguageControl.Get(fName, 20),
                        FurniturePacksManager.FurniturePackNames,
                        64f,
                        s => FurniturePacksManager.GetDisplayName((string)s),
                        delegate(object s) {
                            try {
                                int num = 0;
                                int num2 = 0;
                                string text = (string)s;
                                List<List<FurnitureDesign>> list = FurnitureDesign.ListChains(
                                    FurniturePacksManager.LoadFurniturePack(subsystemTerrain, text)
                                );
                                List<FurnitureDesign> list2 = [];
                                SubsystemFurnitureBlockBehavior.GarbageCollectDesigns();
                                foreach (List<FurnitureDesign> item in list) {
                                    FurnitureDesign furnitureDesign = SubsystemFurnitureBlockBehavior.TryAddDesignChain(item[0], false);
                                    if (furnitureDesign == item[0]) {
                                        list2.Add(furnitureDesign);
                                    }
                                    else if (furnitureDesign == null) {
                                        num2++;
                                    }
                                    else {
                                        num++;
                                    }
                                }
                                if (list2.Count > 0) {
                                    FurnitureSet furnitureSet = SubsystemFurnitureBlockBehavior.NewFurnitureSet(
                                        FurniturePacksManager.GetDisplayName(text),
                                        text
                                    );
                                    foreach (FurnitureDesign item2 in list2) {
                                        SubsystemFurnitureBlockBehavior.AddToFurnitureSet(item2, furnitureSet);
                                    }
                                    ComponentFurnitureInventory.FurnitureSet = furnitureSet;
                                }
                                Invalidate();
                                string text2 = string.Format(LanguageControl.Get(fName, 1), list2.Count);
                                if (num > 0) {
                                    text2 += string.Format(LanguageControl.Get(fName, 2), num);
                                }
                                if (num2 > 0) {
                                    text2 += string.Format(LanguageControl.Get(fName, 3), num2, 65535);
                                }
                                DialogsManager.ShowDialog(
                                    m_componentPlayer.GuiWidget,
                                    new MessageDialog(LanguageControl.Get(fName, 4), text2.Trim(), LanguageControl.Ok, null, null)
                                );
                            }
                            catch (Exception ex) {
                                DialogsManager.ShowDialog(
                                    m_componentPlayer.GuiWidget,
                                    new MessageDialog(LanguageControl.Get(fName, 5), ex.Message, LanguageControl.Ok, null, null)
                                );
                            }
                        }
                    )
                );
            }
        }

        public void ExportFurnitureSet() {
            try {
                FurnitureDesign[] designs = SubsystemFurnitureBlockBehavior.GetFurnitureSetDesigns(ComponentFurnitureInventory.FurnitureSet)
                    .ToArray();
                string displayName = FurniturePacksManager.GetDisplayName(
                    FurniturePacksManager.CreateFurniturePack(ComponentFurnitureInventory.FurnitureSet.Name, designs)
                );
                DialogsManager.ShowDialog(
                    m_componentPlayer.GuiWidget,
#if ANDROID || BROWSER
                    new MessageDialog(
                        LanguageControl.Get(fName, 21),
                        string.Format(LanguageControl.Get(fName, 22), displayName),
                        LanguageControl.Get(fName, "29"),
                        LanguageControl.Get(fName, "30"),
                        button => {
                            if (button == MessageDialogButton.Button1) {
                                Task.Run(async () => {
                                    try {
                                        await Storage.ShareFile(FurniturePacksManager.GetFileName($"{displayName}.scfpack"));
                                    }
                                    catch (Exception e) {
                                        Dispatcher.Dispatch(() => DialogsManager.ShowDialog(
                                                null,
                                                new MessageDialog(LanguageControl.Error, e.Message, LanguageControl.Ok, null, null)
                                            )
                                        );
                                    }
                                });
                            }
                        }
                    )
#else
                    new MessageDialog(
                        LanguageControl.Get(fName, 21),
                        string.Format(LanguageControl.Get(fName, 22), displayName),
                        LanguageControl.Ok,
                        null,
                        null
                    )
#endif
                );
            }
            catch (Exception ex) {
                DialogsManager.ShowDialog(
                    m_componentPlayer.GuiWidget,
                    new MessageDialog(LanguageControl.Get(fName, 23), ex.Message, LanguageControl.Ok, null, null)
                );
            }
        }
    }
}
