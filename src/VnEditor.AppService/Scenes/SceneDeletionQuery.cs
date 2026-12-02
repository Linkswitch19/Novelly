using System;
using System.Collections.Generic;
using System.Text;
using VnEditor.AppService.History;
using VnEditor.AppService.Sessions;
using VnEditor.Domain;
using VnEditor.Domain.Scenes;

namespace VnEditor.AppService.Scenes;

/// <summary>
/// Prepara una fotografia dei dati necessari per confermare
/// l'eliminazione di una scena del progetto attivo.
/// Raccoglie revisione, riferimenti entranti ed eventuale scena iniziale
/// sostitutiva, senza modificare il progetto.
/// </summary>
public sealed class SceneDeletionQuery
{
    private readonly ProjectSession _session;
    private readonly IProjectHistory _history;

    /// <summary>
    /// Crea la query di analisi per l'eliminazione di una scena.
    /// </summary>
    /// <param name="session">Sessione del progetto attivo, da cui si legge la revisione corrente.</param>
    /// <param name="history">History del progetto, da cui si ottiene il progetto corrente.</param>
    /// <exception cref="ArgumentNullException"><paramref name="session"/> o <paramref name="history"/> è null.</exception>
    public SceneDeletionQuery(ProjectSession session, IProjectHistory history)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(history);

        this._session = session;
        this._history = history;
    }

    /// <summary>
    /// Analizza l'eliminazione della scena indicata e restituisce
    /// i dati utili per mostrare la conferma all'utente. Non modifica il progetto.
    /// </summary>
    /// <param name="sceneId">Identificatore della scena da eliminare.</param>
    /// <returns>
    /// Le informazioni sull'eliminazione, oppure null se non c'è una revisione
    /// disponibile o se la scena non esiste.
    /// </returns>
    /// <exception cref="ArgumentException"><paramref name="sceneId"/> è null, vuoto o composto solo da spazi.</exception>
    public SceneDeletionInfo? Execute(string sceneId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sceneId);

        long? revision = this._session.CaptureCurrentRevision();

        if (revision is null)
            return null;

        Project project = this._history.CurrentProject;
        Scene? scene = project.FindScene(sceneId);

        if (scene is null)
            return null;

        Scene? replacement = FindReplacementStartScene(project, sceneId);

        return new SceneDeletionInfo
        {
            ExpectedRevision = revision.Value,
            SceneId = scene.Id,
            SceneName = scene.Name,
            IsStartScene = project.StartSceneId == scene.Id,
            ReplacementStartSceneId = replacement?.Id,
            ReplacementStartSceneName = replacement?.Name,
            IncomingReferences = SceneReferenceFinder.FindIncomingReferences(project, sceneId)
        };
    }

    /// <summary>
    /// Cerca la scena che diventerebbe iniziale al posto di quella eliminata.
    /// Restituisce null se la scena eliminata non è quella iniziale
    /// o se non ci sono altre scene nel progetto.
    /// </summary>
    private static Scene? FindReplacementStartScene(Project project, string sceneId)
    {
        if (project.StartSceneId != sceneId)
            return null;

        return project.Scenes.FirstOrDefault(scene => scene.Id != sceneId);
    }

}
