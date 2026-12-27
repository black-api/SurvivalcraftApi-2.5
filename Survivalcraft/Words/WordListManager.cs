using System;

namespace Game;

internal static class WordListManager {
    public static bool IsInUse => WordList.IsInUse;
    public static void Initialize() => RemoteWordChanges.Initialize();
    public static void Update() => RemoteWordChanges.Update();
    public static bool IsTextAllowed(string text) => WordList.IsAllowed(text);
    public static string CleanLine(string line) => WordList.Clean(line);
    public static string CleanName(string name, string fallback) => WordList.CleanName(name, fallback);
    public static string GetShownName(string name, string fallback) => WordList.GetShownName(name, fallback);
    public static string GetShownWorldName(string world, string host) => WordList.GetShownWorldName(world, host);
    public static string GetShownHostName(string host) => WordList.GetShownHostName(host);
    public static bool IsPlayerNameAllowed(string name) => NameFilter.IsAllowed(name);
    public static bool VerifyNewPlayerName(string name) => NameFilter.VerifyNewName(name);
    public static string CheckPlayerName(string name) => NameFilter.CheckPlayerName(name);
    public static string GetSubstitutePlayerName(int index) => NameFilter.GetSubstituteName(index);
    public static string GetShownPlayerName(string name, int index) => NameFilter.GetShownName(name, index);
    public static string GetShownPlayerName(PlayerData player) => NameFilter.GetShownName(player);
    public static void ShowWordInput(ContainerWidget parent, WordInputRequest request, Action<string> ok, Action cancel) =>
        WordInput.Show(parent, request, ok, cancel);
    public static void ShowNameInput(ContainerWidget parent, string title, string text, int maxLength, Action<string> handler) =>
        WordInput.ShowName(parent, title, text, maxLength, handler);
}
