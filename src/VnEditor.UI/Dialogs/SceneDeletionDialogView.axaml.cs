using System;
using Avalonia.Controls;
using VnEditor.UI.ViewModels;

namespace VnEditor.UI.Views.Dialogs;

/// <summary>
/// Collega la decisione del ViewModel alla chiusura del dialogo
/// di eliminazione della scena.
/// Rimuove la sottoscrizione agli eventi quando la finestra viene chiusa,
/// senza eseguire modifiche sul progetto.
/// </summary>
public partial class SceneDeletionDialogView : Window
{
    private readonly SceneDeletionDialogViewModel _viewModel;

    /// <summary>
    /// Crea la finestra e la collega al view model.
    /// Si sottoscrive a <c>CloseRequested</c> per chiudersi quando richiesto.
    /// </summary>
    /// <param name="viewModel">View model con i dati e i comandi dell'eliminazione.</param>
    /// <exception cref="ArgumentNullException"><paramref name="viewModel"/> è null.</exception>
    public SceneDeletionDialogView(SceneDeletionDialogViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        _viewModel = viewModel;

        InitializeComponent();
        DataContext = viewModel;

        _viewModel.CloseRequested += OnCloseRequested;
    }

    /// <summary>
    /// Alla chiusura annulla la sottoscrizione a <c>CloseRequested</c>,
    /// per evitare riferimenti rimasti attaccati al view model.
    /// </summary>
    protected override void OnClosed(EventArgs eventArgs)
    {
        _viewModel.CloseRequested -= OnCloseRequested;

        base.OnClosed(eventArgs);
    }

    /// <summary>
    /// Chiude la finestra restituendo la decisione dell'utente:
    /// <c>true</c> se ha confermato l'eliminazione, <c>false</c> se ha annullato.
    /// </summary>
    private void OnCloseRequested(bool confirmed)
    {
        Close(confirmed);
    }
}