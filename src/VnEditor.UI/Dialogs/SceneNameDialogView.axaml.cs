using System;
using Avalonia.Controls;
using VnEditor.UI.ViewModels;

namespace VnEditor.UI.Views.Dialogs;

/// <summary>
/// Collega il risultato del ViewModel alla chiusura del dialogo del nome.
/// Imposta il focus iniziale, seleziona il testo e rimuove la sottoscrizione
/// agli eventi quando la finestra viene chiusa.
/// </summary>
public partial class SceneNameDialogView : Window
{
    private readonly SceneNameDialogViewModel _viewModel;

    /// <summary>
    /// Crea la finestra e la collega al view model.
    /// Si sottoscrive a <c>CloseRequested</c> per chiudersi quando richiesto.
    /// </summary>
    /// <param name="viewModel">View model che gestisce nome e comandi.</param>
    /// <exception cref="ArgumentNullException"><paramref name="viewModel"/> è null.</exception>
    public SceneNameDialogView(SceneNameDialogViewModel viewModel)
    {
        ArgumentNullException.ThrowIfNull(viewModel);

        this._viewModel = viewModel;

        InitializeComponent();
        DataContext = viewModel;

        this._viewModel.CloseRequested += OnCloseRequested;
    }

    /// <summary>
    /// All'apertura mette il focus sul campo del nome e ne seleziona il testo,
    /// così l'utente può scrivere subito (o sostituire il nome precompilato).
    /// </summary>
    protected override void OnOpened(EventArgs eventArgs)
    {
        base.OnOpened(eventArgs);

        SceneNameTextBox.Focus();
        SceneNameTextBox.SelectAll();
    }

    /// <summary>
    /// Alla chiusura annulla la sottoscrizione a <c>CloseRequested</c>,
    /// per evitare riferimenti rimasti attaccati al view model.
    /// </summary>
    protected override void OnClosed(EventArgs eventArgs)
    {
        this._viewModel.CloseRequested -= OnCloseRequested;

        base.OnClosed(eventArgs);
    }

    /// <summary>
    /// Chiude la finestra restituendo il nome confermato,
    /// o null se l'utente ha annullato.
    /// </summary>
    private void OnCloseRequested(string? name)
    {
        Close(name);
    }
}