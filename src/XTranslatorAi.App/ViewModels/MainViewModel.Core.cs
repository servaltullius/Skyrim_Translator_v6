using System;
using System.Linq;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Data;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using XTranslatorAi.App.Collections;
using XTranslatorAi.App.Services;
using XTranslatorAi.App.ViewModels.Tabs;
using XTranslatorAi.Core.Data;
using XTranslatorAi.Core.Models;
using XTranslatorAi.Core.Translation;
using XTranslatorAi.Core.Xml;

namespace XTranslatorAi.App.ViewModels;

public partial class MainViewModel : ObservableObject, ITranslationRunnerStatusPort, ITranslationRunnerFlowControlPort, ITranslationRunnerFailoverPort, IStringsTabHost, ICompareTabHost, IProjectGlossaryTabHost, IGlobalGlossaryTabHost, IGlobalTranslationMemoryTabHost, IPromptTabHost, IProjectContextTabHost, IApiLogsTabHost, ILqaTabHost, IEntryEditorHost
{
    private readonly HttpClient _httpClient;
    private readonly GeminiClient _geminiClient;
    private readonly Dictionary<string, GeminiModel> _modelInfoByName = new(StringComparer.Ordinal);
    private readonly AppSettingsStore _appSettings;
    private bool _isUpdatingTranslationPreferences = true;
    private readonly ApiCallLogService _apiCallLogService;
    private readonly SystemPromptBuilder _systemPromptBuilder;
    private readonly IUiInteractionService _uiInteractionService;
    private readonly BundledFranchiseTmSeedService _bundledFranchiseTmSeedService;
    private readonly GlobalProjectDbService _globalProjectDbService;
    private readonly ProjectGlossaryService _projectGlossaryService;
    private readonly GlobalGlossaryService _globalGlossaryService;
    private readonly FranchiseTranslationMemoryService _globalTranslationMemoryService;
    private readonly ProjectWorkspaceService _projectWorkspaceService;
    private readonly TranslationRunnerService _translationRunnerService;
    private readonly CompareTranslationService _compareTranslationService;

    private readonly ProjectState _projectState = new();
    private readonly TranslationOperation _translationOperation = new();
    private long _rowUpdateGeneration;
    private bool _isSwitchingProject;
    private TaskCompletionSource<bool>? _resumeTcs;

    private readonly ConcurrentQueue<RowUpdate> _rowUpdates = new();
    private int _rowUpdatePumpScheduled;
    private DispatcherTimer? _rowUpdateTimer;
    private readonly HashSet<long> _inProgressSinceTranslationStart = new();

    // Rows a run saved or failed, checked again by the quality check when it ends.
    private readonly HashSet<long> _changedSinceTranslationStart = new();

    public ObservableRangeCollection<StringEntryViewModel> Entries => _projectState.Entries;
    public ICollectionView EntriesView { get; }
    public ObservableRangeCollection<GlossaryEntryViewModel> Glossary { get; } = new();
    public ICollectionView GlossaryView { get; }
    public ObservableRangeCollection<string> GlossaryCategoryFilterValues { get; } = new();
    public ObservableRangeCollection<GlossaryEntryViewModel> GlobalGlossary { get; } = new();
    public ICollectionView GlobalGlossaryView { get; }
    public ObservableRangeCollection<string> GlobalGlossaryCategoryFilterValues { get; } = new();
    public ObservableRangeCollection<TranslationMemoryEntryViewModel> FranchiseTranslationMemory { get; } = new();
    public ICollectionView FranchiseTranslationMemoryView { get; }
    public ObservableRangeCollection<GlossaryLookupResultViewModel> GlossaryLookupResults { get; } = new();
    public ICollectionView GlossaryLookupResultsView { get; }
    public ObservableRangeCollection<ApiCallLogRow> ApiCallLogs => _apiCallLogService.Rows;
    public ObservableRangeCollection<LqaIssueViewModel> LqaIssues { get; } = new();
    public ICollectionView LqaIssuesView { get; }

