using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using XTranslatorAi.App.Collections;
using XTranslatorAi.App.Services;

namespace XTranslatorAi.App.ViewModels;

/// <summary>
/// The files opened last, on the first screen: a translation is picked up where it was left by opening the same file, and
/// that meant finding it again in the mod's folder each time.
/// </summary>
public partial class MainViewModel
{
    internal const int RecentFileCount = 6;

    public ObservableRangeCollection<RecentFile> RecentFiles { get; } = new();

    public bool HasRecentFiles => RecentFiles.Count > 0;

    internal Func<string, bool> FileExists { get; set; } = File.Exists;

    [RelayCommand(CanExecute = nameof(CanOpenProject))]
    private async Task OpenRecentFileAsync(RecentFile? file)
    {
        if (file == null || !CanOpenProject()) return;
        var request = ++_openRequests;
        var looking = StatusMessage = $"파일을 찾고 있습니다: {file.Name}";
        // Asked off the UI thread: a network drive that is gone takes seconds to say so.
        var exists = await Task.Run(() => FileExists(file.Path));
        // Another file was opened, or a run started, while this one was looked for: that is what the user wants now.
        if (request != _openRequests || !CanOpenProject())
        {
            if (StatusMessage == looking) StatusMessage = $"열지 않았습니다: {file.Name}";
            return;
        }

        if (exists)
        {
            await OpenPathAsync(file.Path);
            return;
        }

        StatusMessage = $"파일을 찾지 못했습니다: {file.Name}";
        var forget = _uiInteractionService.ShowMessage(
            $"파일을 찾지 못했습니다. 옮겼거나 지웠거나, 드라이브가 연결돼 있지 않습니다.{Environment.NewLine}{Environment.NewLine}{file.Path}{Environment.NewLine}{Environment.NewLine}"
            + "최근 파일 목록에서 뺄까요?",
            "최근 파일 열기", UiMessageBoxButton.YesNo, UiMessageBoxImage.Warning, UiMessageBoxResult.No) == UiMessageBoxResult.Yes;
        if (forget) KeepRecentFiles(RecentFiles.Where(other => other != file).ToArray());
    }

    private void RememberOpenedFile(string path)
    {
        var opened = new RecentFile(Path.GetFullPath(path));
        KeepRecentFiles(RecentFiles.Where(other => !string.Equals(other.Path, opened.Path, StringComparison.OrdinalIgnoreCase))
            .Prepend(opened).Take(RecentFileCount).ToArray());
    }

    private void KeepRecentFiles(RecentFile[] files)
    {
        ShowRecentFiles(files);
        if (_settingsUnreadAtStart) return;
        try
        {
            _appSettings.Save(_appSettings.Load() with { RecentFiles = files.Select(file => file.Path).ToArray() });
        }
        catch (Exception ex)
        {
            AppLog.Write($"WARN 최근 파일 목록을 저장하지 못했습니다: {ex.Message}");
        }
    }

    private void ShowRecentFiles(RecentFile[] files)
    {
        RecentFiles.ReplaceAll(files);
        OnPropertyChanged(nameof(HasRecentFiles));
    }

    public sealed record RecentFile(string Path)
    {
        public string Name => System.IO.Path.GetFileName(Path);

        public string Folder => System.IO.Path.GetDirectoryName(Path) ?? "";
    }
}
