using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using Engine;
using Engine.Input;

namespace Game;

internal sealed class WordInputRequest {
    public string Title;
    public string Description;
    public string Text;
    public int MaximumLength = 32;
    public bool UsesWordList;
    public bool AllowEmpty;
    public bool PasswordMode;
    public Func<string, string> Check;
}

internal static class WordInput {
    public static void Show(ContainerWidget parent, WordInputRequest request, Action<string> ok, Action cancel) =>
        DialogsManager.ShowDialog(parent, new WordInputDialog(request, ok, cancel));

    public static void ShowName(ContainerWidget parent, string title, string text, int length, Action<string> handler) {
        Show(parent, new WordInputRequest {
            Title = title, Text = text, MaximumLength = length, UsesWordList = WordList.IsInUse, AllowEmpty = true
        }, handler, () => handler(null));
    }

    public static WordInputModel CreateModel(bool useList, int maximumLength, Func<string, string> check) =>
        new(useList ? WordList.Words : null, maximumLength,
            useList ? text => WordList.CheckCombinations(text) ?? check?.Invoke(text) : check);
}

internal sealed class WordInputDialog : Dialog {
    private readonly WordInputRequest m_request;
    private readonly Action<string> m_ok;
    private readonly Action m_cancel;
    private readonly WordInputModel m_model;
    private readonly TextBoxWidget m_input;
    private readonly LabelWidget m_message;
    private readonly ContainerWidget m_panel;
    private readonly LinkWidget[] m_links;
    private readonly ButtonWidget m_okButton;
    private readonly ButtonWidget m_cancelButton;
    private IList<string> m_suggestions;
    private bool m_dismissed;
    private bool m_started;

    private bool CanAccept => m_model.IsValid || (m_request.AllowEmpty && m_model.Result.Length == 0 && m_model.Message == null);

    public WordInputDialog(WordInputRequest request, Action<string> ok, Action cancel) {
        m_request = request;
        m_ok = ok;
        m_cancel = cancel;
        LoadContents(this, ContentManager.Get<XElement>("Dialogs/WordInputDialog"));
        Children.Find<LabelWidget>("WordInputDialog.Title").Text = request.Title ?? "";
        m_input = Children.Find<TextBoxWidget>("WordInputDialog.TextBox");
        m_message = Children.Find<LabelWidget>("WordInputDialog.Message");
        m_panel = Children.Find<ContainerWidget>("WordInputDialog.Suggestions");
        int first = Children.Find<LinkWidget>("WordInputDialog.Suggestion0", false) == null ? 1 : 0;
        m_links = Enumerable.Range(first, 6).Select(i => Children.Find<LinkWidget>("WordInputDialog.Suggestion" + i)).ToArray();
        m_okButton = Children.Find<ButtonWidget>("WordInputDialog.OkButton");
        m_cancelButton = Children.Find<ButtonWidget>("WordInputDialog.CancelButton");
        m_model = WordInput.CreateModel(request.UsesWordList, request.MaximumLength, request.Check);
        m_input.CaptureTab = true;
        m_input.MaximumLength = request.MaximumLength;
        m_input.PasswordMode = request.PasswordMode;
        m_input.Text = request.Text ?? "";
        m_input.Caret = m_input.Text.Length;
        m_input.Title = request.Title;
        m_input.Description = request.Description;
        m_input.Enter += _ => Dismiss(true);
        m_input.Escape += _ => Dismiss(false);
        Refresh();
    }

    private void Refresh() {
        m_model.SetText(m_input.Text, m_input.Caret);
        Color[] colors = Enumerable.Repeat(m_input.Color, m_input.Text.Length).ToArray();
        foreach (TokenSpan token in m_model.Tokens)
            if (!token.Valid)
                Array.Fill(colors, new Color(0xFF6E6E6Eu), token.Start, token.Length);
        m_input.CharacterColors = colors;
        m_message.Text = m_model.Message ?? m_request.Description ?? "";
        m_suggestions = m_model.GetSuggestions(m_model.Cursor, m_links.Length);
        float width = 0;
        for (int i = 0; i < m_suggestions.Count; i++) {
            LinkWidget link = m_links[i];
            string suggestion = m_suggestions[i];
            float textWidth = link.VectorFont != null
                ? link.VectorFont.MeasureString(suggestion, link.VectorFont.DefaultSize * link.FontScale, false, false).X
                : link.Font.MeasureText(suggestion, new Vector2(link.FontScale), Vector2.Zero).X;
            width += textWidth + link.MarginLeft + link.MarginRight;
            if (width > 740f) {
                m_suggestions = m_suggestions.Take(i).ToList();
                break;
            }
        }
        m_panel.IsVisible = m_suggestions.Count > 0;
        for (int i = 0; i < m_links.Length; i++) {
            m_links[i].IsVisible = i < m_suggestions.Count;
            if (m_links[i].IsVisible)
                m_links[i].Text = m_suggestions[i];
        }
        m_okButton.IsEnabled = CanAccept;
    }

    public override void Update() {
        if (m_dismissed)
            return;
        ReadOnlyList<Dialog> dialogs = DialogsManager.Dialogs;
        if (dialogs.Count == 0 || dialogs[dialogs.Count - 1] != this)
            return;
        // 等弹窗加入控件树后再启动输入，避免覆盖其他弹窗的焦点。
        if (!m_started) {
            m_started = true;
#if ANDROID || BROWSER
            Keyboard.ShowKeyboard(m_request.Title ?? "", m_request.Description ?? "", m_input.Text, m_request.PasswordMode,
                text => {
                    if (m_dismissed)
                        return;
                    m_input.Text = text;
                    m_input.Caret = m_input.Text.Length;
                    Refresh();
                }, () => Dismiss(false));
#else
            m_input.HasFocus = true;
            TextBoxWidget.ShowInputMethod();
#endif
        }
#if !ANDROID && !BROWSER
        if (!m_input.HasFocus && TextBoxWidget.FocusedTextBox == null) {
            m_input.HasFocus = true;
            TextBoxWidget.ShowInputMethod();
        }
#endif
        for (int i = 0; i < m_suggestions.Count; i++) {
            if (m_links[i].IsClicked || (i == 0 && Input.LastKey == Key.Tab)) {
                Input.Clear();
                Replacement replacement = m_model.ApplySuggestion(m_model.Cursor, m_suggestions[i]);
                m_input.Text = replacement.Text;
                m_input.Caret = replacement.Cursor;
                break;
            }
        }
        if (m_input.Text != m_model.Text || m_input.Caret != m_model.Cursor)
            Refresh();
        if (Input.Cancel || m_cancelButton.IsClicked)
            Dismiss(false);
        else if (m_okButton.IsClicked || Input.Ok)
            Dismiss(true);
    }

    private void Dismiss(bool accepted) {
        if (m_dismissed)
            return;
        if (accepted && m_input.Text != m_model.Text)
            Refresh();
        if (accepted && !CanAccept)
            return;
        m_dismissed = true;
        if (m_input.HasFocus) {
            TextBoxWidget.CloseInputMethod();
            m_input.HasFocus = false;
        }
        DialogsManager.HideDialog(this);
        if (accepted)
            m_ok?.Invoke(m_model.Result);
        else
            m_cancel?.Invoke();
    }
}
