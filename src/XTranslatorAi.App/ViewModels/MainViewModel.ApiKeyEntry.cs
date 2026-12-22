using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using XTranslatorAi.App.Services;
using XTranslatorAi.Core.Translation;

namespace XTranslatorAi.App.ViewModels;

/// <summary>What needs a Gemini key asks for it here (<see cref="ApiKeyEntryViewModel"/>), and the kept keys are managed here.</summary>
public partial class MainViewModel
{
    public ApiKeyEntryViewModel ApiKeyEntry { get; }

    public bool HasApiKey => !string.IsNullOrWhiteSpace(ApiKey);

    public string ApiKeySummary => HasApiKey ? $"지금 쓰는 키: {CurrentKeyLabel}" : "넣은 키가 없습니다.";

    private string CurrentKeyLabel
        => FindSavedApiKey(ApiKey)?.DisplayLabel ?? new SavedApiKeyViewModel { ApiKey = ApiKey }.DisplayLabel;

    private SavedApiKeyViewModel? FindSavedApiKey(string? key)
        => SavedApiKeys.FirstOrDefault(k => string.Equals(k.ApiKey?.Trim(), key?.Trim(), StringComparison.Ordinal));

    [RelayCommand]
    private void EnterApiKey() => ApiKeyEntry.Ask("새 Gemini API 키를 넣으세요.");

    /// <param name="purpose">What the key is for, as the start of a sentence ("번역하려면").</param>
    /// <param name="next">What goes on once the key is in, with the text of the button that does so.</param>
    private bool TryGetApiKey(string purpose, out string apiKey, string? confirmText = null, ICommand? next = null)
    {
        apiKey = (ApiKey ?? "").Trim();
        if (apiKey.Length > 0) return true;

        var reason = $"{purpose} Gemini API 키가 필요합니다.";
        StatusMessage = reason + " 위쪽 칸에 키를 넣으세요.";
        if (SavedApiKeys.Count > 0) reason += " 저장해 둔 키를 쓰려면 설정·도구 탭에서 고르세요.";
        ApiKeyEntry.Ask(reason, confirmText != null && next != null ? new(confirmText, next) : null);
        return false;
    }

    /// <summary>Google refused the key in use (E201): the panel opens with that said, instead of a cut-off status line.</summary>
    private void AskForApiKeyInsteadOfRefused(bool translating)
        => ApiKeyEntry.Ask(
            $"Google이 지금 쓰는 키({CurrentKeyLabel})를 받지 않았습니다. 새 키를 넣거나, 설정·도구 탭에서 저장해 둔 다른 키를 고르세요.",
            translating ? new("확인하고 이어서 번역", StartTranslationCommand) : null);

    private void KeepApiKey(string key, IReadOnlyList<GeminiModel>? models)
    {
        var kept = FindSavedApiKey(key);
        if (kept == null)
        {
            kept = new SavedApiKeyViewModel { Name = GenerateDefaultSavedKeyName(), ApiKey = key };
            SavedApiKeys.Add(kept);
        }

        SelectedSavedApiKey = kept;
        ApiKey = key;
        var saved = PersistSavedApiKeys();
        // A run keeps the models it started with.
        var model = SelectedModel;
        if (models != null && !IsTranslating) ShowAvailableModels(models);
        StatusMessage = !saved ? KeysNotSavedMessage
            : models != null ? $"API 키를 확인하고 저장했습니다({kept.DisplayLabel})."
            : $"API 키를 확인하지 않고 저장했습니다({kept.DisplayLabel}).";
        // Said in a window: the run that goes on from here writes over the status line at once.
        if (!saved) _uiInteractionService.ShowMessage(KeysNotSavedMessage, "API 키", UiMessageBoxButton.Ok, UiMessageBoxImage.Warning);
        if (SelectedModel != model) StatusMessage += $" 이 계정에서 {model}을(를) 쓸 수 없어 모델을 {SelectedModel}(으)로 바꿨습니다.";
    }

    /// <summary>
    /// The saved key picked on the settings tab. It is saved as the current one: picked only, it was used until the app
    /// closed, and the next start went back to the key saved last.
    /// </summary>
    public SavedApiKeyViewModel? ChosenSavedApiKey
    {
        get => SelectedSavedApiKey;
        set
        {
            if (ReferenceEquals(value, SelectedSavedApiKey)) return;
            SelectedSavedApiKey = value;
            if (value == null) return;
            ApiKeyEntry.Close();
            StatusMessage = PersistSavedApiKeys() ? $"API 키를 바꿨습니다({value.DisplayLabel})." : KeysNotSavedMessage;
        }
    }

    public string ChosenSavedApiKeyName
    {
        get => SelectedSavedApiKey?.Name ?? "";
        set
        {
            var name = (value ?? "").Trim();
            if (SelectedSavedApiKey is not { } key || name.Length == 0 || name == key.Name)
            {
                OnPropertyChanged(nameof(ChosenSavedApiKeyName));
                return;
            }

            key.Name = name;
            OnPropertyChanged(nameof(ChosenSavedApiKeyName));
            OnPropertyChanged(nameof(ApiKeySummary));
            StatusMessage = PersistSavedApiKeys() ? $"키 이름을 바꿨습니다({key.DisplayLabel})." : KeysNotSavedMessage;
        }
    }
}
