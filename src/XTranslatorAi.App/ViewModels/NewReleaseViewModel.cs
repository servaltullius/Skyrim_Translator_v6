using System;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using XTranslatorAi.App.Services;

namespace XTranslatorAi.App.ViewModels;

/// <summary>
/// A newer version of the translator: looked for at the start, told under the toolbar (NewReleasePanel) until it is closed,
/// and on the settings page. A new version was known only to those who read the post about it.
/// </summary>
public sealed partial class NewReleaseViewModel : ObservableObject
{
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(20);

    /// <param name="FindLatest">The last version that can be downloaded, or null.</param>
    /// <param name="Keep">Saves <see cref="Preferences"/> for the next start; false when it could not.</param>
    /// <param name="ShowPage">Opens a version's download page.</param>
    internal sealed record Ports(
        Func<CancellationToken, Task<Version?>> FindLatest,
        Func<Preferences, bool> Keep,
        Action<Version> ShowPage,
        TimeSpan? Timeout = null);

    /// <param name="ChecksAtStart">False when the user turned the check off.</param>
    /// <param name="ClosedVersion">The version whose notice was closed: only one after it is told of.</param>
    internal sealed record Preferences(bool ChecksAtStart, Version? ClosedVersion);

    private enum Check { NotMade, Making, Made, Failed }

    private readonly Version _installed;
    private readonly Ports _ports;
    private Preferences _preferences;
    private Check _check;
    private string _outcome = "";

    internal NewReleaseViewModel(Version installed, Preferences preferences, Ports ports)
    {
        _installed = installed;
        _preferences = preferences;
        _ports = ports;
    }

    /// <summary>The version to get; null when there is none newer, or none was looked for.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFound))]
    [NotifyPropertyChangedFor(nameof(IsNoticeOpen))]
    [NotifyPropertyChangedFor(nameof(Notice))]
    [NotifyPropertyChangedFor(nameof(Badge))]
    [NotifyPropertyChangedFor(nameof(Summary))]
    [NotifyCanExecuteChangedFor(nameof(GetCommand))]
    [NotifyCanExecuteChangedFor(nameof(CloseNoticeCommand))]
    private Version? _found;

    public bool HasFound => Found != null;

    public bool IsNoticeOpen => Found != null && (_preferences.ClosedVersion == null || Found > _preferences.ClosedVersion);

    public string Notice => Found == null ? "" : $"{Found} 판이 나왔습니다.";

    /// <summary>Beside "설정" on the rail, also once the notice is closed: the page has the button.</summary>
    public string Badge => Found == null ? "" : "새 판";

    public string InstalledText => $"지금은 {_installed} 판입니다.";

    /// <summary>What the last check found, on the settings page.</summary>
    public string Summary => _check switch
    {
        Check.NotMade => "새 판이 있는지 아직 확인하지 않았습니다.",
        Check.Making => "새 판이 있는지 확인하고 있습니다.",
        Check.Failed => _outcome,
        _ => Found == null ? _outcome : Notice,
    };

    public bool ChecksAtStart
    {
        get => _preferences.ChecksAtStart;
        set
        {
            if (value == _preferences.ChecksAtStart) return;
            Prefer(_preferences with { ChecksAtStart = value });
            OnPropertyChanged();
        }
    }

    /// <summary>On the settings page, when what was chosen or closed holds for this run only.</summary>
    [ObservableProperty]
    private string _keepProblem = "";

    /// <summary>Never throws, and says nothing outside the settings page when it fails: the user did not ask for it.</summary>
    public Task CheckAtStartAsync() => ChecksAtStart ? CheckCommand.ExecuteAsync(null) : Task.CompletedTask;

    [RelayCommand]
    private async Task CheckAsync()
    {
        Tell(Check.Making);
        using var timeout = new CancellationTokenSource(_ports.Timeout ?? DefaultTimeout);
        try
        {
            // Off the UI thread: finding the network's proxy can take seconds before anything is sent.
            var latest = await Task.Run(() => _ports.FindLatest(timeout.Token), timeout.Token);
            Found = latest > _installed ? latest : null;
            Tell(Check.Made, $"받을 새 판이 없습니다({DateTime.Now:HH:mm} 확인).");
        }
        catch (Exception ex)
        {
            // A version found before is still there to get.
            Tell(Check.Failed, $"새 판이 있는지 확인하지 못했습니다. {WhyFailed(ex)}");
            // Off the UI thread too: a log another process holds is waited for, up to a second.
            await Task.Run(() => AppLog.Write($"WARN 새 판이 있는지 확인하지 못했습니다: {ex.GetType().Name}: {ex.Message}"));
        }
    }

    private static string WhyFailed(Exception ex) => ex switch
    {
        OperationCanceledException => "GitHub가 제때 답하지 않았습니다. 잠시 뒤 다시 확인하세요.",
        HttpRequestException { StatusCode: { } status } => $"GitHub가 답을 주지 않았습니다({(int)status}). 잠시 뒤 다시 확인하세요.",
        JsonException => "GitHub가 아닌 곳에서 답이 왔습니다. 로그인해야 하는 인터넷인지 확인하세요.",
        _ => "GitHub에 연결하지 못했습니다. 인터넷 연결을 확인하세요.",
    };

    private void Tell(Check check, string outcome = "")
    {
        _check = check;
        _outcome = outcome;
        OnPropertyChanged(nameof(Summary));
    }

    [RelayCommand(CanExecute = nameof(HasFound))]
    private void Get()
    {
        if (Found != null) _ports.ShowPage(Found);
    }

    [RelayCommand(CanExecute = nameof(HasFound))]
    private void CloseNotice()
    {
        Prefer(_preferences with { ClosedVersion = Found });
        OnPropertyChanged(nameof(IsNoticeOpen));
    }

    private void Prefer(Preferences preferences)
    {
        _preferences = preferences;
        KeepProblem = _ports.Keep(preferences) ? "" : "설정 파일에 저장하지 못했습니다. 다음에 켜면 바꾸기 전으로 돌아갑니다.";
    }
}
