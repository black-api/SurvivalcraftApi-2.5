using System.Xml.Linq;
using Engine;

namespace Game {
    public class EditSignDialog : Dialog {
        public SubsystemSignBlockBehavior m_subsystemSignBlockBehavior;

        public Point3 m_signPoint;

        private readonly int m_signValue;

        private readonly ComponentPlayer m_componentPlayer;

        public Action<BlockEdit> SubmitEdit;

        public ContainerWidget m_linesPage;

        public ContainerWidget m_urlPage;

        public TextBoxWidget m_textBox1;

        public TextBoxWidget m_textBox2;

        public TextBoxWidget m_textBox3;

        public TextBoxWidget m_textBox4;

        public ButtonWidget m_colorButton1;

        public ButtonWidget m_colorButton2;

        public ButtonWidget m_colorButton3;

        public ButtonWidget m_colorButton4;

        public TextBoxWidget m_urlTextBox;

        public ButtonWidget m_urlTestButton;

        public ButtonWidget m_okButton;

        public ButtonWidget m_cancelButton;

        public ButtonWidget m_urlButton;

        public ButtonWidget m_linesButton;

        public SubsystemSignBlockBehavior.TextData m_editingTextData;

        public static readonly Color[] SignColors = [
            new(0, 0, 0),
            new(140, 0, 0),
            new(0, 112, 0),
            new(0, 0, 96),
            new(160, 0, 128),
            new(0, 112, 112),
            new(160, 112, 0),
            new(180, 180, 180)
        ];

        public Color[] m_colors = (Color[])SignColors.Clone();

        public EditSignDialog(SubsystemSignBlockBehavior subsystemSignBlockBehavior, Point3 signPoint)
            : this(subsystemSignBlockBehavior, signPoint, null) { }

        public EditSignDialog(SubsystemSignBlockBehavior subsystemSignBlockBehavior, Point3 signPoint, ComponentPlayer componentPlayer) {
            XElement node = ContentManager.Get<XElement>("Dialogs/EditSignDialog");
            LoadContents(this, node);
            m_linesPage = Children.Find<ContainerWidget>("EditSignDialog.LinesPage");
            m_urlPage = Children.Find<ContainerWidget>("EditSignDialog.UrlPage");
            m_textBox1 = Children.Find<TextBoxWidget>("EditSignDialog.TextBox1");
            m_textBox2 = Children.Find<TextBoxWidget>("EditSignDialog.TextBox2");
            m_textBox3 = Children.Find<TextBoxWidget>("EditSignDialog.TextBox3");
            m_textBox4 = Children.Find<TextBoxWidget>("EditSignDialog.TextBox4");
            m_textBox1.UsesWordList = m_textBox2.UsesWordList = m_textBox3.UsesWordList = m_textBox4.UsesWordList = WordList.IsInUse;
            m_colorButton1 = Children.Find<ButtonWidget>("EditSignDialog.ColorButton1");
            m_colorButton2 = Children.Find<ButtonWidget>("EditSignDialog.ColorButton2");
            m_colorButton3 = Children.Find<ButtonWidget>("EditSignDialog.ColorButton3");
            m_colorButton4 = Children.Find<ButtonWidget>("EditSignDialog.ColorButton4");
            m_urlTextBox = Children.Find<TextBoxWidget>("EditSignDialog.UrlTextBox");
            m_urlTestButton = Children.Find<ButtonWidget>("EditSignDialog.UrlTestButton");
            m_okButton = Children.Find<ButtonWidget>("EditSignDialog.OkButton");
            m_cancelButton = Children.Find<ButtonWidget>("EditSignDialog.CancelButton");
            m_urlButton = Children.Find<ButtonWidget>("EditSignDialog.UrlButton");
            m_linesButton = Children.Find<ButtonWidget>("EditSignDialog.LinesButton");
            m_subsystemSignBlockBehavior = subsystemSignBlockBehavior;
            m_signPoint = signPoint;
            m_componentPlayer = componentPlayer;
            if (componentPlayer != null) {
                SubsystemTerrain terrain = componentPlayer.Project.FindSubsystem<SubsystemTerrain>(true);
                m_signValue = terrain.Terrain.GetCellValue(signPoint.X, signPoint.Y, signPoint.Z);
            }
            SignData signData = m_subsystemSignBlockBehavior.GetSignData(m_signPoint);
            m_editingTextData = m_subsystemSignBlockBehavior.m_textsByPoint.GetValueOrDefault(m_signPoint, null);
            if (signData != null) {
                m_textBox1.Text = signData.Lines[0];
                m_textBox2.Text = signData.Lines[1];
                m_textBox3.Text = signData.Lines[2];
                m_textBox4.Text = signData.Lines[3];
                m_colorButton1.Color = signData.Colors[0];
                m_colorButton2.Color = signData.Colors[1];
                m_colorButton3.Color = signData.Colors[2];
                m_colorButton4.Color = signData.Colors[3];
                m_urlTextBox.Text = signData.Url;
            }
            else {
                m_textBox1.Text = string.Empty;
                m_textBox2.Text = string.Empty;
                m_textBox3.Text = string.Empty;
                m_textBox4.Text = string.Empty;
                m_colorButton1.Color = Color.Black;
                m_colorButton2.Color = Color.Black;
                m_colorButton3.Color = Color.Black;
                m_colorButton4.Color = Color.Black;
                m_urlTextBox.Text = string.Empty;
            }
            m_linesPage.IsVisible = true;
            m_urlPage.IsVisible = false;
            UpdateControls();
        }

