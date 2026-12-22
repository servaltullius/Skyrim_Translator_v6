using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using XTranslatorAi.App.Services;

namespace XTranslatorAi.App.ViewModels;

/// <summary>
/// One button opens a file and one saves it; the file's kind decides how. With "XML 열기", "XML 내보내기", "ESP 열기" and
/// "ESP 저장" side by side, one of the two save buttons was always off, and the four took the width the translate
/// buttons needed: in a window narrower than 1,340 those wrapped, and below 1,140 they were gone.
/// </summary>
public partial class MainViewModel
{
    private const string OpenFileFilter =
        "번역할 파일 (*.esp;*.esm;*.esl;*.xml)|*.esp;*.esm;*.esl;*.xml"
        + "|Skyrim SE/AE 플러그인 (*.esp;*.esm;*.esl)|*.esp;*.esm;*.esl"
        + "|xTranslator XML (*.xml)|*.xml"
        + "|모든 파일 (*.*)|*.*";

    // Counts the files asked for. One still looked for on a slow drive is let go once another is asked for.
    private long _openRequests;

    [RelayCommand(CanExecute = nameof(CanOpenProject))]
    private async Task OpenFileAsync()
    {
        if (!CanOpenProject()) return;
        _openRequests++;
        var path = _uiInteractionService.ShowOpenFileDialog(new OpenFileDialogRequest(OpenFileFilter, "번역할 파일 열기"));
        if (string.IsNullOrWhiteSpace(path)) return;
        await OpenPathAsync(path);
    }

    /// <summary>Opens a plugin as a plugin project; anything else picked under "모든 파일" is read as xTranslator XML.</summary>
    private Task OpenPathAsync(string path)
    {
        _openRequests++;
        return IsPluginFile(path) ? OpenPluginPathAsync(path) : OpenXmlPathAsync(path);
    }

    private bool CanSaveFile() => CanExportXml() || CanExportPlugin();

    [RelayCommand(CanExecute = nameof(CanSaveFile))]
    private Task SaveFileAsync() => _projectState.PluginDocument != null ? ExportPluginAsync() : ExportXmlAsync();
}
