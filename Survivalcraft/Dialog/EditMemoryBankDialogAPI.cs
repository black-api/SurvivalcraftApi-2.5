using System.Text;
using System.Xml.Linq;
using Engine;

namespace Game {
    public class EditMemoryBankDialogAPI : Dialog {
        public MemoryBankData memory;
        public DynamicArray<byte> Data = [];
        public StackPanelWidget MainView;
        public Action onCancel;
        public int clickpos;
        public bool isSetPos; //是否为设定位置模式
        public int setPosN; //第几位数
        public int lastvalue;
        public bool isclick = true;
        public List<ClickTextWidget> list = new(256);
        public const string fName = "EditMemoryBankDialogAPI";

        public byte LastOutput { get; set; }

        public EditMemoryBankDialogAPI(MemoryBankData memoryBankData, Action onCancel) {
            //Keyboard.CharacterEntered += ChangeNumber;
            memory = memoryBankData;
            Data.Clear();
            Data.AddRange(memory.Data);
            Size = new Vector2(600f, 500f);
            HorizontalAlignment = WidgetAlignment.Center;
            VerticalAlignment = WidgetAlignment.Center;
            Children.Add(new BevelledRectangleWidget { Style = ContentManager.Get<XElement>("Styles/DialogArea") });
            StackPanelWidget stackPanelWidget = new() {
                Direction = LayoutDirection.Horizontal,
                HorizontalAlignment = WidgetAlignment.Near,
                VerticalAlignment = WidgetAlignment.Near,
                Margin = new Vector2(10f, 10f),
                Children = { initData(), InitButton() }
            };
            MainView = new StackPanelWidget {
                Direction = LayoutDirection.Vertical,
                Children = {
                    new LabelWidget {
                        Text = LanguageControl.GetContentWidgets(fName, 0), HorizontalAlignment = WidgetAlignment.Center, Margin = new Vector2(0, 10)
                    },
                    stackPanelWidget
                }
            };
            Children.Add(MainView);
            this.onCancel = onCancel;
            lastvalue = memory.Read(0);
        }

        public byte Read(int address) => address >= 0 && address < Data.Count ? Data.Array[address] : (byte)0;

        public void Write(int address, byte data) {
            if (address >= 0
                && address < Data.Count) {
                Data.Array[address] = data;
            }
            else if (address >= 0
                && address < 256
                && data != 0) {
                Data.Count = Math.Max(Data.Count, address + 1);
                Data.Array[address] = data;
            }
        }

        public void LoadString(string data) {
            string[] array = data.Split(';', StringSplitOptions.RemoveEmptyEntries);
            if (array.Length >= 1) {
                string text = array[0];
                text = text.TrimEnd('0');
                Data.Clear();
                for (int i = 0; i < Math.Min(text.Length, 256); i++) {
                    int num = MemoryBankData.m_hexChars.IndexOf(char.ToUpperInvariant(text[i]));
                    if (num < 0) {
                        num = 0;
                    }
                    Data.Add((byte)num);
                }
            }
            if (array.Length >= 2) {
                string text2 = array[1];
                int num2 = MemoryBankData.m_hexChars.IndexOf(char.ToUpperInvariant(text2[0]));
                if (num2 < 0) {
                    num2 = 0;
                }
                LastOutput = (byte)num2;
            }
        }

        public string SaveString() => SaveString(true);

        public string SaveString(bool saveLastOutput) {
            StringBuilder stringBuilder = new();
            int num = Data.Count;
            for (int j = 0; j < num; j++) {
                int index = Math.Clamp((int)Data.Array[j], 0, 15);
                stringBuilder.Append(MemoryBankData.m_hexChars[index]);
            }
            if (saveLastOutput) {
                stringBuilder.Append(';');
                stringBuilder.Append(MemoryBankData.m_hexChars[Math.Clamp((int)LastOutput, 0, 15)]);
            }
            return stringBuilder.ToString();
        }

