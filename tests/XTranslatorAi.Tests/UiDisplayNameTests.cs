using System.Linq;
using XTranslatorAi.App.Converters;
using XTranslatorAi.App.ViewModels;
using XTranslatorAi.Core.Models;
using XTranslatorAi.Core.Text;
using XTranslatorAi.Core.Translation;
using Xunit;

namespace XTranslatorAi.Tests;

public class UiDisplayNameTests
{
    [Fact]
    public void EveryStatusAndState_HasAKoreanName()
    {
        foreach (var status in System.Enum.GetValues<StringEntryStatus>())
        {
            var label = StringEntryStatusLabels.ToLabel(status);
            Assert.NotEqual(status.ToString(), label);
        }

        foreach (var tone in System.Enum.GetValues<StateTone>())
            Assert.NotEqual(tone.ToString(), StateTones.ToLabel(tone));
    }

    [Fact]
    public void EveryState_HasItsOwnPartOfTheBand()
        => Assert.Equal(System.Enum.GetValues<StateTone>(), StateTones.CreateRowTallies().Select(tally => tally.Tone).OfType<StateTone>().Order());

    [Fact]
    public void GlossaryModes_HaveKoreanNames()
    {
        foreach (var mode in System.Enum.GetValues<GlossaryMatchMode>())
            Assert.NotEqual(mode.ToString(), EnumDisplayConverter.ToDisplay(mode));
        foreach (var mode in System.Enum.GetValues<GlossaryForceMode>())
            Assert.NotEqual(mode.ToString(), EnumDisplayConverter.ToDisplay(mode));
    }

    [Fact]
    public void SettingsLists_HaveKoreanNames()
    {
        foreach (var mode in System.Enum.GetValues<PlaceholderSemanticRepairMode>())
            Assert.NotEqual(mode.ToString(), EnumDisplayConverter.ToDisplay(mode));
        Assert.NotEmpty(MainViewModel.PluginLanguages);
        Assert.All(MainViewModel.PluginLanguages, language => Assert.Matches("^[가-힣]+$", EnumDisplayConverter.ToDisplay(language)));
    }
}
