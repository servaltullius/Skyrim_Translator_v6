using System;
using System.IO;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using XTranslatorAi.App.Services;

namespace XTranslatorAi.App.ViewModels;

/// <summary>
/// Where the last save went, shown under the toolbar with a button that opens it (SavedFilePanel). The place was only in
/// the status line, which cuts a long path at its end, and had to be found again by hand.
/// </summary>
public partial class MainViewModel
{
    /// <summary>
    /// The file just saved; null once the user closes it or the work goes on: another save, a run, another file, or a
    /// translation changed since, which "저장했습니다" would seem to include.
    /// </summary>
    [ObservableProperty] private string? _savedFilePath;

    [RelayCommand]
    private async Task OpenSavedFolderAsync()
    {
        if (SavedFilePath is not { } path) return;
        // Asked off the UI thread: a network drive that is gone takes seconds to say so.
        if (!await Task.Run(() => File.Exists(path)))
        {
            // Explorer opens some other folder for a file that is not there. The panel stays for a drive that comes back.
            TellSavedFileNotShown("저장한 파일을 찾지 못했습니다. 옮기거나 지우지 않았다면, 드라이브가 연결돼 있는지 확인하고 다시 누르세요.", path);
        }
        else if (!_uiInteractionService.TryShowFileInFolder(path))
        {
            TellSavedFileNotShown("탐색기를 열지 못했습니다. 이 위치를 직접 여세요.", path);
        }
    }

    [RelayCommand]
    private void CloseSavedFile() => SavedFilePath = null;

    private void TellSavedFileNotShown(string what, string path)
        => _uiInteractionService.ShowMessage($"{what}{Environment.NewLine}{Environment.NewLine}{path}", "폴더 열기", UiMessageBoxButton.Ok, UiMessageBoxImage.Warning);
}
