using System;
using System.Collections.Generic;
using System.Text;
using VnEditor.AppService.Interaction;
using VnEditor.AppService.Scenes;

namespace VnEditor.UI.Scenes;
/// <summary>
/// Presenta gli esiti rifiutati delle modifiche alle scene
/// attraverso messaggi comprensibili in inglese.
/// Ignora gli esiti riusciti, quelli senza cambiamenti e le richieste
/// già annullate, senza modificare progetto o selezione.
/// </summary>
public sealed class SceneEditErrorPresenter : ISceneEditResultPresenter
{
    private readonly ISceneDialogs _dialogs;
    /// <summary>
    /// Crea il presenter.
    /// </summary>
    /// <param name="dialogs">Dialoghi usati per mostrare gli errori.</param>
    /// <exception cref="ArgumentNullException"><paramref name="dialogs"/> è null.</exception>
    public SceneEditErrorPresenter(ISceneDialogs dialogs)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        this._dialogs = dialogs;
    }
    /// <summary>
    /// Mostra una finestra di errore se l'esito è un rifiuto.
    /// Non fa nulla se la modifica è riuscita, non ha cambiato niente
    /// o se l'operazione è già stata annullata.
    /// </summary>
    /// <param name="result">Risultato della modifica da presentare.</param>
    /// <param name="cancellationToken">Token per annullare l'operazione.</param>
    /// <returns>
    /// Un task che termina quando la finestra di errore viene chiusa,
    /// o subito se non c'è nulla da mostrare.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="result"/> è null.</exception>
    public Task PresentAsync(SceneEditResult result, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(result);

        if (cancellationToken.IsCancellationRequested)
            return Task.CompletedTask;

        if (result.Status is SceneEditStatus.Succeeded or SceneEditStatus.Unchanged)
            return Task.CompletedTask;

        (string title, string message) = GetErrorDetails(result.Status);

        return this._dialogs.ShowErrorAsync(title, message);
    }

    /// <summary>
    /// Associa a ogni stato di errore un titolo e un messaggio per l'utente.
    /// Gli stati non previsti ricevono un messaggio generico.
    /// </summary>
    private static (string Title, string Message) GetErrorDetails(SceneEditStatus status)
    {
        return status switch
        {
            SceneEditStatus.NoProject =>
                ("No project open", "Open or create a project before editing scenes."),

            SceneEditStatus.InvalidName =>
                ("Scene name required", "Enter a scene name."),

            SceneEditStatus.SceneNotFound =>
                ("Scene unavailable", "This scene is no longer available. Select another scene and try again."),

            SceneEditStatus.StaleContext =>
                 ("Project changed", "The project changed before the scene could be updated. Please try again."),

            SceneEditStatus.Referenced =>
                ("Scene is in use", "Other scenes lead to this scene. Update their destinations before deleting it."),

            _ =>
                ("Unable to update scene", "The scene could not be updated. Please try again.")
        };
    }




}