        public Widget initData() {
            StackPanelWidget grid = new() {
                Direction = LayoutDirection.Vertical,
                VerticalAlignment = WidgetAlignment.Center,
                HorizontalAlignment = WidgetAlignment.Far,
                Margin = new Vector2(10, 0)
            };
            for (int y = 0; y < 17; y++) {
                StackPanelWidget row = new() { Direction = LayoutDirection.Horizontal };
                for (int x = 0; x < 17; x++) {
                    int addr = (y - 1) * 16 + (x - 1);
                    if (x > 0
                        && y > 0) {
                        ClickTextWidget clickTextWidget = new(
                            new Vector2(22),
                            $"{MemoryBankData.m_hexChars[Read(addr)]}",
                            delegate {
                                AudioManager.PlaySound("Audio/UI/ButtonClick", 1f, 0f, 0f);
                                clickpos = addr;
                                isclick = true;
                            }
                        );
                        list.Add(clickTextWidget);
                        row.Children.Add(clickTextWidget);
                    }
                    else {
                        int hexCharIndex;
                        if (y == 0
                            && x > 0) {
                            hexCharIndex = x - 1;
                        }
                        else if (x == 0
                            && y > 0) {
                            hexCharIndex = y - 1;
                        }
                        else {
                            ClickTextWidget click = new(new Vector2(22), "", null);
                            row.Children.Add(click);
                            continue;
                        }
                        ClickTextWidget clickTextWidget = new(new Vector2(22), MemoryBankData.m_hexChars[hexCharIndex].ToString(), delegate { });
                        clickTextWidget.labelWidget.Color = Color.DarkGray;
                        row.Children.Add(clickTextWidget);
                    }
                }
                grid.Children.Add(row);
            }
            return grid;
        }

        public Widget makeFuncButton(string txt, Action func) {
            ClickTextWidget clickText = new(new Vector2(40), txt, func, true) { BorderColor = Color.White, Margin = new Vector2(2) };
            clickText.labelWidget.FontScale = txt.Length > 1 ? 0.7f : 1f;
            clickText.labelWidget.Color = Color.White;
            return clickText;
        }

        // ReSharper disable UnusedMember.Local
        void ChangeNumber(char pp)
            // ReSharper restore UnusedMember.Local
        {
            AudioManager.PlaySound("Audio/UI/ButtonClick", 1f, 0f, 0f);
            Write(clickpos, (byte)pp); //写入数据
            lastvalue = pp;
            clickpos += 1; //自动加1
            if (clickpos > 255) {
                clickpos = 0;
            }
            isclick = true;
        }

        StackPanelWidget InitButton() {
            StackPanelWidget grid = new() {
                Direction = LayoutDirection.Vertical,
                VerticalAlignment = WidgetAlignment.Center,
                HorizontalAlignment = WidgetAlignment.Far,
                Margin = new Vector2(10, 10)
            };
            for (int y = 0; y < 6; y++) {
                StackPanelWidget row = new() { Direction = LayoutDirection.Horizontal };
                for (int x = 0; x < 3; x++) {
                    int index = y * 3 + x;
                    if (index < 15) {
                        int indexAddOne = index + 1;
                        row.Children.Add(
                            makeFuncButton(
                                $"{MemoryBankData.m_hexChars[indexAddOne]}",
                                delegate {
                                    AudioManager.PlaySound("Audio/UI/ButtonClick", 1f, 0f, 0f);
                                    if (!isSetPos) {
                                        Write(clickpos, (byte)indexAddOne); //写入数据
                                        lastvalue = indexAddOne;
                                        clickpos += 1; //自动加1
                                        if (clickpos > 255) {
                                            clickpos = 0;
                                        }
                                        isclick = true;
                                    }
                                    else { //处于设定位置模式
                                        if (setPosN == 0) {
                                            clickpos = 16 * indexAddOne;
                                        }
                                        else if (setPosN == 1) {
                                            clickpos += indexAddOne;
                                        }
                                        setPosN += 1;
                                        if (setPosN == 2) {
                                            if (clickpos > 0xff) {
                                                clickpos = 0;
                                            }
                                            setPosN = 0;
                                            isclick = true;
                                            isSetPos = false;
                                        }
                                    }
                                }
                            )
                        );
                    }
                    else if (index == 15) {
                        row.Children.Add(
                            makeFuncButton(
                                $"{MemoryBankData.m_hexChars[0]}",
                                delegate {
                                    AudioManager.PlaySound("Audio/UI/ButtonClick", 1f, 0f, 0f);
                                    if (!isSetPos) {
                                        Write(clickpos, 0); //写入数据
                                        lastvalue = 0;
                                        clickpos += 1; //自动加1
                                        if (clickpos >= 255) {
                                            clickpos = 0;
                                        }
                                        isclick = true;
                                    }
                                    else { //处于设定位置模式
                                        if (setPosN == 0) {
                                            clickpos = 0;
                                        }
                                        else if (setPosN == 1) {
                                            clickpos += 0;
                                        }
                                        setPosN += 1;
                                        if (setPosN == 2) {
                                            if (clickpos > 0xff) {
                                                clickpos = 0;
                                            }
                                            setPosN = 0;
                                            isclick = true;
                                            isSetPos = false;
                                        }
                                    }
                                }
                            )
                        );
                    }
                    else if (index == 16) {
                        row.Children.Add(
                            makeFuncButton(
                                LanguageControl.GetContentWidgets(fName, 1),
                                delegate {
                                    AudioManager.PlaySound("Audio/UI/ButtonClick", 1f, 0f, 0f);
                                    for (int ai = 0; ai < Data.Count; ai++) {
                                        Write(ai, 0);
                                    }
                                    isclick = true;
                                }
                            )
                        );
                    }
                    else if (index == 17) {
                        row.Children.Add(
                            makeFuncButton(
                                LanguageControl.GetContentWidgets(fName, 2),
                                delegate {
                                    AudioManager.PlaySound("Audio/UI/ButtonClick", 1f, 0f, 0f);
                                    DynamicArray<byte> tmp = new();
                                    tmp.AddRange(Data);
                                    tmp.Count = 256;
                                    for (int c = 0; c < 16; c++) {
                                        for (int d = 0; d < 16; d++) {
                                            Write(c + d * 16, tmp[c * 16 + d]);
                                        }
                                    }
                                    clickpos = 0;
                                    isclick = true;
                                }
                            )
                        );
                    }
                }
                grid.Children.Add(row);
            }
            grid.Children.Add(
                new LabelWidget {
                    FontScale = 0.8f,
                    Text = LanguageControl.GetContentWidgets(fName, 3),
                    HorizontalAlignment = WidgetAlignment.Center,
                    Margin = new Vector2(0f, 10f),
                    Color = Color.DarkGray
                }
            );
            grid.Children.Add(
                makeTextBox(
                    delegate(TextBoxWidget textBoxWidget) {
                        LoadString(textBoxWidget.Text);
                        isclick = true;
                    },
                    memory.SaveString(false)
                )
            );
            grid.Children.Add(
                MakeButton(
                    LanguageControl.GetContentWidgets(fName, 4),
                    delegate {
                        for (int i = 0; i < Data.Count; i++) {
                            memory.Write(i, Data[i]);
                        }
                        onCancel?.Invoke();
                        AudioManager.PlaySound("Audio/UI/ButtonClick", 1f, 0f, 0f);
                        DialogsManager.HideDialog(this);
                    }
                )
            );
            grid.Children.Add(
                MakeButton(
                    LanguageControl.GetContentWidgets(fName, 5),
                    delegate {
                        AudioManager.PlaySound("Audio/UI/ButtonClick", 1f, 0f, 0f);
                        DialogsManager.HideDialog(this);
                        isclick = true;
                    }
                )
            );
            return grid;
        }

