using System.Xml.Linq;
using Engine;

namespace Game {
    public class BuildFurnitureDialog : Dialog {
        public FurnitureDesign m_design;

        public FurnitureDesign m_sourceDesign;

        public int m_axis;
        public static string fName = "BuildFurnitureDialog";

        public Action<bool> m_handler;

        private readonly Action<bool, List<FurnitureOpData>> m_opsHandler;

        private readonly Action<string> m_renameSourceHandler;

        private readonly List<FurnitureOpData> m_ops;

        private bool CanRecord => m_ops == null || m_ops.Count < 1024;

        private bool NetworkLimits => m_ops != null || NetworkManager.Role != NetworkRole.None;

        public bool m_isValid;

        public LabelWidget m_nameLabel;

        public LabelWidget m_statusLabel;

        public FurnitureDesignWidget m_designWidget2d;

        public FurnitureDesignWidget m_designWidget3d;

        public ButtonWidget m_axisButton;

        public ButtonWidget m_leftButton;

        public ButtonWidget m_rightButton;

        public ButtonWidget m_upButton;

        public ButtonWidget m_downButton;

        public ButtonWidget m_mirrorButton;

        public ButtonWidget m_turnRightButton;

        public ButtonWidget m_increaseResolutionButton;

        public ButtonWidget m_decreaseResolutionButton;

        public LabelWidget m_resolutionLabel;

        public ButtonWidget m_nameButton;

        public ButtonWidget m_buildButton;

        public ButtonWidget m_cancelButton;

        public BuildFurnitureDialog(FurnitureDesign design, FurnitureDesign sourceDesign, Action<bool> handler)
            : this(design, sourceDesign, handler, null, null) { }

        public BuildFurnitureDialog(
            FurnitureDesign design,
            FurnitureDesign sourceDesign,
            Action<bool, List<FurnitureOpData>> opsHandler,
            Action<string> renameSourceHandler
        ) : this(design, sourceDesign, null, opsHandler, renameSourceHandler) { }

        private BuildFurnitureDialog(
            FurnitureDesign design,
            FurnitureDesign sourceDesign,
            Action<bool> handler,
            Action<bool, List<FurnitureOpData>> opsHandler,
            Action<string> renameSourceHandler
        ) {
            m_opsHandler = opsHandler;
            m_renameSourceHandler = renameSourceHandler;
            if (opsHandler != null) m_ops = [];
            XElement node = ContentManager.Get<XElement>("Dialogs/BuildFurnitureDialog");
            LoadContents(this, node);
            m_nameLabel = Children.Find<LabelWidget>("BuildFurnitureDialog.Name");
            m_statusLabel = Children.Find<LabelWidget>("BuildFurnitureDialog.Status");
            m_designWidget2d = Children.Find<FurnitureDesignWidget>("BuildFurnitureDialog.Design2d");
            m_designWidget3d = Children.Find<FurnitureDesignWidget>("BuildFurnitureDialog.Design3d");
            m_nameButton = Children.Find<ButtonWidget>("BuildFurnitureDialog.NameButton");
            m_axisButton = Children.Find<ButtonWidget>("BuildFurnitureDialog.AxisButton");
            m_leftButton = Children.Find<ButtonWidget>("BuildFurnitureDialog.LeftButton");
            m_rightButton = Children.Find<ButtonWidget>("BuildFurnitureDialog.RightButton");
            m_upButton = Children.Find<ButtonWidget>("BuildFurnitureDialog.UpButton");
            m_downButton = Children.Find<ButtonWidget>("BuildFurnitureDialog.DownButton");
            m_mirrorButton = Children.Find<ButtonWidget>("BuildFurnitureDialog.MirrorButton");
            m_turnRightButton = Children.Find<ButtonWidget>("BuildFurnitureDialog.TurnRightButton");
            m_increaseResolutionButton = Children.Find<ButtonWidget>("BuildFurnitureDialog.IncreaseResolutionButton");
            m_decreaseResolutionButton = Children.Find<ButtonWidget>("BuildFurnitureDialog.DecreaseResolutionButton");
            m_resolutionLabel = Children.Find<LabelWidget>("BuildFurnitureDialog.ResolutionLabel");
            m_cancelButton = Children.Find<ButtonWidget>("BuildFurnitureDialog.CancelButton");
            m_buildButton = Children.Find<ButtonWidget>("BuildFurnitureDialog.BuildButton");
            m_handler = handler;
            m_design = design;
            m_sourceDesign = sourceDesign;
            m_axis = 1;
            int triangles = FurnitureDesignEdits.CountTriangles(m_design);
            int maxTriangles = NetworkLimits ? SubsystemFurnitureBlockBehavior.MaxNetworkTriangles : FurnitureDesign.MaxTriangles;
            m_isValid = triangles <= maxTriangles;
            m_statusLabel.Text = string.Format(
                LanguageControl.Get(fName, 1),
                triangles,
                maxTriangles,
                m_isValid ? LanguageControl.Get(fName, 2) : LanguageControl.Get(fName, 3)
            );
            m_designWidget2d.Design = m_design;
            m_designWidget3d.Design = m_design;
        }

