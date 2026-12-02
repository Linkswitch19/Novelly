using System;
using System.Threading;
using System.Threading.Tasks;
using VnEditor.AppService.Scenes;

namespace VnEditor.UI.Scenes;

/// <summary>
/// Offre un punto di accesso ai flussi di gestione delle scene.
/// Delega ciascuna interazione al collaboratore dedicato
/// e coordina la presentazione del risultato.
/// Non accede direttamente a progetto, sessione, history o dialoghi.
/// </summary>
public sealed class SceneInteractionCoordinator
{
    /// <summary>Interazione che gestisce la creazione di una scena.</summary>
    private readonly ICreateSceneInteraction _creation;
    /// <summary>Interazione che gestisce la rinomina di una scena.</summary>
    private readonly IRenameSceneInteraction _rename;
    /// <summary>Interazione che gestisce l'eliminazione di una scena.</summary>
    private readonly IDeleteSceneInteraction _deletion;
    /// <summary>Presenter che mostra all'utente l'esito delle operazioni in caso di errore.</summary>
    private readonly ISceneEditResultPresenter _results;

    /// <summary>Interazione che gestisce riordino delle scene e scelta della scena iniziale.</summary>
    private readonly SceneOrderingInteraction _ordering;

    /// <summary>
    /// Crea il coordinatore.
    /// </summary>
    /// <param name="creation">Interazione per creare una scena.</param>
    /// <param name="rename">Interazione per rinominare una scena.</param>
    /// <param name="deletion">Interazione per eliminare una scena.</param>
    /// <param name="results">Presenter che mostra gli errori all'utente.</param>
    /// <param name="ordering">Interazione per riordinare le scene e scegliere la scena iniziale.</param>
    /// <exception cref="ArgumentNullException">Uno dei parametri è null.</exception>
    public SceneInteractionCoordinator(ICreateSceneInteraction creation, IRenameSceneInteraction rename, IDeleteSceneInteraction deletion, ISceneEditResultPresenter results, SceneOrderingInteraction ordering)
    {
        ArgumentNullException.ThrowIfNull(creation);
        ArgumentNullException.ThrowIfNull(rename);
        ArgumentNullException.ThrowIfNull(deletion);
        ArgumentNullException.ThrowIfNull(results);
        ArgumentNullException.ThrowIfNull(ordering);

        this._creation = creation;
        this._rename = rename;
        this._deletion = deletion;
        this._results = results;
        this._ordering = ordering;
    }

    /// <summary>
    /// Avvia la creazione di una scena e presenta l'esito se è un errore.
    /// </summary>
    /// <param name="cancellationToken">Token per annullare l'operazione.</param>
    /// <returns>
    /// L'esito della creazione, oppure null se l'utente annulla
    /// o l'operazione viene interrotta.
    /// </returns>
    public Task<SceneEditResult?> CreateAsync(CancellationToken cancellationToken = default)
    {
        return RunAsync(this._creation.ExecuteAsync, cancellationToken);
    }

    /// <summary>
    /// Avvia la rinomina di una scena e presenta l'esito se è un errore.
    /// </summary>
    /// <param name="sceneId">Identificatore della scena da rinominare.</param>
    /// <param name="cancellationToken">Token per annullare l'operazione.</param>
    /// <returns>
    /// L'esito della rinomina, oppure null se l'utente annulla
    /// o l'operazione viene interrotta.
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="sceneId"/> è null, vuoto o composto solo da spazi.</exception>
    public Task<SceneEditResult?> RenameAsync(string sceneId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sceneId);

        return RunAsync(token => this._rename.ExecuteAsync(sceneId, token), cancellationToken);
    }

    /// <summary>
    /// Avvia l'eliminazione di una scena e presenta l'esito se è un errore.
    /// </summary>
    /// <param name="sceneId">Identificatore della scena da eliminare.</param>
    /// <param name="cancellationToken">Token per annullare l'operazione.</param>
    /// <returns>
    /// L'esito dell'eliminazione, oppure null se l'utente annulla
    /// o l'operazione viene interrotta.
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="sceneId"/> è null, vuoto o composto solo da spazi.</exception>
    public Task<SceneEditResult?> DeleteAsync(string sceneId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sceneId);

        return RunAsync(token => this._deletion.ExecuteAsync(sceneId, token), cancellationToken);
    }

    /// <summary>
    /// Avvia lo spostamento di una scena, catturando lo stato del progetto
    /// per rilevare modifiche avvenute durante il trascinamento.
    /// </summary>
    /// <param name="sceneId">ID della scena da spostare.</param>
    /// <returns>
    /// La richiesta di trascinamento, oppure <c>null</c> se non c'è un progetto
    /// o la scena non esiste.
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="sceneId"/> è null, vuoto o composto solo da spazi.</exception>
    public SceneDragRequest? BeginMove(string sceneId)
    {
        return this._ordering.BeginMove(sceneId);
    }

    /// <summary>
    /// Indica se la richiesta di spostamento è ancora valida,
    /// cioè se il progetto non è cambiato dall'inizio del trascinamento.
    /// </summary>
    /// <param name="request">Richiesta di trascinamento da verificare.</param>
    /// <returns><c>true</c> se il progetto è ancora allo stato catturato.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> è null.</exception>
    public bool IsMoveCurrent(SceneDragRequest request)
    {
        return this._ordering.IsMoveCurrent(request);
    }
    /// <summary>
    /// Sposta la scena della richiesta all'indice indicato.
    /// </summary>
    /// <param name="request">Richiesta di trascinamento con ID scena e stato atteso.</param>
    /// <param name="destinationIndex">Indice finale desiderato nell'elenco delle scene.</param>
    /// <returns>Esito dell'operazione di modifica.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> è null.</exception>
    public SceneEditResult MoveScene(SceneDragRequest request, int destinationIndex)
    {
        return this._ordering.MoveScene(request, destinationIndex);
    }

    /// <summary>
    /// Imposta la scena indicata come iniziale e presenta l'esito se è un errore.
    /// </summary>
    /// <param name="sceneId">Identificatore della scena da impostare come iniziale.</param>
    /// <param name="cancellationToken">Token per annullare l'operazione.</param>
    /// <returns>L'esito dell'operazione, oppure null se interrotta.</returns>
    /// <exception cref="ArgumentException"><paramref name="sceneId"/> è null, vuoto o composto solo da spazi.</exception>
    public Task<SceneEditResult?> SetStartSceneAsync(string sceneId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sceneId);

        return RunAsync(
            _ => Task.FromResult<SceneEditResult?>(this._ordering.SetStartScene(sceneId)),
            cancellationToken);
    }

    /// <summary>
    /// Esegue l'interazione ricevuta e poi passa l'esito al presenter,
    /// che mostra un messaggio solo per gli errori.
    /// Se l'interazione è annullata (risultato null) o il token è stato annullato,
    /// restituisce subito senza presentare nulla.
    /// </summary>
    private async Task<SceneEditResult?> RunAsync(Func<CancellationToken, Task<SceneEditResult?>> operation, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return null;

        SceneEditResult? result = await operation(cancellationToken);

        if (result is null || cancellationToken.IsCancellationRequested)
            return result;

        await this._results.PresentAsync(result, cancellationToken);

        return result;
    }
}