    public ObservableRangeCollection<SavedApiKeyViewModel> SavedApiKeys { get; } = new();

    public ObservableRangeCollection<string> AvailableModels { get; } = new();

    public MainViewModel(HttpClient httpClient, MainViewModelServices services)
    {
        _httpClient = httpClient;
        _appSettings = services.AppSettings;
        _apiCallLogService = services.ApiCallLogService;
        _systemPromptBuilder = services.SystemPromptBuilder;
        _uiInteractionService = services.UiInteractionService;
        _bundledFranchiseTmSeedService = services.BundledFranchiseTmSeedService;
        _globalProjectDbService = services.GlobalProjectDbService;
        _projectGlossaryService = services.ProjectGlossaryService;
        _globalGlossaryService = services.GlobalGlossaryService;
        _globalTranslationMemoryService = services.FranchiseTranslationMemoryService;
        _projectWorkspaceService = services.ProjectWorkspaceService;
        _translationRunnerService = services.TranslationRunnerService;
        _compareTranslationService = services.CompareTranslationService;
        _gameStringService = services.GameStringService;

        // Long book texts on some models (e.g., Gemini 3 preview) can take several minutes per request.
        // Use a higher client timeout and rely on cancellation tokens for user-initiated Stop.
        _httpClient.Timeout = TimeSpan.FromMinutes(15);
        _geminiClient = new GeminiClient(_httpClient, new UiGeminiCallLogger(this));

        // Model availability varies by API key; use Refresh to populate the real list.
        AvailableModels.ReplaceAll(GeminiModelCatalog.PreferredModels);
        BasePromptText = EmbeddedAssets.LoadMetaPrompt(SelectedFranchise);

        var settings = _appSettings.Load();
        var settingsWarning = _appSettings.LoadWarning;
        _settingsUnreadAtStart = _appSettings.LastLoadLeftFileUnread;
        if (!string.IsNullOrWhiteSpace(settings.ApiKey))
        {
            ApiKey = settings.ApiKey.Trim();
            HasSavedApiKey = true;
        }
        LoadSavedApiKeys(settings);
        UseCustomPrompt = settings.UseCustomPrompt;
        CustomPromptText = settings.CustomPromptText ?? "";
        EnableApiKeyFailover = settings.EnableApiKeyFailover;
        EnableBookFullModelOverride = settings.EnableBookFullModelOverride;
        EnableBookBodyModelOverride = settings.EnableBookBodyModelOverride;
        if (!string.IsNullOrWhiteSpace(settings.BookFullModel))
        {
            BookFullModel = settings.BookFullModel.Trim();
        }
        EnableQualityEscalation = settings.EnableQualityEscalation;
        if (!string.IsNullOrWhiteSpace(settings.QualityEscalationModel))
        {
            QualityEscalationModel = settings.QualityEscalationModel.Trim();
        }
        EnablePromptCache = settings.EnablePromptCache;
        EnableRiskyCandidateRerank = settings.EnableRiskyCandidateRerank;
        RiskyCandidateCount = Math.Clamp(settings.RiskyCandidateCount, 2, 8);
        BatchSize = settings.BatchSize;
        MaxCharsPerBatch = settings.MaxCharsPerBatch;
        MaxParallelRequests = settings.MaxParallelRequests;
        MaxOutputTokensOverride = settings.MaxOutputTokensOverride;
        EnableRepairPass = settings.EnableRepairPass;
        SemanticRepairMode = settings.SemanticRepairMode;
        KeepSkyrimTagsRaw = settings.KeepSkyrimTagsRaw;
        EnableDialogueContextWindow = settings.EnableDialogueContextWindow;
        EnableSessionTermMemory = settings.EnableSessionTermMemory;
        UseRecStyleHints = settings.UseRecStyleHints;
        EnableTemplateFixer = settings.EnableTemplateFixer;
        EnableProjectContext = settings.EnableProjectContext;
        EnableAdaptiveOutputBudget = settings.EnableAdaptiveOutputBudget;
        EnableBookContext = settings.EnableBookContext;
        MaxRetryGenerations = settings.MaxRetryGenerations;
        MaxTotalGenerations = settings.MaxTotalGenerations;
        PluginSourceLanguage = settings.PluginSourceLanguage;
        PluginTargetLanguage = settings.PluginTargetLanguage;
        PluginSourceEncoding = settings.PluginSourceEncoding;
        PluginMetadataEncoding = settings.PluginMetadataEncoding;
        PluginTargetEncoding = settings.PluginTargetEncoding;
        PluginStringsDirectory = settings.PluginStringsDirectory;
        if (!string.IsNullOrWhiteSpace(settings.SelectedModel))
        {
            if (!AvailableModels.Contains(settings.SelectedModel)) AvailableModels.Add(settings.SelectedModel);
            SelectedModel = settings.SelectedModel;
        }

        EntriesView = CollectionViewSource.GetDefaultView(Entries);
        // Not WPF live filtering: with it every search keystroke took 3-5 s on Skyrim.esm (67,390 rows). Rows whose
        // filter result changes are handled one by one instead; see OnEntryPropertyChanged.
        EntriesView.Filter = RecordEntryFilter;
        Entries.CollectionChanged += OnEntriesCollectionChanged;
        ((System.Collections.Specialized.INotifyCollectionChanged)EntriesView).CollectionChanged += (_, _) => NotifyVisibleEntriesChanged();
        Glossary.CollectionChanged += (_, _) => QueueTermsRefresh();
        GlobalGlossary.CollectionChanged += (_, _) => QueueTermsRefresh();

        GlossaryView = CollectionViewSource.GetDefaultView(Glossary);
        GlossaryView.Filter = GlossaryFilter;
        GlossaryCategoryFilterValues.ReplaceAll(new[] { GlossaryCategoryAll, GlossaryCategoryNone });

        GlobalGlossaryView = CollectionViewSource.GetDefaultView(GlobalGlossary);
        GlobalGlossaryView.Filter = GlobalGlossaryFilter;
        GlobalGlossaryCategoryFilterValues.ReplaceAll(new[] { GlossaryCategoryAll, GlossaryCategoryNone });

        FranchiseTranslationMemoryView = CollectionViewSource.GetDefaultView(FranchiseTranslationMemory);
        FranchiseTranslationMemoryView.Filter = FranchiseTranslationMemoryFilter;

        GlossaryLookupResultsView = CollectionViewSource.GetDefaultView(GlossaryLookupResults);

        LqaIssuesView = CollectionViewSource.GetDefaultView(LqaIssues);
        LqaIssuesView.Filter = LqaIssueFilter;
        ((System.Collections.Specialized.INotifyCollectionChanged)LqaIssuesView).CollectionChanged += (_, _) => NotifyVisibleIssuesChanged();
        LqaIssues.CollectionChanged += (_, _) => RecountLqaStates();
        ShowRecentFiles((settings.RecentFiles ?? Array.Empty<string>()).Where(path => !string.IsNullOrWhiteSpace(path))
            .Take(RecentFileCount).Select(path => new RecentFile(path)).ToArray());

        StringsTab = new StringsTabViewModel(this);
        CompareTab = new CompareTabViewModel(this);
        LqaTab = new LqaTabViewModel(this);
        ProjectGlossaryTab = new ProjectGlossaryTabViewModel(this);
        GlobalGlossaryTab = new GlobalGlossaryTabViewModel(this);
        FranchiseTranslationMemoryTab = new GlobalTranslationMemoryTabViewModel(this);
        PromptTab = new PromptTabViewModel(this);
        ProjectContextTab = new ProjectContextTabViewModel(this);
        ApiLogsTab = new ApiLogsTabViewModel(this);
        ApiKeyEntry = new ApiKeyEntryViewModel(new(_geminiClient.ListModelsAsync, KeepApiKey, _uiInteractionService.TryOpenWebPage));
        NewRelease = CreateNewRelease(settings);

        RefreshPromptLint();
        if (settingsWarning != null)
        {
            // Settings, including the API keys, may look missing; say why instead of starting silently from defaults.
            StatusMessage = settingsWarning;
        }

        _isUpdatingTranslationPreferences = false;
        PropertyChanged += SaveChangedTranslationPreference;
        _ = RefreshGameStringStatusAsync();
    }

