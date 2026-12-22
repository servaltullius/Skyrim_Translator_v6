using System.ComponentModel;
using System.Linq;
using CommunityToolkit.Mvvm.Input;

namespace XTranslatorAi.App.ViewModels;

/// <summary>
/// Disabled buttons gave no reason: saving turned off for an unreadable record that was reported only once while
/// opening, "번역 시작" was simply grey, and the translation editor ignored typing during a run.
/// These tooltips (shown on disabled controls) say why.
/// </summary>
public partial class MainViewModel
{
    public string SaveFileToolTip
    {
        get
        {
            if (_projectState.PluginDocument is { } document)
            {
                var blocking = document.Info.Diagnostics.Where(d => d.BlocksExport).Select(d => d.Message).ToList();
                if (blocking.Count > 0)
                {
                    return "이 플러그인은 저장할 수 없습니다: " + string.Join(" / ", blocking.Take(3));
                }
            }

            if (IsTranslating)
            {
                return "번역 중에는 저장할 수 없습니다. 번역을 멈추거나 끝난 뒤에 저장하세요.";
            }

            return _projectState.PluginDocument != null
                ? "번역한 플러그인을 새 폴더에 원본과 같은 이름으로 저장합니다. 원본은 그대로 둡니다."
                : _projectState.XmlInfo != null
                    ? "번역한 xTranslator XML을 저장합니다. xTranslator에서 가져와 쓰세요."
                    : "번역할 파일을 먼저 여세요.";
        }
    }

    public string StartTranslationToolTip
        => IsTranslating ? "번역하고 있습니다."
            : !IsProjectLoaded ? "번역할 파일을 먼저 여세요."
            : HasPromptLintBlockingIssues ? "프롬프트 화면에서 알리는 문제를 먼저 고치세요."
            : IsLqaScanning ? "품질 검사가 끝난 뒤에 시작할 수 있습니다."
            : _projectOperations.IsRunning ? "진행 중인 작업(모델 비교, 문맥 만들기, 비용 추정 등)이 끝난 뒤에 시작할 수 있습니다."
            : "대기·오류 행을 번역합니다. 번역을 마친 행과 직접 고친 행은 그대로 둡니다.";

    public string DestEditorToolTip
        => IsTranslating ? "번역 중에는 번역문을 고칠 수 없습니다. 번역을 멈추거나 끝난 뒤에 고치세요." : "번역문을 고치고 Ctrl+S로 저장하거나 다른 행을 고르면 저장됩니다.";

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName is nameof(IsTranslating) or nameof(IsProjectLoaded) or nameof(IsWorkspaceInteractive)
            or nameof(HasPromptLintBlockingIssues) or nameof(IsLqaScanning))
        {
            base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(SaveFileToolTip)));
            base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(StartTranslationToolTip)));
            base.OnPropertyChanged(new PropertyChangedEventArgs(nameof(DestEditorToolTip)));
            foreach (var step in new IRelayCommand[] { SaveAndNextCommand, NextEntryCommand, PreviousEntryCommand, SaveAndNextIssueCommand, NextIssueCommand, PreviousIssueCommand })
            {
                step.NotifyCanExecuteChanged();
            }
        }

        if (e.PropertyName != null && OverviewSources.Contains(e.PropertyName))
        {
            foreach (var name in OverviewProperties) base.OnPropertyChanged(new PropertyChangedEventArgs(name));
        }
    }
}