        public Widget makeTextBox(Action<TextBoxWidget> ac, string text = "") {
            CanvasWidget canvasWidget = new() { HorizontalAlignment = WidgetAlignment.Center, Size = new Vector2(128, 30) };
            BevelledRectangleWidget rectangleWidget = new() { Style = ContentManager.Get<XElement>("Styles/TextBoxArea") };
            StackPanelWidget stack = new() { Direction = LayoutDirection.Vertical };
            TextBoxWidget textBox = new() {
                VerticalAlignment = WidgetAlignment.Center,
                Color = new Color(255, 255, 255),
                Margin = new Vector2(4f, 0f),
                Size = new Vector2(120, 30),
                MaximumLength = 256
            };
            textBox.FontScale = 0.7f;
            textBox.Text = text;
            textBox.TextChanged += ac;
            stack.Children.Add(textBox);
            canvasWidget.Children.Add(rectangleWidget);
            canvasWidget.Children.Add(stack);
            return canvasWidget;
        }

        static Widget MakeButton(string txt, Action tas) {
            ClickTextWidget clickTextWidget = new(new Vector2(120, 30), txt, tas) { BorderColor = Color.White, Margin = new Vector2(0, 3) };
            clickTextWidget.labelWidget.FontScale = 0.7f;
            clickTextWidget.labelWidget.Color = Color.Green;
            return clickTextWidget;
        }

        public override void Update() {
            if (Input.Back
                || Input.Cancel) {
                DialogsManager.HideDialog(this);
            }
            if (isSetPos) {
                list[clickpos].BorderColor = Color.Red; //设定选择颜色
                return;
            }
            if (!isclick) {
                return;
            }
            for (int i = 0; i < list.Count; i++) {
                if (i == clickpos) {
                    list[i].BorderColor = Color.Yellow; //设定选择颜色
                }
                else {
                    list[i].BorderColor = Color.Transparent; //设定选择颜色
                }
                list[i].labelWidget.Text = $"{MemoryBankData.m_hexChars[Read(i)]}";
            }
            isclick = false;
        }
    }
}