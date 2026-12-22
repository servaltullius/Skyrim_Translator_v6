using System;
using XTranslatorAi.App.Services;
using XTranslatorAi.Core.Diagnostics;

namespace XTranslatorAi.App.ViewModels;

public partial class MainViewModel
{
    private void SetPluginUserFacingError(string operation, Exception ex)
    {
        if (PluginUserFacingErrorClassifier.Classify(ex) is not { } error)
        {
            SetUserFacingError(operation, ex);
            return;
        }
        // Only the fixed diagnostic and validated record/StringID identifiers are user-facing.
        // Do not copy raw exception payloads or paths into either the status or this log entry.
        AppLog.Write($"ERROR {operation} ({error.Code}): {error.Message}");
        StatusMessage = $"{operation}({error.Code}): {error.Message}";
    }

    private void SetUserFacingError(string operation, Exception ex)
    {
        var error = UserFacingErrorClassifier.Classify(ex);
        if (error.Code != "E000")
        {
            AppLog.WriteError(error.Code, operation, ex);
        }

        var suffix = error.DetailsInApiLogs ? " (API 기록 화면 참고)" : "";
        StatusMessage = $"{operation}({error.Code}): {error.Message}{suffix}";
        var endsRun = operation is TranslationOperation or TranslationPreparationOperation;
        // The context made at a run's start: the run goes on, with the next saved key if there is one, and asks itself
        // when no key is taken. Asked for here, the panel stayed open over a run that had found a working key.
        if (error.Code == UserFacingErrorClassifier.InvalidApiKeyCode && (endsRun || !IsTranslating))
        {
            AskForApiKeyInsteadOfRefused(translating: endsRun);
        }
    }

    // TranslationRunnerService names the run "번역" when it ends with an error.
    private const string TranslationOperation = "번역";
    private const string TranslationPreparationOperation = "번역 준비/실행";
}
