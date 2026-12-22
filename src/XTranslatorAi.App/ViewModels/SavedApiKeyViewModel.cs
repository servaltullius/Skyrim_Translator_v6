using CommunityToolkit.Mvvm.ComponentModel;
using XTranslatorAi.Core.Translation;

namespace XTranslatorAi.App.ViewModels;

public sealed partial class SavedApiKeyViewModel : ObservableObject
{
    [ObservableProperty] private string _name = "";

    [ObservableProperty] private string _apiKey = "";

    public string DisplayLabel
    {
        get
        {
            var label = string.IsNullOrWhiteSpace(Name) ? "Key" : Name.Trim();
            return $"{label} ({GeminiClient.MaskApiKey(ApiKey)})";
        }
    }

    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(DisplayLabel));

    partial void OnApiKeyChanged(string value) => OnPropertyChanged(nameof(DisplayLabel));
}

