using System;
using System.Collections.Generic;
using System.Text;
using VnEditor.Domain;
using VnEditor.Domain.Scenes;

namespace VnEditor.AppService.Scenes;
/// <summary>
/// Rappresenta la richiesta di eliminazione di una scena tramite ID stabile.
/// Verifica l'esistenza della scena e l'assenza di riferimenti provenienti
/// da altre scene, quindi delega al progetto la rimozione e l'aggiornamento
/// della scena iniziale.
/// </summary>
public sealed class DeleteSceneCommand : ISceneEditCommand
{
    /// <summary>
    /// Crea il comando di eliminazione.
    /// </summary>
    /// <param name="sceneId">Identificatore della scena da eliminare.</param>
    /// <exception cref="ArgumentException"><paramref name="sceneId"/> è null, vuoto o composto solo da spazi.</exception>
    public DeleteSceneCommand(string sceneId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sceneId);

        SceneId = sceneId;
    }

    /// <summary>Descrizione della modifica, usata per la history.</summary>
    public string Description => "Delete scene";

    /// <summary>Identificatore della scena da eliminare.</summary>
    public string SceneId { get; }

    /// <summary>
    /// Controlla che l'eliminazione sia possibile. Non modifica il progetto.
    /// </summary>
    /// <param name="project">Progetto su cui verificare la modifica.</param>
    /// <returns>
    /// <see cref="SceneEditStatus.SceneNotFound"/> se la scena non esiste,
    /// <see cref="SceneEditStatus.Referenced"/> se altre scene hanno uscite che puntano a lei,
    /// altrimenti <see cref="SceneEditStatus.Succeeded"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="project"/> è null.</exception>
    public SceneEditStatus Validate(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);

        if (project.FindScene(SceneId) is null)
            return SceneEditStatus.SceneNotFound;

        return HasBlockingReferences(project)
            ? SceneEditStatus.Referenced
            : SceneEditStatus.Succeeded;
    }

    /// <summary>
    /// Rimuove la scena dal progetto. Il progetto si occupa anche
    /// di aggiornare la scena iniziale se necessario.
    /// </summary>
    /// <param name="project">Progetto che contiene la scena.</param>
    /// <returns>L'ID della scena eliminata.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="project"/> è null.</exception>
    /// <exception cref="InvalidOperationException">La scena non esiste più nel progetto.</exception>
    public string Apply(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);

        if (!project.RemoveScene(SceneId))
            throw new InvalidOperationException("The scene is no longer available.");

        return SceneId;
    }

    /// <summary>
    /// Indica se esistono riferimenti alla scena provenienti da altre scene.
    /// I riferimenti che la scena ha verso se stessa vengono ignorati,
    /// perché spariscono insieme a lei.
    /// </summary>
    private bool HasBlockingReferences(Project project)
    {
        IReadOnlyList<IncomingSceneReference> references =
            SceneReferenceFinder.FindIncomingReferences(project, SceneId);

        return references.Any(reference => reference.SourceSceneId != SceneId);
    }
}
