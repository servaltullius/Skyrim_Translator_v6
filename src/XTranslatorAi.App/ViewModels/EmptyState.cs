using System.Windows.Input;

namespace XTranslatorAi.App.ViewModels;

/// <summary>What stands in a list with nothing in it: why, and what to do next.</summary>
public sealed record EmptyState(string Title, string Detail, string? ActionText = null, ICommand? Action = null)
{
    public bool HasAction => Action != null;
}
