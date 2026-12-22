using XTranslatorAi.App.ViewModels;

namespace XTranslatorAi.Tests;

/// <summary>Disabled save buttons and the read-only editor now say why.</summary>
public sealed partial class PluginUiLifecycleTests
{
    [Fact]
    public Task SaveAndStartTooltips_SayWhatTheButtonDoes_AndWhyItIsOff()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            Assert.Contains("먼저 여세요", fixture.Vm.SaveFileToolTip);
            Assert.Contains("먼저 여세요", fixture.Vm.StartTranslationToolTip);

            await LoadXmlWorkspaceAsync(fixture, "Iron Sword");
            Assert.Contains("xTranslator XML을 저장", fixture.Vm.SaveFileToolTip);
            Assert.DoesNotContain("먼저 여세요", fixture.Vm.StartTranslationToolTip);
            Assert.Contains("Ctrl+S", fixture.Vm.DestEditorToolTip);

            var changed = new List<string?>();
            fixture.Vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
            fixture.Vm.IsTranslating = true;
            Assert.Contains("번역 중에는 저장할 수 없습니다", fixture.Vm.SaveFileToolTip);
            Assert.Equal("번역하고 있습니다.", fixture.Vm.StartTranslationToolTip);
            Assert.Contains(nameof(MainViewModel.SaveFileToolTip), changed);
            Assert.Contains(nameof(MainViewModel.StartTranslationToolTip), changed);
            Assert.Contains("번역 중에는 번역문을 고칠 수 없습니다", fixture.Vm.DestEditorToolTip);
        });
}

public sealed partial class PluginUiLifecycleTests
{
    [Fact]
    public Task StatusBarTooltip_KeepsRecentMessages_WithoutProgressUpdates()
        => RunOnSta(async () =>
        {
            await using var fixture = new Fixture();
            fixture.Vm.StatusMessage = "시리즈 TM을 가져오지 못했습니다(인코딩).";
            fixture.Vm.StatusMessage = "품질 검사 중... 40%";
            fixture.Vm.StatusMessage = "플러그인 읽기 완료";

            var history = fixture.Vm.StatusHistoryText;
            Assert.Contains("시리즈 TM을 가져오지 못했습니다", history);
            Assert.Contains("플러그인 읽기 완료", history);
            Assert.DoesNotContain("40%", history);
            Assert.True(history.IndexOf("플러그인 읽기 완료", StringComparison.Ordinal) < history.IndexOf("시리즈 TM", StringComparison.Ordinal));
        });
}
