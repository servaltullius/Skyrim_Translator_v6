using System.Collections.Generic;
using System.IO;
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using XTranslatorAi.App.Services;
using XTranslatorAi.Core.Data;
using XTranslatorAi.Core.Models;
using XTranslatorAi.Core.Text;
using XTranslatorAi.Core.Translation;

namespace XTranslatorAi.App.ViewModels;

public partial class MainViewModel
{
    [RelayCommand]
    private void ApplyFreeTierPreset()
    {
        ApplyThroughputPreset(
            PickModelCandidate(GeminiModelCatalog.LowCostModels, GeminiModelCatalog.LowCostModel),
            enablePromptCache: false, batchSize: 8, parallel: 1);
        StatusMessage = $"저비용 프리셋: {SelectedModel} · 배치 8개 · 최대 15000자 · 동시 1개 · 출력 Auto · 캐시 OFF. 책/품질 모델·복구·실험 설정은 유지합니다. 무료 할당량은 계정별로 확인하세요.";
    }

    [RelayCommand]
    private void ApplyPaidPreset()
    {
        ApplyThroughputPreset(
            PickModelCandidate(GeminiModelCatalog.FullModels, GeminiModelCatalog.DefaultModel),
            enablePromptCache: true, batchSize: 12, parallel: 2);
        StatusMessage = $"유료 프리셋: {SelectedModel} · 배치 12개 · 최대 15000자 · 동시 2개 · 출력 Auto · 캐시 ON. 책/품질 모델·복구·실험 설정은 유지합니다.";
    }

    private void ApplyThroughputPreset(string model, bool enablePromptCache, int batchSize, int parallel)
    {
        // Apply only the advertised model/throughput/cache scope and persist once.
        var wasUpdating = _isUpdatingTranslationPreferences;
        _isUpdatingTranslationPreferences = true;
        try
        {
            SelectedModel = model;
            EnablePromptCache = enablePromptCache;
            BatchSize = batchSize;
            MaxCharsPerBatch = 15000;
            MaxParallelRequests = parallel;
            MaxOutputTokensOverride = 0;
        }
        finally
        {
            _isUpdatingTranslationPreferences = wasUpdating;
        }
        SaveTranslationPreferences();
    }

    [RelayCommand]
    private void OpenGlossaryFolder()
    {
        try
        {
            var globalDbPath = ProjectPaths.GetGlobalGlossaryDbPath();
            var globalDir = Path.GetDirectoryName(Path.GetFullPath(globalDbPath));
            var rootDir = string.IsNullOrWhiteSpace(globalDir) ? null : Path.GetDirectoryName(globalDir);
            rootDir ??= globalDir ?? Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            if (!_uiInteractionService.TryOpenFolder(rootDir))
            {
                throw new InvalidOperationException("Failed to open glossary folder.");
            }

            StatusMessage = "용어집 폴더를 열었습니다.";
        }
        catch (Exception ex)
        {
            SetUserFacingError("폴더 열기", ex);
        }
    }

    [RelayCommand(CanExecute = nameof(CanStartProjectOperation))]
    private Task RefreshModelsAsync() => RunProjectOperationAsync("모델 목록", RefreshModelsCoreAsync);