        public override void Update() {
            m_nameLabel.Text = m_design.GetShownName();
            m_designWidget2d.Mode = (FurnitureDesignWidget.ViewMode)m_axis;
            m_designWidget3d.Mode = FurnitureDesignWidget.ViewMode.Perspective;
            if (m_designWidget2d.Mode == FurnitureDesignWidget.ViewMode.Side) {
                m_axisButton.Text = LanguageControl.Get(fName, 4);
            }
            if (m_designWidget2d.Mode == FurnitureDesignWidget.ViewMode.Top) {
                m_axisButton.Text = LanguageControl.Get(fName, 5);
            }
            if (m_designWidget2d.Mode == FurnitureDesignWidget.ViewMode.Front) {
                m_axisButton.Text = LanguageControl.Get(fName, 6);
            }
            m_leftButton.IsEnabled = IsShiftPossible(DirectionAxisToDelta(0, m_axis));
            m_rightButton.IsEnabled = IsShiftPossible(DirectionAxisToDelta(1, m_axis));
            m_upButton.IsEnabled = IsShiftPossible(DirectionAxisToDelta(2, m_axis));
            m_downButton.IsEnabled = IsShiftPossible(DirectionAxisToDelta(3, m_axis));
            m_decreaseResolutionButton.IsEnabled = IsDecreaseResolutionPossible();
            m_increaseResolutionButton.IsEnabled = IsIncreaseResolutionPossible();
            m_resolutionLabel.Text = $"{m_design.Resolution}";
            m_buildButton.IsEnabled = m_isValid;
            if (m_ops != null) {
                m_nameButton.IsEnabled = m_mirrorButton.IsEnabled = m_turnRightButton.IsEnabled = CanRecord;
            }
            if (m_nameButton.IsClicked && CanRecord) {
                if (m_sourceDesign == null) {
                    ShowRename(false);
                }
                else {
                    DialogsManager.ShowDialog(
                        ParentWidget,
                        new ListSelectionDialog(
                            LanguageControl.Get(fName, 11),
                            new[] { true, false },
                            64f,
                            item => LanguageControl.Get(fName, (bool)item ? 7 : 8),
                            item => ShowRename((bool)item)
                        )
                    );
                }
            }
            if (m_axisButton.IsClicked) {
                m_axis = (m_axis + 1) % 3;
            }
            if (m_leftButton.IsClicked) {
                Shift(DirectionAxisToDelta(0, m_axis));
            }
            if (m_rightButton.IsClicked) {
                Shift(DirectionAxisToDelta(1, m_axis));
            }
            if (m_upButton.IsClicked) {
                Shift(DirectionAxisToDelta(2, m_axis));
            }
            if (m_downButton.IsClicked) {
                Shift(DirectionAxisToDelta(3, m_axis));
            }
            if (m_mirrorButton.IsClicked && CanRecord) {
                m_design.Mirror(m_axis);
                m_ops?.Add(new FurnitureOpData { Op = FurnitureOp.Mirror, Axis = m_axis });
            }
            if (m_turnRightButton.IsClicked && CanRecord) {
                m_design.Rotate(m_axis, 1);
                m_ops?.Add(new FurnitureOpData { Op = FurnitureOp.Rotate, Axis = m_axis });
            }
            if (m_decreaseResolutionButton.IsClicked) {
                DecreaseResolution();
            }
            if (m_increaseResolutionButton.IsClicked) {
                IncreaseResolution();
            }
            if (m_buildButton.IsClicked && m_isValid) {
                Dismiss(true);
            }
            else if (Input.Back
                || m_cancelButton.IsClicked) {
                Dismiss(false);
            }
        }

