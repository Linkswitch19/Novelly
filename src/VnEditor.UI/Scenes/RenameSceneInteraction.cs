using System;
using System.Threading;
using System.Threading.Tasks;
using VnEditor.AppService.History;
using VnEditor.AppService.Interaction;
using VnEditor.AppService.Scenes;
using VnEditor.AppService.Sessions;

namespace VnEditor.UI.Scenes;

/// <summary>
/// Gestisce l'interazione per rinominare una scena tramite ID stabile.
/// Acquisisce revisione e nome corrente prima del dialogo,
/// quindi affida il comando al servizio applicativo.
/// Restituisce l'esito oppure null in caso di annullamento.
/// </summary>
public sealed class RenameSceneInteraction : IRenameSceneInteraction
{
    private readonly ProjectSession _session;
    private readonly IProjectHistory _history;
    private readonly SceneManagementService _management;
    private readonly ISceneDialogs _dialogs;

    /// <summary>
    /// Crea l'interazione di rinomina scena.
    /// </summary>
    /// <param name="session">Sessione del progetto attivo, da cui si legge la revisione.</param>
    /// <param name="history">History del progetto, da cui si legge il nome attuale della scena.</param>
    /// <param name="management">Servizio che valida ed esegue il comando.</param>
    /// <param name="dialogs">Dialoghi usati per chiedere il nuovo nome all'utente.</param>
    /// <exception cref="ArgumentNullException">Uno dei parametri è null.</exception>
    public RenameSceneInteraction(ProjectSession session, IProjectHistory history, SceneManagementService management, ISceneDialogs dialogs)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(management);
        ArgumentNullException.ThrowIfNull(dialogs);

        this._session = session;
        this._history = history;
        this._management = management;
        this._dialogs = dialogs;
    }


    /// <summary>
    /// Chiede il nuovo nome della scena (precompilato con quello attuale) e, se l'utente conferma, la rinomina.
    /// La revisione viene acquisita prima di aprire il dialogo, così il servizio
    /// può rifiutare la modifica se il progetto cambia mentre il dialogo è aperto.
    /// </summary>
    /// <param name="sceneId">Identificatore della scena da rinominare.</param>
    /// <param name="cancellationToken">Token per annullare l'operazione.</param>
    /// <returns>
    /// <see cref="SceneEditStatus.NoProject"/> se non c'è un progetto aperto;
    /// <see cref="SceneEditStatus.SceneNotFound"/> se la scena non esiste;
    /// null se l'utente annulla o l'operazione viene interrotta;
    /// altrimenti l'esito del servizio.
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="sceneId"/> è null, vuoto o composto solo da spazi.</exception>
    public async Task<SceneEditResult?> ExecuteAsync(string sceneId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sceneId);

        if (cancellationToken.IsCancellationRequested)
            return null;

        long? revision = this._session.CaptureCurrentRevision();

        if (revision is null)
            return new SceneEditResult(SceneEditStatus.NoProject, sceneId);

        string? initialName = this._history.CurrentProject.FindScene(sceneId)?.Name;

        if (initialName is null)
            return new SceneEditResult(SceneEditStatus.SceneNotFound, sceneId);

        string? name = await this._dialogs.ShowSceneNameAsync("Rename scene", "Rename", initialName);

        if (name is null || cancellationToken.IsCancellationRequested)
            return null;

        RenameSceneCommand command = new(sceneId, name);

        return this._management.Execute(command, revision.Value);
    }
}