        public override void Update() {
            if (!MovingBlock.IsNullOrStopped(m_editingTextData?.MovingBlock)) {
                Dismiss();
                return;
            }
            UpdateControls();
            if (m_okButton.IsClicked) {
                string[] lines = [m_textBox1.Text, m_textBox2.Text, m_textBox3.Text, m_textBox4.Text];
                Color[] colors = [m_colorButton1.Color, m_colorButton2.Color, m_colorButton3.Color, m_colorButton4.Color];
                if (WordList.IsInUse && !SubsystemSignBlockBehavior.IsSignTextAllowed(SignCellData.Sanitize(lines, colors, m_urlTextBox.Text).Lines)) {
                    DialogsManager.ShowDialog(this, new MessageDialog(
                        NetworkUi.Text("NetworkUi.Sign.RejectedTitle", "Choose other words"),
                        NetworkUi.Text("NetworkUi.Sign.RejectedText", "Other players cannot be shown this text."),
                        LanguageControl.Ok, null, null
                    ));
                    return;
                }
                BlockEdit edit = new() { Kind = BlockEditKind.Sign, Lines = lines, Colors = colors, Url = m_urlTextBox.Text };
                if (SubmitEdit != null) {
                    SubmitEdit(edit);
                }
                else if (m_componentPlayer != null) {
                    m_componentPlayer.ActionRequests.EditBlock(
                        m_subsystemSignBlockBehavior, m_signPoint.X, m_signPoint.Y, m_signPoint.Z, m_signValue, edit
                    );
                }
                else if (NetworkManager.Role != NetworkRole.Client) {
                    // Legacy mod dialogs opened without a player can only write on the authority.
                    m_subsystemSignBlockBehavior.SetSignData(m_signPoint, lines, colors, m_urlTextBox.Text);
                }
                Dismiss();
                return;
            }
            if (m_urlButton.IsClicked) {
                m_urlPage.IsVisible = true;
                m_linesPage.IsVisible = false;
            }
            if (m_linesButton.IsClicked) {
                m_urlPage.IsVisible = false;
                m_linesPage.IsVisible = true;
            }
            if (m_urlTestButton.IsClicked && !WordList.IsInUse && WebBrowserManager.TryGetWebUrl(m_urlTextBox.Text, out string url)) {
                WebBrowserManager.LaunchBrowser(url);
            }
            if (m_colorButton1.IsClicked) {
                m_colorButton1.Color = m_colors[(m_colors.FirstIndex(m_colorButton1.Color) + 1) % m_colors.Length];
            }
            if (m_colorButton2.IsClicked) {
                m_colorButton2.Color = m_colors[(m_colors.FirstIndex(m_colorButton2.Color) + 1) % m_colors.Length];
            }
            if (m_colorButton3.IsClicked) {
                m_colorButton3.Color = m_colors[(m_colors.FirstIndex(m_colorButton3.Color) + 1) % m_colors.Length];
            }
            if (m_colorButton4.IsClicked) {
                m_colorButton4.Color = m_colors[(m_colors.FirstIndex(m_colorButton4.Color) + 1) % m_colors.Length];
            }
            if (Input.Cancel
                || m_cancelButton.IsClicked) {
                Dismiss();
            }
        }

        public virtual void UpdateControls() {
            if (WordList.IsInUse) {
                m_urlPage.IsVisible = false;
                m_linesPage.IsVisible = true;
            }
            bool flag = !WordList.IsInUse && !string.IsNullOrEmpty(m_urlTextBox.Text);
            m_urlButton.IsVisible = !WordList.IsInUse && m_linesPage.IsVisible;
            m_okButton.IsEnabled = NetworkManager.Role != NetworkRole.Client || m_componentPlayer != null || SubmitEdit != null;
            m_linesButton.IsVisible = !m_linesPage.IsVisible;
            m_colorButton1.IsEnabled = !flag;
            m_colorButton2.IsEnabled = !flag;
            m_colorButton3.IsEnabled = !flag;
            m_colorButton4.IsEnabled = !flag;
            m_urlTestButton.IsEnabled = flag && WebBrowserManager.TryGetWebUrl(m_urlTextBox.Text, out _);
        }

        public void Dismiss() {
            DialogsManager.HideDialog(this);
        }
    }
}