    private void LoadSavedApiKeys(AppSettings settings)
    {
        SavedApiKeys.Clear();

        if (settings.ApiKeys is { Length: > 0 })
        {
            foreach (var k in settings.ApiKeys)
            {
                if (k == null || string.IsNullOrWhiteSpace(k.ApiKey))
                {
                    continue;
                }

                SavedApiKeys.Add(
                    new SavedApiKeyViewModel
                    {
                        Name = k.Name?.Trim() ?? "",
                        ApiKey = k.ApiKey.Trim(),
                    }
                );
            }
        }

        if (HasApiKey)
        {
            // Settings from before the list, or from a key typed without a name, hold the current key alone. Outside
            // the list it could be neither seen nor deleted.
            var current = FindSavedApiKey(ApiKey);
            if (current == null)
            {
                current = new SavedApiKeyViewModel { Name = GenerateDefaultSavedKeyName(), ApiKey = ApiKey };
                SavedApiKeys.Add(current);
            }

            SelectedSavedApiKey = current;
        }

        if (SavedApiKeys.Count > 0)
        {
            HasSavedApiKey = true;
        }
    }

    public double ProgressRatio => TotalCount == 0 ? 0 : (double)DoneCount / TotalCount;

    partial void OnDoneCountChanged(int value) => OnPropertyChanged(nameof(ProgressRatio));
    partial void OnTotalCountChanged(int value) => OnPropertyChanged(nameof(ProgressRatio));

