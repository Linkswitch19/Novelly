using System;
using VnEditor.Domain;

namespace VnEditor.AppService.Scenes;

/// <summary>
/// Imposta come iniziale una scena esistente, identificata dal suo ID stabile.
/// Verifica prima che la scena sia disponibile e che la scelta cambi il progetto.
/// </summary>
public sealed class SetStartSceneCommand : ISceneEditCommand
{
    /// <summary>
    /// Inizializza il comando con l'ID della scena da impostare come iniziale.
    /// </summary>
    /// <param name="sceneId">ID stabile della scena.</param>
    /// <exception cref="ArgumentException">Se <paramref name="sceneId"/> è <c>null</c> o vuoto.</exception>
    public SetStartSceneCommand(string sceneId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sceneId);

        SceneId = sceneId;
    }

    /// <summary>Descrizione del comando, usata ad esempio nella cronologia.</summary>
    public string Description => "Set starting scene";

    /// <summary>ID della scena da impostare come iniziale.</summary>
    public string SceneId { get; }

    /// <summary>
    /// Verifica se il comando può essere applicato al progetto, senza modificarlo.
    /// </summary>
    /// <param name="project">Progetto su cui validare il comando.</param>
    /// <returns>
    /// <see cref="SceneEditStatus.SceneNotFound"/> se la scena non esiste,
    /// <see cref="SceneEditStatus.Unchanged"/> se è già la scena iniziale,
    /// altrimenti <see cref="SceneEditStatus.Succeeded"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Se <paramref name="project"/> è <c>null</c>.</exception>
    public SceneEditStatus Validate(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);

        if (project.FindScene(SceneId) is null)
            return SceneEditStatus.SceneNotFound;

        return project.StartSceneId == SceneId
            ? SceneEditStatus.Unchanged
            : SceneEditStatus.Succeeded;
    }

    /// <summary>
    /// Imposta la scena come iniziale nel progetto. Da chiamare dopo una validazione riuscita.
    /// </summary>
    /// <param name="project">Progetto da modificare.</param>
    /// <returns>ID della scena impostata come iniziale.</returns>
    /// <exception cref="ArgumentNullException">Se <paramref name="project"/> è <c>null</c>.</exception>
    /// <exception cref="InvalidOperationException">Se la scena iniziale non può essere cambiata.</exception>
    public string Apply(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);

        if (!project.SetStartScene(SceneId))
            throw new InvalidOperationException("The starting scene could not be changed.");

        return SceneId;
    }
}