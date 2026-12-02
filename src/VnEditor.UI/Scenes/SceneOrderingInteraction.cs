using System;
using VnEditor.AppService.Scenes;
using VnEditor.AppService.Sessions;

namespace VnEditor.UI.Scenes;

/// <summary>
/// Collega il riordino delle scene e la scelta della scena iniziale
/// alla sessione corrente e al servizio che esegue i comandi.
/// </summary>
public sealed class SceneOrderingInteraction
{
    /// <summary>Sessione del progetto attivo, da cui leggere progetto e revisione corrente.</summary>
    private readonly ProjectSession _session;
    /// <summary>Servizio che esegue i comandi di modifica delle scene.</summary>
    private readonly SceneManagementService _management;

    /// <summary>
    /// Inizializza l'interazione con la sessione corrente e il servizio di gestione delle scene.
    /// </summary>
    /// <param name="session">Sessione del progetto attivo.</param>
    /// <param name="management">Servizio che esegue i comandi sulle scene.</param>
    /// <exception cref="ArgumentNullException">Se uno dei parametri è <c>null</c>.</exception>
    public SceneOrderingInteraction(ProjectSession session, SceneManagementService management)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(management);

        _session = session;
        _management = management;
    }

    /// <summary>
    /// Avvia lo spostamento di una scena catturando la revisione corrente del progetto,
    /// così da rilevare modifiche avvenute durante il trascinamento.
    /// </summary>
    /// <param name="sceneId">ID della scena da spostare.</param>
    /// <returns>
    /// La richiesta di trascinamento, oppure <c>null</c> se non c'è un progetto
    /// o la scena non esiste.
    /// </returns>
    /// <exception cref="ArgumentException">Se <paramref name="sceneId"/> è <c>null</c> o vuoto.</exception>
    public SceneDragRequest? BeginMove(string sceneId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sceneId);

        long? expectedRevision = _session.CaptureCurrentRevision();

        if (expectedRevision is not long revision || _session.Project?.FindScene(sceneId) is null)
            return null;

        return new SceneDragRequest(sceneId, revision);
    }

    /// <summary>
    /// Indica se la richiesta è ancora valida, cioè se il progetto non è cambiato
    /// rispetto alla revisione catturata all'inizio del trascinamento.
    /// </summary>
    /// <param name="request">Richiesta di trascinamento da verificare.</param>
    /// <returns><c>true</c> se la revisione attesa coincide con quella corrente.</returns>
    /// <exception cref="ArgumentNullException">Se <paramref name="request"/> è <c>null</c>.</exception>
    public bool IsMoveCurrent(SceneDragRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        return _session.IsCurrentRevision(request.ExpectedRevision);
    }

    /// <summary>
    /// Sposta la scena della richiesta all'indice indicato, eseguendo il comando
    /// con la revisione attesa catturata in <see cref="BeginMove"/>.
    /// </summary>
    /// <param name="request">Richiesta di trascinamento con ID scena e revisione attesa.</param>
    /// <param name="destinationIndex">Indice finale desiderato nell'elenco delle scene.</param>
    /// <returns>Esito dell'operazione di modifica.</returns>
    /// <exception cref="ArgumentNullException">Se <paramref name="request"/> è <c>null</c>.</exception>
    public SceneEditResult MoveScene(SceneDragRequest request, int destinationIndex)
    {
        ArgumentNullException.ThrowIfNull(request);

        MoveSceneCommand command = new(request.SceneId, destinationIndex);

        return _management.Execute(command, request.ExpectedRevision);
    }


    /// <summary>
    /// Imposta la scena indicata come iniziale, usando la revisione corrente del progetto.
    /// </summary>
    /// <param name="sceneId">ID della scena da impostare come iniziale.</param>
    /// <returns>
    /// Esito dell'operazione; <see cref="SceneEditStatus.NoProject"/> se non c'è un progetto aperto.
    /// </returns>
    /// <exception cref="ArgumentException">Se <paramref name="sceneId"/> è <c>null</c> o vuoto.</exception>
    public SceneEditResult SetStartScene(string sceneId)
    {
        SetStartSceneCommand command = new(sceneId);
        long? expectedRevision = _session.CaptureCurrentRevision();

        if (expectedRevision is not long revision)
            return new SceneEditResult(SceneEditStatus.NoProject, sceneId);

        return _management.Execute(command, revision);
    }
}