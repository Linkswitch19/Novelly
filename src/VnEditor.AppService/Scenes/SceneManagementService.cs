using System;
using System.Collections.Generic;
using System.Text;
using VnEditor.AppService.History;
using VnEditor.AppService.Sessions;

namespace VnEditor.AppService.Scenes;

/// <summary>
/// Coordina l'esecuzione dei comandi di modifica delle scene.
/// Verifica la revisione della sessione e valida ogni comando
/// prima di applicarlo attraverso la history del progetto attivo.
/// Delega ai comandi le regole delle singole operazioni.
/// </summary>
public sealed class SceneManagementService
{
    private readonly ProjectSession _session;
    private readonly IProjectHistory _history;

    /// <summary>
    /// Crea il servizio di gestione delle scene.
    /// </summary>
    /// <param name="session">Sessione del progetto attivo, usata per controllare la revisione.</param>
    /// <param name="history">History del progetto, usata per applicare le modifiche.</param>
    /// <exception cref="ArgumentNullException"><paramref name="session"/> o <paramref name="history"/> è null.</exception>
    public SceneManagementService(ProjectSession session, IProjectHistory history)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(history);

        this._session = session;
        this._history = history;
    }

    /// <summary>
    /// Esegue un comando di modifica delle scene.
    /// Prima controlla che ci sia un progetto aperto e che la revisione sia ancora quella attesa,
    /// poi valida il comando e solo allora lo applica, registrando la modifica nella history.
    /// </summary>
    /// <param name="command">Comando da eseguire.</param>
    /// <param name="expectedRevision">
    /// Revisione del progetto che l'utente stava vedendo quando ha richiesto la modifica.
    /// Se nel frattempo il progetto è cambiato, il comando non viene eseguito.
    /// </param>
    /// <returns>
    /// Il risultato dell'operazione: lo stato (<see cref="SceneEditStatus.NoProject"/>,
    /// <see cref="SceneEditStatus.StaleContext"/>, l'esito della validazione o
    /// <see cref="SceneEditStatus.Succeeded"/>) e l'ID della scena interessata.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="command"/> è null.</exception>
    /// <exception cref="ArgumentException">La descrizione del comando è null, vuota o composta solo da spazi.</exception>
    public SceneEditResult Execute(ISceneEditCommand command, long expectedRevision)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentException.ThrowIfNullOrWhiteSpace(command.Description);

        SceneEditStatus contextStatus = GetContextStatus(expectedRevision);

        if (contextStatus != SceneEditStatus.Succeeded)
            return new SceneEditResult(contextStatus, command.SceneId);

        SceneEditStatus validationStatus = command.Validate(this._history.CurrentProject);

        if (validationStatus != SceneEditStatus.Succeeded)
            return new SceneEditResult(validationStatus, command.SceneId);

        string? affectedSceneId = null;

        this._history.Edit(command.Description, project =>
        {
            affectedSceneId = command.Apply(project);
        }, mergeKey: null);

        return new SceneEditResult(SceneEditStatus.Succeeded, affectedSceneId);
    }

    /// <summary>
    /// Controlla che ci sia un progetto aperto e che la revisione attesa
    /// coincida con quella corrente.
    /// </summary>
    private SceneEditStatus GetContextStatus(long expectedRevision)
    {
        if (!this._session.HasProject)
            return SceneEditStatus.NoProject;

        return this._session.IsCurrentRevision(expectedRevision)
            ? SceneEditStatus.Succeeded
            : SceneEditStatus.StaleContext;
    }
}
