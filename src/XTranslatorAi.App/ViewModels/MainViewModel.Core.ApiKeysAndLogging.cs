using CommunityToolkit.Mvvm.Input;
using XTranslatorAi.Core.Translation;

namespace XTranslatorAi.App.ViewModels;

public partial class MainViewModel
{
    [RelayCommand]
    private void ClearApiCallLogs()
    {
        _apiCallLogService.Clear();
        OnPropertyChanged(nameof(ApiCallLogTotalsSummary));
        OnPropertyChanged(nameof(ApiCallLogTotalsToolTip));
    }

    public string ApiCallLogTotalsSummary => _apiCallLogService.TotalsSummary;
    public string ApiCallLogTotalsToolTip => _apiCallLogService.TotalsToolTip;

    [RelayCommand]
    private void ClearSavedApiKey()
    {
        var selected = SelectedSavedApiKey;
        if (selected == null && !string.IsNullOrWhiteSpace(ApiKey))
        {
            selected = FindSavedApiKey(ApiKey);
        }

        if (selected == null)
        {
            StatusMessage = "삭제할 저장 키가 선택되지 않았습니다.";
            return;
        }

        SavedApiKeys.Remove(selected);
        if (ReferenceEquals(SelectedSavedApiKey, selected))
        {
            SelectedSavedApiKey = null;
        }

        // The current key is saved as well, so a deleted key left in the field was written back to the settings
        // and loaded again on the next start. A key typed after picking the deleted one stays.
        var deletedCurrentKey = string.Equals(selected.ApiKey?.Trim(), ApiKey?.Trim(), System.StringComparison.Ordinal);
        if (deletedCurrentKey)
        {
            ApiKey = "";
        }

        if (!PersistSavedApiKeys())
        {
            StatusMessage = KeysNotSavedMessage;
            return;
        }

        StatusMessage = deletedCurrentKey
            ? "쓰던 API 키를 삭제했습니다. 다른 키를 고르거나 새 키를 넣으세요."
            : "저장된 API 키를 목록에서 삭제했습니다.";
    }

    [RelayCommand]
    private void OnApiCallLog(GeminiCallLogEntry entry)
    {
        var keyLabel = TryResolveSavedKeyDisplayLabel(entry.ApiKeyMask, SavedApiKeys);
        if (keyLabel == null && !string.IsNullOrWhiteSpace(entry.ApiKeyMask))
        {
            keyLabel = "Manual (" + entry.ApiKeyMask + ")";
        }

        OnApiCallLog(
            new ApiCallLogRow(
                StartedAt: entry.StartedAt,
                Duration: entry.Duration,
                Provider: "Gemini",
                Operation: entry.Operation.ToString(),
                ModelName: entry.ModelName,
                ApiKeyLabel: keyLabel,
                StatusCode: entry.StatusCode,
                Success: entry.Success,
                ErrorMessage: entry.ErrorMessage,
                PromptTokens: entry.PromptTokens,
                CompletionTokens: entry.CompletionTokens,
                TotalTokens: entry.TotalTokens,
                CostUsd: entry.CostUsd,
                Purpose: entry.Purpose,
                // A blocked prompt has no candidate, so the block reason is the only "why it ended".
                FinishReason: entry.BlockReason is { } blockReason ? $"blockReason={blockReason}" : entry.FinishReason,
                OutputTokens: entry.OutputTokens,
                ThoughtsTokens: entry.ThoughtsTokens,
                CachedContentTokens: entry.CachedContentTokens
            )
        );
    }

    private static string? TryResolveSavedKeyDisplayLabel(string? apiKeyMask, System.Collections.Generic.IEnumerable<SavedApiKeyViewModel> savedKeys)
    {
        if (string.IsNullOrWhiteSpace(apiKeyMask))
        {
            return null;
        }

        foreach (var k in savedKeys)
        {
            if (k == null)
            {
                continue;
            }

            var mask = GeminiClient.MaskApiKey(k.ApiKey);
            if (string.Equals(mask, apiKeyMask.Trim(), System.StringComparison.Ordinal))
            {
                return k.DisplayLabel;
            }
        }

        return null;
    }

    private void OnApiCallLog(ApiCallLogRow row)
    {
        if (!EnableApiCallLogging)
        {
            return;
        }

        _ = DispatchAsync(
            () =>
            {
                _apiCallLogService.Add(row);
                OnPropertyChanged(nameof(ApiCallLogTotalsSummary));
                OnPropertyChanged(nameof(ApiCallLogTotalsToolTip));
            }
        );
    }

    private sealed class UiGeminiCallLogger : IGeminiCallLogger
    {
        private readonly MainViewModel _vm;

        public UiGeminiCallLogger(MainViewModel vm)
        {
            _vm = vm;
        }

        public void Log(GeminiCallLogEntry entry)
        {
            _vm.OnApiCallLog(entry);
        }
    }
}