    partial void OnRiskyCandidateCountChanged(int value)
    {
        var clamped = Math.Clamp(value, 2, 8);
        if (clamped != value)
        {
            RiskyCandidateCount = clamped;
            return;
        }
    }

    partial void OnMaxRetryGenerationsChanged(int value)
    {
        var clamped = Math.Clamp(value, 0, 100);
        if (clamped != value) MaxRetryGenerations = clamped;
    }

    partial void OnMaxTotalGenerationsChanged(int value)
    {
        if (value < 0) MaxTotalGenerations = 0;
    }

    // The game series picks the global DB behind 전체 용어집 and 시리즈 TM. A run keeps the glossary, TM and
    // prompt it started with, and global glossary edits saved during the run would go to whichever game is
    // selected, so the selector is disabled while translating and a change that still arrives is undone.
    public bool CanChangeFranchise => !IsTranslating;

    private bool _isRevertingFranchise;
    private Task _franchiseReload = Task.CompletedTask;

    partial void OnSelectedFranchiseChanged(BethesdaFranchise oldValue, BethesdaFranchise newValue)
    {
        if (_isRevertingFranchise)
        {
            return;
        }

        if (IsTranslating)
        {
            RevertFranchise(oldValue);
            StatusMessage = "번역 중에는 게임 시리즈를 바꿀 수 없습니다. 번역을 중지한 뒤 바꾸세요.";
            return;
        }

        if (_projectState.PluginDocument != null)
        {
            _globalProjectDbService.SelectedFranchise = BethesdaFranchise.ElderScrolls;
            BasePromptText = EmbeddedAssets.LoadMetaPrompt(BethesdaFranchise.ElderScrolls);
            if (newValue != BethesdaFranchise.ElderScrolls) SelectedFranchise = BethesdaFranchise.ElderScrolls;
            return;
        }

        // Opening a project sets its game and reloads both lists itself.
        if (!_isSwitchingProject && !ConfirmDiscardGlobalListEdits())
        {
            RevertFranchise(oldValue);
            StatusMessage = "게임 시리즈를 바꾸지 않았습니다. 전체 용어집·시리즈 TM 수정을 먼저 저장하세요.";
            return;
        }

        _globalProjectDbService.SelectedFranchise = newValue;

        try
        {
            BasePromptText = EmbeddedAssets.LoadMetaPrompt(newValue);
        }
        catch
        {
            BasePromptText = EmbeddedAssets.LoadMetaPrompt(BethesdaFranchise.ElderScrolls);
        }

        if (_isSwitchingProject)
        {
            return;
        }

        // Also without a project: the series TM tab works without one, and rows of the previous game left in
        // either list would send their Ids to the new game's DB on save or delete.
        _franchiseReload = ReloadAfterFranchiseChangeAsync();
    }

