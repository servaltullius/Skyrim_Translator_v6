using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using XTranslatorAi.App.ViewModels;

namespace XTranslatorAi.App.Views;

public partial class ApiKeyPanel : UserControl
{
    private ApiKeyEntryViewModel? _entry;

    public ApiKeyPanel()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Follow(DataContext as ApiKeyEntryViewModel);
    }

    private void Follow(ApiKeyEntryViewModel? entry)
    {
        if (_entry != null)
        {
            _entry.Asked -= OnAsked;
            _entry.PropertyChanged -= OnEntryPropertyChanged;
        }

        _entry = entry;
        if (_entry != null)
        {
            _entry.Asked += OnAsked;
            _entry.PropertyChanged += OnEntryPropertyChanged;
        }
    }

    // The panel becomes visible with the next layout; a hidden field does not take the focus.
    private void OnAsked(object? sender, EventArgs e)
        => Dispatcher.BeginInvoke(DispatcherPriority.Input, () => KeyBox.Focus());

    // A PasswordBox cannot be bound: the typed key goes to the view model, and a cleared one comes back.
    private void OnEntryPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ApiKeyEntryViewModel.Key) && _entry != null && KeyBox.Password != _entry.Key)
        {
            KeyBox.Password = _entry.Key;
        }
    }

    private void OnPasswordChanged(object sender, RoutedEventArgs e)
    {
        if (_entry != null) _entry.Key = KeyBox.Password;
    }
}
