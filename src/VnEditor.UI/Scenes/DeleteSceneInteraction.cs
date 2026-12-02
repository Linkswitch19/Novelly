using System;
using System.Threading;
using System.Threading.Tasks;
using VnEditor.AppService.Interaction;
using VnEditor.AppService.Scenes;
using VnEditor.AppService.Sessions;

namespace VnEditor.UI.Scenes;

/// <summary>
/// Gestisce l'interazione per eliminare una scena tramite ID stabile.
/// Prepara il riepilogo, raccoglie la conferma dell'utente
/// e affida il comando al servizio applicativo con la revisione attesa.
/// Restituisce l'esito oppure null in caso di annullamento.
/// </summary>
public sealed class DeleteSceneInteraction : IDeleteSceneInteraction
{
    private readonly ProjectSession _session;
    private readonly SceneDeletionQuery _deletionQuery;
    private readonly SceneManagementService _management;
    private readonly ISceneDialogs _dialogs;

    /// <summary>
    /// Crea l'interazione di eliminazione scena.
    /// </summary>
    /// <param name="session">Sessione del progetto attivo, usata per capire se un progetto è aperto.</param>
    /// <param name="deletionQuery">Query che prepara il riepilogo dell'eliminazione.</param>
    /// <param name="management">Servizio che valida ed esegue il comando.</param>
    /// <param name="dialogs">Dialoghi usati per chiedere la conferma all'utente.</param>
    /// <exception cref="ArgumentNullException">Uno dei parametri è null.</exception>
    public DeleteSceneInteraction(ProjectSession session, SceneDeletionQuery deletionQuery, SceneManagementService management, ISceneDialogs dialogs)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(deletionQuery);
        ArgumentNullException.ThrowIfNull(management);
        ArgumentNullException.ThrowIfNull(dialogs);

        this._session = session;
        this._deletionQuery = deletionQuery;
        this._management = management;
        this._dialogs = dialogs;
    }

    /// <summary>
    /// Prepara il riepilogo dell'eliminazione, lo mostra all'utente e, se conferma, elimina la scena.
    /// La revisione usata per il controllo di concorrenza è quella catturata
    /// al momento del riepilogo (<see cref="SceneDeletionInfo.ExpectedRevision"/>).
    /// </summary>
    /// <param name="sceneId">Identificatore della scena da eliminare.</param>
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

        SceneDeletionInfo? deletion = this._deletionQuery.Execute(sceneId);

        if (deletion is null)
        {
            SceneEditStatus status = this._session.HasProject
                ? SceneEditStatus.SceneNotFound
                : SceneEditStatus.NoProject;

            return new SceneEditResult(status, sceneId);
        }

        bool confirmed = await this._dialogs.ConfirmSceneDeletionAsync(deletion);

        if (!confirmed || cancellationToken.IsCancellationRequested)
            return null;

        DeleteSceneCommand command = new(deletion.SceneId);

        return this._management.Execute(command, deletion.ExpectedRevision);
    }
}