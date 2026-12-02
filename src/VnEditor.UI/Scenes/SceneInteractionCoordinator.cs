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
    private readonly ICreateSceneInteraction _creation;
    private readonly IRenameSceneInteraction _rename;
    private readonly IDeleteSceneInteraction _deletion;
    private readonly ISceneEditResultPresenter _results;

    /// <summary>
    /// Crea il coordinatore.
    /// </summary>
    /// <param name="creation">Interazione per creare una scena.</param>
    /// <param name="rename">Interazione per rinominare una scena.</param>
    /// <param name="deletion">Interazione per eliminare una scena.</param>
    /// <param name="results">Presenter che mostra gli errori all'utente.</param>
    /// <exception cref="ArgumentNullException">Uno dei parametri è null.</exception>
    public SceneInteractionCoordinator(ICreateSceneInteraction creation, IRenameSceneInteraction rename, IDeleteSceneInteraction deletion, ISceneEditResultPresenter results)
    {
        ArgumentNullException.ThrowIfNull(creation);
        ArgumentNullException.ThrowIfNull(rename);
        ArgumentNullException.ThrowIfNull(deletion);
        ArgumentNullException.ThrowIfNull(results);

        this._creation = creation;
        this._rename = rename;
        this._deletion = deletion;
        this._results = results;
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