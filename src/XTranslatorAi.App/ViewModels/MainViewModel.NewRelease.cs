using System;
using XTranslatorAi.App.Services;

namespace XTranslatorAi.App.ViewModels;

public partial class MainViewModel
{
    public NewReleaseViewModel NewRelease { get; }

    private NewReleaseViewModel CreateNewRelease(AppSettings settings) => new(
        TranslatorReleases.Installed,
        // Settings that could not be read may say not to ask.
        new(settings.CheckNewRelease && !_settingsUnreadAtStart, Version.TryParse(settings.ClosedReleaseNotice, out var closed) ? closed : null),
        new(new TranslatorReleases(_httpClient).FindLatestAsync, KeepNewReleasePreferences, ShowReleasePage));

    private bool KeepNewReleasePreferences(NewReleaseViewModel.Preferences preferences)
        => KeepInSettings("새 판 알림 설정", settings => settings with
        {
            CheckNewRelease = preferences.ChecksAtStart,
            ClosedReleaseNotice = preferences.ClosedVersion?.ToString(),
        });

    private void ShowReleasePage(Version version)
    {
        var page = TranslatorReleases.PageOf(version);
        if (_uiInteractionService.TryOpenWebPage(page)) return;
        _uiInteractionService.ShowMessage($"브라우저를 열지 못했습니다. 이 주소를 직접 여세요.{Environment.NewLine}{Environment.NewLine}{page}",
            "새 판 받기", UiMessageBoxButton.Ok, UiMessageBoxImage.Warning);
    }
}