    private async Task RefreshModelsCoreAsync(CancellationToken cancellationToken)
    {
        // The check of a new key brings the list, so nothing is left to go on with.
        if (!TryGetApiKey("계정에서 쓸 수 있는 모델을 보려면", out var apiKey))
        {
            return;
        }

        try
        {
            StatusMessage = "모델 목록을 불러오는 중...";
            var models = await _geminiClient.ListModelsAsync(apiKey, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            ShowAvailableModels(models);
            StatusMessage = "모델 목록이 업데이트되었습니다.";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            SetUserFacingError("모델 목록", ex);
        }
    }

    private void ShowAvailableModels(IReadOnlyList<GeminiModel> models)
    {
        ApplyAvailableModels(models);
        OnPropertyChanged(nameof(EffectiveGeminiTranslationConfigSummary));
        OnPropertyChanged(nameof(EffectiveGeminiTranslationConfigToolTip));
        OnPropertyChanged(nameof(Compare1AvailableModels));
        OnPropertyChanged(nameof(Compare2AvailableModels));
        OnPropertyChanged(nameof(Compare3AvailableModels));
    }

    private void ApplyAvailableModels(IReadOnlyList<GeminiModel> models)
    {
        _modelInfoByName.Clear();
        foreach (var m in models)
        {
            if (!TryGetUsableModelName(m, out var modelName))
            {
                continue;
            }

            _modelInfoByName[modelName] = m;
        }

        var names = _modelInfoByName.Keys.OrderBy(n => n, StringComparer.Ordinal).ToList();
        if (names.Count == 0)
        {
            return;
        }

        AvailableModels.ReplaceAll(names);
        if (!names.Contains(SelectedModel, StringComparer.Ordinal))
        {
            SelectedModel = PickPreferredModelName(names);
        }

        if (!names.Contains(BookFullModel, StringComparer.Ordinal))
        {
            BookFullModel = PickPreferredBookFullModelName(names, SelectedModel);
        }

        if (!names.Contains(QualityEscalationModel, StringComparer.Ordinal))
        {
            QualityEscalationModel = PickPreferredQualityEscalationModelName(names);
        }
    }

    private string PickModelCandidate(IReadOnlyList<string> candidates, string fallback)
    {
        foreach (var c in candidates)
        {
            if (string.IsNullOrWhiteSpace(c))
            {
                continue;
            }

            if (AvailableModels.Contains(c))
            {
                return c;
            }
        }

        return fallback;
    }

    private static bool TryGetUsableModelName(GeminiModel model, out string modelName)
        => GeminiModelCatalog.TryGetTextTranslationModelName(model, out modelName);

    private static string PickPreferredModelName(IReadOnlyList<string> names)
    {
        var candidates = GeminiModelCatalog.PreferredModels;

        foreach (var candidate in candidates)
        {
            if (names.Contains(candidate, StringComparer.Ordinal))
            {
                return candidate;
            }
        }

        return names[0];
    }

    private static string PickPreferredBookFullModelName(IReadOnlyList<string> names, string primaryModel)
    {
        var candidates = GeminiModelCatalog.FullModels;

        foreach (var candidate in candidates)
        {
            if (names.Contains(candidate, StringComparer.Ordinal))
            {
                return candidate;
            }
        }

        return primaryModel;
    }

    private static string PickPreferredQualityEscalationModelName(IReadOnlyList<string> names)
    {
        var candidates = GeminiModelCatalog.FullModels;

        foreach (var candidate in candidates)
        {
            if (names.Contains(candidate, StringComparer.Ordinal))
            {
                return candidate;
            }
        }

        return names[0];
    }

    [RelayCommand(CanExecute = nameof(CanEstimateCost))]
    private async Task EstimateCostAsync()
    {
        if (!CanEstimateCost()) return;
        if (!TryGetCostEstimateContext(out var db, out var apiKey))
        {
            return;
        }

        if (!TryGetEstimateScope(out var includeCompletedItems))
        {
            return;
        }

        if (!TryGetEstimateSampleOption(out var runSample))
        {
            return;
        }

        await RunProjectOperationAsync("비용 추정", async token =>
        {
            var estimateRequest = await BuildCostEstimateRequestAsync(apiKey, includeCompletedItems, runSample, token);
            token.ThrowIfCancellationRequested();
            await RunCostEstimateAsync(db, estimateRequest, token);
        });
    }

    private bool CanEstimateCost() => IsProjectLoaded && !IsTranslating && IsWorkspaceInteractive;

    private bool TryGetCostEstimateContext(out ProjectDb db, out string apiKey)
    {
        var projectDb = _projectState.Db;
        if (projectDb == null || !_projectState.HasSource)
        {
            db = null!;
            apiKey = "";
            return false;
        }

        db = projectDb;
        return TryGetApiKey("비용을 추정하려면", out apiKey, "확인하고 비용 추정", EstimateCostCommand);
    }

    private bool TryGetEstimateScope(out bool includeCompletedItems)
    {
        var choice = _uiInteractionService.ShowMessage(
            "비용을 어떤 범위로 추정할까요?\n\n- 예: 전체 항목(이미 번역된 항목 포함)\n- 아니요: 남은 항목(대기·오류)\n- 취소: 추정하지 않음",
            "비용 추정",
            UiMessageBoxButton.YesNoCancel,
            UiMessageBoxImage.Question
        );
        if (choice == UiMessageBoxResult.Cancel)
        {
            includeCompletedItems = false;
            return false;
        }

        includeCompletedItems = choice == UiMessageBoxResult.Yes;
        return true;
    }

    private bool TryGetEstimateSampleOption(out bool runSample)
    {
        var choice = _uiInteractionService.ShowMessage(
            "출력 토큰 추정을 위해 소량의 샘플 번역을 실행할까요?\n\n- 예: 더 정확한 출력/비용 추정 (소량의 API 비용 발생)\n- 아니요: 빠른 추정 (출력 토큰은 범위로만 표시)\n\n※ 대용량 프로젝트에서는 '예'가 오래 걸릴 수 있습니다.",
            "비용 추정",
            UiMessageBoxButton.YesNoCancel,
            UiMessageBoxImage.Question,
            UiMessageBoxResult.No
        );
        if (choice == UiMessageBoxResult.Cancel)
        {
            runSample = false;
            return false;
        }

        runSample = choice == UiMessageBoxResult.Yes;
        return true;
    }

    private async Task<TranslationCostEstimateRequest> BuildCostEstimateRequestAsync(
        string apiKey,
        bool includeCompletedItems,
        bool runSample,
        CancellationToken cancellationToken
    )
    {
        var systemPrompt = BuildSystemPrompt();
        var batchSize = TranslationLimits.BatchSize(BatchSize);
        var maxChars = TranslationLimits.MaxChars(MaxCharsPerBatch);

        var selectedModel = SelectedModel.Trim();
        var maxOut = ComputeMaxOutputTokens(selectedModel);

        return new TranslationCostEstimateRequest(
            ApiKey: apiKey,
            ModelName: selectedModel,
            SourceLang: SourceLang.Trim(),
            TargetLang: TargetLang.Trim(),
            SystemPrompt: systemPrompt,
            BatchSize: batchSize,
            MaxChars: maxChars,
            MaxOutputTokens: maxOut,
            RunSampleToEstimateOutputTokens: runSample,
            IncludeCompletedItems: includeCompletedItems,
            GlobalGlossary: await TryLoadGlobalGlossaryAsync(cancellationToken),
            KeepSkyrimTagsRaw: KeepSkyrimTagsRaw,
            GameStrings: await TryLoadGameStringsAsync(cancellationToken)
        );
    }

    private async Task RunCostEstimateAsync(ProjectDb db, TranslationCostEstimateRequest estimateRequest, CancellationToken cancellationToken)
    {
        StatusMessage = "토큰/비용을 추정하는 중...";
        try
        {
            var estimator = new TranslationCostEstimator(db, _geminiClient);
            // Masking and the glossary run before the first network call, and SQLite's async calls finish
            // synchronously, so on the UI thread the window froze for seconds on a large project.
            var estimate = await Task.Run(() => estimator.EstimateAsync(estimateRequest, cancellationToken), cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            _uiInteractionService.ShowMessage(
                estimate.ToHumanReadableString(),
                "비용 추정",
                UiMessageBoxButton.Ok,
                UiMessageBoxImage.Information
            );
            LastCostEstimateSummary = BuildCostSummaryLine(estimate, estimateRequest.ModelName);
            StatusMessage = "비용 추정이 완료되었습니다.";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            SetUserFacingError("비용 추정", ex);
        }
    }

    [RelayCommand(CanExecute = nameof(CanFixMagDurPlaceholders))]
    private async Task FixMagDurPlaceholdersAsync()
    {
        var db = _projectState.Db;
        if (db == null)
        {
            return;
        }

        // The fix rewrites row text with its current status; a typed edit is saved as edited first.
        if (!await TryCommitPendingDestEditsAsync())
        {
            return;
        }

        var targetLang = TargetLang;
        await RewriteFinishedRowsAsync(db, "태그 교정", "플레이스홀더(<mag>/<dur>) 검수·교정 중...", "교정 완료",
            row => MagDurPlaceholderFixer.Fix(row.Source, row.Dest, targetLang));
    }

    private bool CanFixMagDurPlaceholders() => IsProjectLoaded && !IsTranslating;

    [RelayCommand(CanExecute = nameof(CanReapplyPostEdits))]
    private async Task ReapplyPostEditsAsync()
    {
        var db = _projectState.Db;
        if (db == null)
        {
            return;
        }

        // Same as FixMagDurPlaceholdersAsync: save a typed edit as edited before rewriting row text.
        if (!await TryCommitPendingDestEditsAsync())
        {
            return;
        }

        var targetLang = TargetLang;
        var templateFixer = EnableTemplateFixer;
        await RewriteFinishedRowsAsync(db, "후처리 재적용", "후처리(플레이스홀더/단위/조사) 재적용 중...", "후처리 재적용 완료",
            row => string.IsNullOrWhiteSpace(row.Dest) ? row.Dest : TranslationPostEdits.Apply(targetLang, row.Source, row.Dest, templateFixer));
    }

    /// <summary>
    /// Rewrites the text of finished rows. Both tools used to rewrite rows a person had corrected (직접 수정) without
    /// asking, and kept the 직접 수정 status on machine-changed text. When such rows would change, the user now
    /// chooses whether to include them. The rewrite runs off the UI thread on a snapshot of the rows.
    /// </summary>
    internal Task RewriteFinishedRowsAsync(ProjectDb db, string operation, string progressMessage, string doneMessage,
        Func<(string Source, string Dest), string> rewrite)
        => _rowRewrite = RewriteRowsAsync(db, operation, progressMessage, doneMessage, rewrite);

    private async Task RewriteRowsAsync(ProjectDb db, string operation, string progressMessage, string doneMessage,
        Func<(string Source, string Dest), string> rewrite)
    {
        StatusMessage = progressMessage;
        try
        {
            var rows = Entries
                .Where(vm => vm.Status is StringEntryStatus.Done or StringEntryStatus.Edited)
                .Select(vm => (Row: vm, Source: vm.SourceText ?? "", Dest: vm.DestText ?? "", vm.Status))
                .ToList();
            var computed = await Task.Run(() => rows
                .Select(r => (r.Row, Fixed: rewrite((r.Source, r.Dest)), r.Dest, r.Status))
                .Where(c => !string.Equals(c.Fixed, c.Dest, StringComparison.Ordinal))
                .ToList());

            // The fixes were computed from a snapshot; a row edited or re-translated meanwhile keeps its new text.
            var changes = computed
                .Where(c => c.Row.Status == c.Status && string.Equals(c.Row.DestText ?? "", c.Dest, StringComparison.Ordinal))
                .Select(c => (c.Row, c.Fixed, c.Dest))
                .ToList();
            var changedMeanwhile = computed.Count - changes.Count;

            var edited = changes.Count(c => c.Row.Status == StringEntryStatus.Edited);
            if (edited > 0)
            {
                var answer = _uiInteractionService.ShowMessage(
                    $"바뀌는 행: 완료 {changes.Count - edited}개, 직접 수정 {edited}개.\n\n"
                    + "직접 수정한 행도 바꿀까요?\n\n"
                    + "- 예: 직접 수정한 행도 바꾸기\n"
                    + "- 아니요: 완료 행만 바꾸기\n"
                    + "- 취소: 아무것도 바꾸지 않기",
                    operation,
                    UiMessageBoxButton.YesNoCancel,
                    UiMessageBoxImage.Question,
                    UiMessageBoxResult.No
                );
                if (answer is not (UiMessageBoxResult.Yes or UiMessageBoxResult.No))
                {
                    StatusMessage = $"{operation}을 취소했습니다.";
                    return;
                }

                if (answer == UiMessageBoxResult.No)
                {
                    changes = changes.Where(c => c.Row.Status != StringEntryStatus.Edited).ToList();
                }
            }

            var updates = changes.Select(c => (c.Row.Id, c.Fixed, c.Row.Status, c.Row.ErrorMessage)).ToList();
            // The project TM is written after the rows: when it fails, they have changed and the list here has not.
            if (updates.Count > 0) SavedFilePath = null;
            await db.UpdateStringTranslationsAsync(updates, CancellationToken.None);
            foreach (var (row, fixedText, _) in changes)
            {
                row.DestText = fixedText;
            }

            try
            {
                await RecheckLqaRowsAsync(changes.Select(c => c.Row).ToList());
            }
            catch (Exception ex)
            {
                AppLog.Write($"WARN 바꾼 행을 다시 검사하지 못했습니다: {ex.Message}");
            }

            StatusMessage = (updates.Count == 0 ? "교정할 항목이 없습니다." : $"{doneMessage}: {updates.Count}개 항목을 수정했습니다.")
                + (changedMeanwhile == 0 ? "" : $" 작업 중에 바뀐 {changedMeanwhile}개 행은 건너뛰었습니다.");
        }
        catch (Exception ex)
        {
            SetUserFacingError(operation, ex);
        }
    }

    private bool CanReapplyPostEdits() => IsProjectLoaded && !IsTranslating;

    [RelayCommand(CanExecute = nameof(CanImportFranchiseTranslationMemory))]
    private async Task ImportFranchiseTranslationMemoryAsync()
    {
        if (await _globalTranslationMemoryService.TryGetDbAsync(CancellationToken.None) == null)
        {
            StatusMessage = "시리즈 TM DB를 초기화하지 못했습니다.";
            return;
        }

        var filePath = _uiInteractionService.ShowOpenFileDialog(
            new OpenFileDialogRequest(
                Filter: "TSV files (*.tsv)|*.tsv|All files (*.*)|*.*",
                Title: "시리즈 TM 가져오기 (TSV: 원문<탭>번역문)"
            )
        );
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        await ImportFranchiseTranslationMemoryFromTsvPathAsync(filePath, reloadAfterImport: false);
    }

    private bool CanImportFranchiseTranslationMemory() => !IsTranslating;

    private static string BuildCostSummaryLine(TranslationCostEstimate estimate, string selectedModel)
    {
        if (estimate.CostEstimates.Count == 0)
        {
            return "";
        }

        var model = estimate.CostEstimates.FirstOrDefault(c => string.Equals(c.ModelName, selectedModel, StringComparison.OrdinalIgnoreCase))
                    ?? estimate.CostEstimates[0];

        return $"{estimate.ScopeLabel} · {model.ModelName} · 추정 ${model.TotalCostUsdLowWithPromptCache:0.###}~${model.TotalCostUsdHighWithPromptCache:0.###} (프롬프트 캐시)";
    }
}
