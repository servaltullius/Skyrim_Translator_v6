using System;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using XTranslatorAi.App.Services;

namespace XTranslatorAi.App.ViewModels;

public partial class MainViewModel
{
    private readonly ProjectOperationTracker _projectOperations = new();
    private CancellationTokenSource? _projectLoadCancellation;
    private bool _isClosing;
    private bool _isSavingXml;

    /// <summary>
    /// False while a file is read or saved or the window closes: the toolbar and the tabs are off. The review shortcuts
    /// reach the window all the same, so their commands ask this too.
    /// </summary>
    public bool IsWorkspaceInteractive => !_isSwitchingProject && !_isClosing && !IsPluginIoBusy && !_isSavingXml;

    private void NotifyWorkspaceAvailability()
    {
        OnPropertyChanged(nameof(IsWorkspaceInteractive));
        OpenFileCommand.NotifyCanExecuteChanged();
        OpenRecentFileCommand.NotifyCanExecuteChanged();
        StartTranslationCommand.NotifyCanExecuteChanged();
        EstimateCostCommand.NotifyCanExecuteChanged();
        GenerateProjectContextCommand.NotifyCanExecuteChanged();
        SaveProjectContextCommand.NotifyCanExecuteChanged();
        ClearProjectContextCommand.NotifyCanExecuteChanged();
        SaveFileCommand.NotifyCanExecuteChanged();
        SaveSelectedDestCommand.NotifyCanExecuteChanged();
        RetranslateSelectedCommand.NotifyCanExecuteChanged();
        RetranslateVisibleCommand.NotifyCanExecuteChanged();
        RetranslateOpenRowCommand.NotifyCanExecuteChanged();
        ToggleSourceFixCommand.NotifyCanExecuteChanged();
        ImportPreviousTranslationCommand.NotifyCanExecuteChanged();
        ClearPreviousTranslationCommand.NotifyCanExecuteChanged();
        ImportPreviousSourceCommand.NotifyCanExecuteChanged();
        NotifyProjectOperationCommands();
    }

    private void NotifyProjectOperationCommands()
    {
        RunCompare1Command.NotifyCanExecuteChanged();
        RunCompare2Command.NotifyCanExecuteChanged();
        RunCompare3Command.NotifyCanExecuteChanged();
        RunCompareAllCommand.NotifyCanExecuteChanged();
        RefreshModelsCommand.NotifyCanExecuteChanged();
    }

    // Project tools do not start during a run or while a project is being switched or closed. Compare and the
    // model list "새로고침" have no other condition, and used to stay enabled and silently do nothing then.
    private bool CanStartProjectOperation() => IsWorkspaceInteractive && !IsTranslating;

    /// <param name="readsPlugin">The operation reads a plugin (an earlier release): its errors are told as the plugin tools
    /// tell them (E452 and the like), not as "예상치 못한 오류" (E999).</param>
    private async Task RunProjectOperationAsync(string name, Func<CancellationToken, Task> action, bool readsPlugin = false)
    {
        if (!CanStartProjectOperation()) return;
        var task = _projectOperations.RunAsync(action);
        NotifyWorkspaceAvailability();
        try { await task; }
        catch (OperationCanceledException)
        {
            if (IsWorkspaceInteractive) StatusMessage = $"{name} 작업을 중지했습니다.";
        }
        catch (Exception ex) when (readsPlugin) { SetPluginUserFacingError(name, ex); }
        catch (Exception ex) { SetUserFacingError(name, ex); }
        finally { NotifyWorkspaceAvailability(); }
    }

    private async Task StopAllProjectOperationsAsync()
    {
        await Task.WhenAll(StopTranslationAndWaitAsync(), _projectOperations.SuspendAndStopAsync());
        // Short DB edits and exports are allowed to finish before their DB is disposed.
        // Discover generated async commands so newly added commands receive the same boundary.
        var tasks = GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(property => typeof(IAsyncRelayCommand).IsAssignableFrom(property.PropertyType)
                               // An open waits here itself.
                               && property.Name is not (nameof(OpenFileCommand) or nameof(OpenRecentFileCommand)))
            .Select(property => (IAsyncRelayCommand?)property.GetValue(this))
            .Select(command => command?.ExecutionTask)
            .Where(task => task != null && !task.IsCompleted)
            .Cast<Task>()
            .ToArray();
        // The game dictionary's building cannot be stopped midway: opening another file or closing waited for it with no
        // word, the window idle.
        if (IsBuildingGameStrings && tasks.Length > 0)
        {
            StatusMessage = "게임 번역 사전을 만드는 중입니다. 끝나면 이어서 진행합니다...";
        }

        await ProjectOperationTracker.WaitIgnoringFailuresAsync(tasks);
    }

    public async Task<bool> TryCloseWorkspaceAsync()
    {
        _isClosing = true;
        NotifyWorkspaceAvailability();
        // Closing used to drop an edit that was never saved with "번역문 저장". If the DB refuses the save,
        // let the user decide rather than either losing the edit silently or never being able to close.
        var committed = await CommitPendingDestEditsAsync();
        if (!committed.IsComplete
            && _uiInteractionService.ShowMessage(
                !committed.Saved
                    ? "번역문 수정을 저장하지 못했습니다.\n\n저장하지 않고 닫을까요?"
                    : committed.KeptEmptied > 0
                        ? $"비운 번역문 {committed.KeptEmptied}개를 저장하지 않았습니다. 닫으면 그 행들은 비우기 전 번역 그대로 남습니다.\n\n그래도 닫을까요?"
                        : "하던 교정을 끝내지 못했습니다. 번역문은 교정하기 전 그대로입니다.\n\n그래도 닫을까요?",
                "번역문 저장",
                UiMessageBoxButton.YesNo,
                UiMessageBoxImage.Warning,
                UiMessageBoxResult.No
            ) != UiMessageBoxResult.Yes)
        {
            _isClosing = false;
            NotifyWorkspaceAvailability();
            return false;
        }

        if (!await TrySaveListEditsBeforeReloadAsync(EditableLists.All, "창을 닫으면", closing: true))
        {
            _isClosing = false;
            NotifyWorkspaceAvailability();
            return false;
        }

        _projectLoadCancellation?.Cancel();
        ApiKeyEntry.Close();
        try
        {
            await StopAllProjectOperationsAsync();
            foreach (var opening in new[] { OpenFileCommand.ExecutionTask, OpenRecentFileCommand.ExecutionTask, _droppedFileOpen })
            {
                if (opening is { IsCompleted: false })
                {
                    await opening;
                }
            }
            await DisposeProjectDbAsync();
            ResetProjectState();
            return true;
        }
        catch (Exception ex)
        {
            SetUserFacingError("프로젝트 종료", ex);
            _isClosing = false;
            _projectOperations.Resume();
            NotifyWorkspaceAvailability();
            return false;
        }
    }
}