    private void RevertFranchise(BethesdaFranchise previous)
    {
        _isRevertingFranchise = true;
        try
        {
            SelectedFranchise = previous;
        }
        finally
        {
            _isRevertingFranchise = false;
        }
    }

    /// <summary>
    /// Unsaved grid edits belong to the game they were loaded from; switching reloads both lists and drops them.
    /// Asks first instead of discarding them silently, and never saves them into the other game's DB.
    /// </summary>
    private bool ConfirmDiscardGlobalListEdits()
    {
        var dirty = GlobalGlossary.Count(g => g.IsDirty) + FranchiseTranslationMemory.Count(e => e.IsDirty);
        if (dirty == 0)
        {
            return true;
        }

        return _uiInteractionService.ShowMessage(
            $"저장하지 않은 전체 용어집·시리즈 TM 수정이 {dirty}개 있습니다.\n\n"
            + "게임 시리즈를 바꾸면 새 게임의 목록을 불러오므로 이 수정은 버려집니다. 바꿀까요?",
            "게임 시리즈 변경",
            UiMessageBoxButton.YesNo,
            UiMessageBoxImage.Warning,
            UiMessageBoxResult.No
        ) == UiMessageBoxResult.Yes;
    }

    private async Task ReloadAfterFranchiseChangeAsync()
    {
        try
        {
            try
            {
                await SaveProjectInfoAsync();
            }
            catch
            {
                // best-effort
            }

            await ReloadGlobalGlossaryAsync();
            await ReloadFranchiseTranslationMemoryAsync();
            StatusMessage = "게임 시리즈를 바꿨습니다.";
        }
        catch (Exception ex)
        {
            SetUserFacingError("게임 시리즈 전환", ex);
        }
    }

