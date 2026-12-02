using System;
using VnEditor.Domain;

namespace VnEditor.AppService.Scenes;

/// <summary>
/// Richiede lo spostamento di una scena, identificata dal suo ID stabile,
/// verso un indice finale nell'elenco delle scene del progetto.
/// </summary>
public sealed class MoveSceneCommand : ISceneEditCommand
{
    /// <summary>Indice di destinazione finale della scena nell'elenco del progetto.</summary>
    private readonly int _destinationIndex;

    /// <summary>
    /// Inizializza il comando con l'ID della scena da spostare e l'indice di destinazione.
    /// </summary>
    /// <param name="sceneId">ID stabile della scena da spostare.</param>
    /// <param name="destinationIndex">Indice finale desiderato nell'elenco delle scene.</param>
    /// <exception cref="ArgumentException">Se <paramref name="sceneId"/> è <c>null</c> o vuoto.</exception>
    public MoveSceneCommand(string sceneId, int destinationIndex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sceneId);

        SceneId = sceneId;
        _destinationIndex = destinationIndex;
    }

    /// <summary>Descrizione del comando, usata ad esempio nella cronologia.</summary>
    public string Description => "Reorder scene";

    /// <summary>ID della scena da spostare.</summary>
    public string SceneId { get; }

    /// <summary>
    /// Verifica se lo spostamento può essere applicato al progetto, senza modificarlo.
    /// </summary>
    /// <param name="project">Progetto su cui validare il comando.</param>
    /// <returns>
    /// <see cref="SceneEditStatus.SceneNotFound"/> se la scena non esiste,
    /// <see cref="SceneEditStatus.InvalidDestination"/> se l'indice è fuori dall'elenco,
    /// <see cref="SceneEditStatus.Unchanged"/> se la scena è già in quella posizione,
    /// altrimenti <see cref="SceneEditStatus.Succeeded"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Se <paramref name="project"/> è <c>null</c>.</exception>
    public SceneEditStatus Validate(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);

        int sourceIndex = project.Scenes.FindIndex(scene => scene.Id == SceneId);

        if (sourceIndex < 0)
            return SceneEditStatus.SceneNotFound;

        if (_destinationIndex < 0 || _destinationIndex >= project.Scenes.Count)
            return SceneEditStatus.InvalidDestination;

        return sourceIndex == _destinationIndex
            ? SceneEditStatus.Unchanged
            : SceneEditStatus.Succeeded;
    }

    /// <summary>
    /// Sposta la scena all'indice di destinazione. Da chiamare dopo una validazione riuscita.
    /// </summary>
    /// <param name="project">Progetto da modificare.</param>
    /// <returns>ID della scena spostata.</returns>
    /// <exception cref="ArgumentNullException">Se <paramref name="project"/> è <c>null</c>.</exception>
    /// <exception cref="InvalidOperationException">Se la scena non può essere spostata.</exception>
    public string Apply(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);

        if (!project.MoveScene(SceneId, _destinationIndex))
            throw new InvalidOperationException("The scene could not be moved.");

        return SceneId;
    }
}