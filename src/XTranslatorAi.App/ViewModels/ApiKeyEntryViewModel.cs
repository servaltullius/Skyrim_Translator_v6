using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using XTranslatorAi.App.Services;
using XTranslatorAi.Core.Diagnostics;
using XTranslatorAi.Core.Translation;

namespace XTranslatorAi.App.ViewModels;

/// <summary>
/// The one place a Gemini key is asked for, checked and kept (the panel under the toolbar). A missing key was only a
/// line in the status bar, said in five places, none of which told where a key comes from or where it goes; a key typed
/// without pressing "저장" was gone on the next start, and a mistyped one failed only after a run had begun.
/// </summary>
public sealed partial class ApiKeyEntryViewModel : ObservableObject
{
    /// <summary>Google AI Studio's API key page: a key is made there after signing in.</summary>
    public const string KeyPageUrl = "https://aistudio.google.com/apikey";

    private static readonly TimeSpan DefaultCheckTimeout = TimeSpan.FromSeconds(30);

    /// <param name="Check">Asks Google with the key (its model list): throws when the key is refused.</param>
    /// <param name="Keep">Saves the key and makes it the current one; the models are those the check returned, if any.</param>
    internal sealed record Ports(
        Func<string, CancellationToken, Task<IReadOnlyList<GeminiModel>>> Check,
        Action<string, IReadOnlyList<GeminiModel>?> Keep,
        Func<string, bool> OpenWebPage,
        TimeSpan? CheckTimeout = null);

    /// <summary>What the user was about to do when the key was missing; it goes on once the key is kept.</summary>
    internal sealed record NextStep(string ConfirmText, ICommand Command);

    private readonly Ports _ports;
    private NextStep? _next;
    private CancellationTokenSource? _check;

    internal ApiKeyEntryViewModel(Ports ports) => _ports = ports;

    [ObservableProperty] private bool _isOpen;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveUncheckedCommand))]
    private string _key = "";

    /// <summary>Why a key is asked for.</summary>
    [ObservableProperty] private string _reason = "";

    /// <summary>What was wrong with the key just tried; empty when nothing was.</summary>
    [ObservableProperty] private string _problem = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConfirmText))]
    [NotifyPropertyChangedFor(nameof(CanType))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    [NotifyCanExecuteChangedFor(nameof(SaveUncheckedCommand))]
    private bool _isChecking;

    /// <summary>The check could not be made (no connection, Google's side failing), so the key may be kept as it is.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveUncheckedCommand))]
    private bool _canSaveUnchecked;

    public bool CanType => !IsChecking;

    public string ConfirmText => IsChecking ? "확인하는 중..." : _next?.ConfirmText ?? "확인하고 저장";

    /// <summary>A key is asked for, also when the panel is open already: the view moves the focus to the key field.</summary>
    public event EventHandler? Asked;

    internal void Ask(string reason, NextStep? next = null)
    {
        Reason = reason;
        Problem = "";
        CanSaveUnchecked = false;
        _next = next;
        OnPropertyChanged(nameof(ConfirmText));
        IsOpen = true;
        Asked?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// The file it was asked for is no longer open: what was to go on would run on the file opened since. The key is
    /// still asked for, and only kept.
    /// </summary>
    internal void ForgetNextStep()
    {
        _next = null;
        OnPropertyChanged(nameof(ConfirmText));
    }

    partial void OnKeyChanged(string value)
    {
        // The message was about the key before this edit.
        Problem = "";
        CanSaveUnchecked = false;
    }

    private bool CanConfirm() => !IsChecking && !string.IsNullOrWhiteSpace(Key);

    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private async Task ConfirmAsync()
    {
        var key = Clean(Key);
        if (!IsWellFormed(key))
        {
            Problem = "키에 들어갈 수 없는 글자(빈칸, 한글 등)가 있습니다. 발급 페이지의 복사 단추로 키만 복사해 넣으세요.";
            return;
        }

        Problem = "";
        CanSaveUnchecked = false;
        using var check = new CancellationTokenSource(_ports.CheckTimeout ?? DefaultCheckTimeout);
        _check = check;
        IsChecking = true;
        IReadOnlyList<GeminiModel> models;
        try
        {
            models = await _ports.Check(key, check.Token);
        }
        catch (Exception ex)
        {
            if (EndCheck(check)) TellCheckFailed(ex);
            return;
        }

        if (!EndCheck(check)) return;
        var next = _next;
        Keep(key, models);
        if (next?.Command.CanExecute(null) == true) next.Command.Execute(null);
    }

    /// <summary>False when the panel was closed meanwhile (and perhaps opened again): nobody waits for this answer.</summary>
    private bool EndCheck(CancellationTokenSource check)
    {
        if (!ReferenceEquals(_check, check)) return false;
        _check = null;
        IsChecking = false;
        return true;
    }

    private void TellCheckFailed(Exception ex)
    {
        var error = UserFacingErrorClassifier.Classify(ex);
        AppLog.WriteError(error.Code, "API 키 확인", ex);
        if (error.Code == UserFacingErrorClassifier.InvalidApiKeyCode)
        {
            // Google: a new key can take up to a minute to work, answering 401 until then.
            Problem = "Google이 이 키를 받지 않았습니다. 키 전체가 복사됐는지 확인해 다시 넣으세요. 방금 만든 키라면 1분쯤 뒤에 다시 확인하세요.";
            return;
        }

        var why = ex is OperationCanceledException ? "Google이 제때 답하지 않았습니다." : error.Message;
        Problem = $"지금은 키를 확인하지 못했습니다. {why} 다시 확인하거나, 확인 없이 저장할 수 있습니다.";
        CanSaveUnchecked = true;
    }

    private bool CanSaveUncheckedNow() => CanSaveUnchecked && CanConfirm();

    [RelayCommand(CanExecute = nameof(CanSaveUncheckedNow))]
    private void SaveUnchecked()
        // Only saved, as the button says: what was to go on needs the answer Google just did not give.
        => Keep(Clean(Key), models: null);

    private void Keep(string key, IReadOnlyList<GeminiModel>? models)
    {
        Close();
        _ports.Keep(key, models);
    }

    [RelayCommand]
    private void OpenKeyPage()
    {
        if (!_ports.OpenWebPage(KeyPageUrl)) Problem = $"브라우저를 열지 못했습니다. 이 주소를 직접 여세요: {KeyPageUrl}";
    }

    /// <summary>Closes the panel, dropping what was typed and a check still running.</summary>
    [RelayCommand]
    internal void Close()
    {
        IsOpen = false;
        var check = _check;
        _check = null;
        IsChecking = false;
        check?.Cancel();
        _next = null;
        Key = "";
        OnPropertyChanged(nameof(ConfirmText));
    }

    // A key copied from a page or a note often comes with a line break or quotes around it.
    private static string Clean(string key) => key.Trim().Trim('"', '\'').Trim();

    // Sent as an HTTP header: anything else threw a format error there instead of being told as a wrong key.
    private static bool IsWellFormed(string key) => key.Length > 0 && key.All(c => c is > ' ' and < (char)127);
}