    private void SaveChangedTranslationPreference(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is
            nameof(EnableApiKeyFailover)
            or nameof(EnableBookFullModelOverride)
            or nameof(EnableBookBodyModelOverride)
            or nameof(BookFullModel)
            or nameof(EnablePromptCache)
            or nameof(EnableQualityEscalation)
            or nameof(QualityEscalationModel)
            or nameof(EnableRiskyCandidateRerank)
            or nameof(RiskyCandidateCount)
            or nameof(SelectedModel)
            or nameof(BatchSize)
            or nameof(MaxCharsPerBatch)
            or nameof(MaxParallelRequests)
            or nameof(MaxOutputTokensOverride)
            or nameof(EnableRepairPass)
            or nameof(SemanticRepairMode)
            or nameof(KeepSkyrimTagsRaw)
            or nameof(EnableDialogueContextWindow)
            or nameof(EnableSessionTermMemory)
            or nameof(UseRecStyleHints)
            or nameof(EnableTemplateFixer)
            or nameof(EnableProjectContext)
            or nameof(EnableAdaptiveOutputBudget)
            or nameof(EnableBookContext)
            or nameof(MaxRetryGenerations)
            or nameof(MaxTotalGenerations)
            or nameof(PluginSourceLanguage)
            or nameof(PluginTargetLanguage)
            or nameof(PluginSourceEncoding)
            or nameof(PluginMetadataEncoding)
            or nameof(PluginTargetEncoding)
            or nameof(PluginStringsDirectory)
            // Restored on the next start; it was never saved, so a restart translated without it.
            or nameof(UseCustomPrompt)
            or nameof(CustomPromptText))
        {
            SaveTranslationPreferences();
        }
    }

    // The window started from defaults because settings.json could not be read. Saving later, once the file reads again,
    // wrote those defaults over it and kept only keys added in this session, so nothing is saved until a restart.
    private bool _settingsUnreadAtStart;

    /// <summary>
    /// The settings as the window shows them now: what is saved, and what 번역 시작 runs with (TranslationRunRequests), so
    /// the run and the next start of the app see the same values.
    /// </summary>
    private AppSettings WithTranslationPreferences(AppSettings settings) => settings with
    {
        EnableApiKeyFailover = EnableApiKeyFailover,
        EnableBookFullModelOverride = EnableBookFullModelOverride,
        EnableBookBodyModelOverride = EnableBookBodyModelOverride,
        BookFullModel = string.IsNullOrWhiteSpace(BookFullModel) ? null : BookFullModel.Trim(),
        EnablePromptCache = EnablePromptCache,
        EnableQualityEscalation = EnableQualityEscalation,
        QualityEscalationModel = string.IsNullOrWhiteSpace(QualityEscalationModel) ? null : QualityEscalationModel.Trim(),
        EnableRiskyCandidateRerank = EnableRiskyCandidateRerank,
        RiskyCandidateCount = Math.Clamp(RiskyCandidateCount, 2, 8),
        SelectedModel = SelectedModel,
        BatchSize = BatchSize,
        MaxCharsPerBatch = MaxCharsPerBatch,
        MaxParallelRequests = MaxParallelRequests,
        MaxOutputTokensOverride = MaxOutputTokensOverride,
        EnableRepairPass = EnableRepairPass,
        SemanticRepairMode = SemanticRepairMode,
        KeepSkyrimTagsRaw = KeepSkyrimTagsRaw,
        EnableDialogueContextWindow = EnableDialogueContextWindow,
        EnableSessionTermMemory = EnableSessionTermMemory,
        UseRecStyleHints = UseRecStyleHints,
        EnableTemplateFixer = EnableTemplateFixer,
        EnableProjectContext = EnableProjectContext,
        EnableAdaptiveOutputBudget = EnableAdaptiveOutputBudget,
        EnableBookContext = EnableBookContext,
        MaxRetryGenerations = MaxRetryGenerations,
        MaxTotalGenerations = MaxTotalGenerations,
        PluginSourceLanguage = PluginSourceLanguage,
        PluginTargetLanguage = PluginTargetLanguage,
        PluginSourceEncoding = PluginSourceEncoding,
        PluginMetadataEncoding = PluginMetadataEncoding,
        PluginTargetEncoding = PluginTargetEncoding,
        PluginStringsDirectory = PluginStringsDirectory,
        UseCustomPrompt = UseCustomPrompt,
        CustomPromptText = CustomPromptText,
    };

    private void SaveTranslationPreferences()
    {
        if (_isUpdatingTranslationPreferences || _settingsUnreadAtStart) return;
        try
        {
            _appSettings.Save(WithTranslationPreferences(_appSettings.Load()));
        }
        catch
        {
            // ignore
        }
    }

    /// <summary>Keeps what the window remembers besides the translation's settings; false when it could not be saved.</summary>
    private bool KeepInSettings(string what, Func<AppSettings, AppSettings> change)
    {
        if (_settingsUnreadAtStart) return false;
        try
        {
            _appSettings.Save(change(_appSettings.Load()));
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Write($"WARN 저장하지 못했습니다({what}): {ex.Message}");
            return false;
        }
    }
}
