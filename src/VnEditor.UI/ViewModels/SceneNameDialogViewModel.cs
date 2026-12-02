using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Text;

namespace VnEditor.UI.ViewModels;

/// <summary>
/// Gestisce l'inserimento del nome per la creazione o rinomina di una scena.
/// Espone la validazione del campo e restituisce il nome confermato
/// oppure null in caso di annullamento, senza modificare il progetto.
/// </summary>
public sealed partial class SceneNameDialogViewModel : ViewModelBase
{
    /// <summary>
    /// Nome inserito dall'utente nel campo di testo.
    /// Quando cambia, si aggiornano il messaggio di validazione
    /// e lo stato del comando di conferma.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ValidationMessage))]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    private string _sceneName = string.Empty;

    /// <summary>
    /// Crea il view model della finestra di inserimento nome.
    /// </summary>
    /// <param name="title">Titolo della finestra.</param>
    /// <param name="confirmationText">Testo del pulsante di conferma.</param>
    /// <param name="initialName">Nome precompilato nel campo. Vuoto per default.</param>
    /// <exception cref="ArgumentException"><paramref name="title"/> o <paramref name="confirmationText"/> è null, vuoto o composto solo da spazi.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="initialName"/> è null.</exception>
    public SceneNameDialogViewModel(string title, string confirmationText, string initialName = "")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(confirmationText);
        ArgumentNullException.ThrowIfNull(initialName);

        Title = title;
        ConfirmationText = confirmationText;
        this._sceneName = initialName;
    }
    /// <summary>Titolo della finestra.</summary>
    public string Title { get; }

    /// <summary>Testo del pulsante di conferma.</summary>
    public string ConfirmationText { get; }

    /// <summary>
    /// Messaggio mostrato sotto il campo quando il nome non è valido.
    /// È una stringa vuota se il nome è valido.
    /// </summary>
    public string ValidationMessage =>
        CanConfirm() ? string.Empty : "Enter a scene name.";

    /// <summary>
    /// Richiede la chiusura della finestra.
    /// Il parametro è il nome confermato (senza spazi iniziali e finali),
    /// oppure null se l'utente ha annullato.
    /// </summary>
    public event Action<string?>? CloseRequested;

    /// <summary>
    /// Conferma il nome e chiude la finestra.
    /// Disponibile solo se il nome non è vuoto.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanConfirm))]
    private void Confirm()
    {
        if (!CanConfirm())
            return;

        CloseRequested?.Invoke(SceneName.Trim());
    }

    /// <summary>
    /// Annulla l'operazione e chiude la finestra senza nome.
    /// </summary>
    [RelayCommand]
    private void Cancel()
    {
        CloseRequested?.Invoke(null);
    }

    /// <summary>
    /// Indica se il nome inserito è valido, cioè non vuoto e non composto solo da spazi.
    /// </summary>
    private bool CanConfirm()
    {
        return !string.IsNullOrWhiteSpace(SceneName);
    }
}
