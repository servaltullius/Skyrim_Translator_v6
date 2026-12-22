using XTranslatorAi.Core.Text;

namespace XTranslatorAi.App.ViewModels;

public sealed record GlossaryLookupResultViewModel(
    string Scope,
    string Category,
    string SourceTerm,
    string TargetTerm,
    bool Enabled,
    GlossaryMatchMode MatchMode,
    GlossaryForceMode ForceMode,
    int Priority,
    string Note
) : ICopiedRow
{
    public string CopyText => ICopiedRow.Line(Scope, Category, SourceTerm, TargetTerm, Priority, Note);

    /// <summary>The rest of the entry, under the pointer: the editor's list shows the two words and where they are from.</summary>
    public string Details
    {
        get
        {
            var details = $"{SourceTerm} = {TargetTerm}\n{Scope} 용어집";
            if (Category.Length > 0) details += $", {Category}";
            details += $", 우선순위 {Priority}";
            if (Note.Length > 0) details += $"\n{Note}";
            return details + "\n누르면 번역문의 커서 자리에 넣습니다.";
        }
    }
}