        private void ShowRename(bool original) {
            ContainerWidget parent = ParentWidget;
            FurnitureDesign target = original ? m_sourceDesign : m_design;
            WordInput.ShowName(
                parent,
                LanguageControl.Get(fName, original ? 10 : 11),
                target.Name,
                SubsystemFurnitureBlockBehavior.MaxNetworkNameLength,
                name => {
                    if (name == null || !CanRecord) return;
                    try {
                        if (original && m_renameSourceHandler != null) {
                            // A build session accepts one request. An earlier cancel would consume the session.
                            m_renameSourceHandler(new FurnitureDesign(null) { Name = name }.Name);
                            DialogsManager.HideDialog(this);
                        }
                        else {
                            target.Name = name;
                            if (original) {
                                Dismiss(false);
                            }
                            else {
                                m_ops?.Add(new FurnitureOpData { Op = FurnitureOp.SetName, Text = target.Name });
                            }
                        }
                    }
                    catch (Exception ex) {
                        DialogsManager.ShowDialog(parent, new MessageDialog(LanguageControl.Error, ex.Message, LanguageControl.Ok, null, null));
                    }
                }
            );
        }

        public bool IsShiftPossible(Point3 delta) => CanRecord && FurnitureDesignEdits.IsShiftPossible(m_design, delta);

        public void Shift(Point3 delta) {
            if (IsShiftPossible(delta)) {
                m_design.Shift(delta);
                m_ops?.Add(new FurnitureOpData { Op = FurnitureOp.Shift, Delta = delta });
            }
        }

        public bool IsDecreaseResolutionPossible() => CanRecord && FurnitureDesignEdits.IsDecreaseResolutionPossible(m_design);

        public void DecreaseResolution() {
            if (IsDecreaseResolutionPossible()) {
                FurnitureDesignEdits.DecreaseResolution(m_design);
                m_ops?.Add(new FurnitureOpData { Op = FurnitureOp.Resize, Value = m_design.Resolution });
            }
        }

        public bool IsIncreaseResolutionPossible() =>
            CanRecord && m_design.Resolution < (NetworkLimits ? SubsystemFurnitureBlockBehavior.MaxNetworkResolution : FurnitureDesign.MaxResolution);

        public void IncreaseResolution() {
            if (IsIncreaseResolutionPossible()) {
                m_design.Resize(m_design.Resolution + 1);
                m_ops?.Add(new FurnitureOpData { Op = FurnitureOp.Resize, Value = m_design.Resolution });
            }
        }

        public static Point3 DirectionAxisToDelta(int direction, int axis) {
            if (direction == 0) {
                switch (axis) {
                    case 0: return new Point3(0, 0, 1);
                    case 1: return new Point3(1, 0, 0);
                    case 2: return new Point3(1, 0, 0);
                }
            }
            if (direction == 1) {
                switch (axis) {
                    case 0: return new Point3(0, 0, -1);
                    case 1: return new Point3(-1, 0, 0);
                    case 2: return new Point3(-1, 0, 0);
                }
            }
            if (direction == 2) {
                switch (axis) {
                    case 0: return new Point3(0, 1, 0);
                    case 1: return new Point3(0, 0, 1);
                    case 2: return new Point3(0, 1, 0);
                }
            }
            if (direction == 3) {
                switch (axis) {
                    case 0: return new Point3(0, -1, 0);
                    case 1: return new Point3(0, 0, -1);
                    case 2: return new Point3(0, -1, 0);
                }
            }
            return Point3.Zero;
        }

        public void Dismiss(bool result) {
            DialogsManager.HideDialog(this);
            if (m_opsHandler != null) {
                m_opsHandler(result, m_ops);
            }
            else {
                m_handler?.Invoke(result);
            }
        }
    }
}