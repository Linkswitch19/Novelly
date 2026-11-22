using System;
using System.Collections.Generic;
using System.Text;
using VnEditor.Domain;
using VnEditor.Domain.Scenes;

namespace VnEditor.AppService.Scenes;

/// <summary>
/// Rappresenta la richiesta di rinomina di una scena tramite ID stabile.
/// Verifica il nome, l'esistenza della scena e la presenza di un cambiamento.
/// Modifica soltanto il nome, preservando identità e riferimenti.
/// </summary>
public sealed class RenameSceneCommand : ISceneEditCommand
{
    private readonly string _name;

    /// <summary>
    /// Crea il comando di rinomina.
    /// Il nome viene ripulito dagli spazi iniziali e finali;
    /// se è null diventa una stringa vuota (e la validazione fallirà).
    /// </summary>
    /// <param name="sceneId">Identificatore della scena da rinominare.</param>
    /// <param name="name">Nuovo nome della scena.</param>
    /// <exception cref="ArgumentException"><paramref name="sceneId"/> è null, vuoto o composto solo da spazi.</exception>
    public RenameSceneCommand(string sceneId, string? name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sceneId);

        SceneId = sceneId;
        this._name = name?.Trim() ?? string.Empty;
    }

    /// <summary>Descrizione della modifica, usata per la history.</summary>
    public string Description => "Rename scene";

    /// <summary>Identificatore della scena da rinominare.</summary>
    public string SceneId { get; }

    /// <summary>
    /// Controlla che la rinomina sia possibile. Non modifica il progetto.
    /// </summary>
    /// <param name="project">Progetto su cui verificare la modifica.</param>
    /// <returns>
    /// <see cref="SceneEditStatus.InvalidName"/> se il nome è vuoto,
    /// <see cref="SceneEditStatus.SceneNotFound"/> se la scena non esiste,
    /// <see cref="SceneEditStatus.Unchanged"/> se il nome è identico a quello attuale,
    /// altrimenti <see cref="SceneEditStatus.Succeeded"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="project"/> è null.</exception>
    public SceneEditStatus Validate(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);

        if (this._name.Length == 0)
            return SceneEditStatus.InvalidName;

        Scene? scene = project.FindScene(SceneId);

        if (scene is null)
            return SceneEditStatus.SceneNotFound;

        return string.Equals(scene.Name, this._name, StringComparison.Ordinal)
            ? SceneEditStatus.Unchanged
            : SceneEditStatus.Succeeded;
    }

    /// <summary>
    /// Cambia il nome della scena. Identificatore e riferimenti restano invariati.
    /// </summary>
    /// <param name="project">Progetto che contiene la scena.</param>
    /// <returns>L'ID della scena rinominata.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="project"/> è null.</exception>
    /// <exception cref="ArgumentException">Il nome è vuoto (il comando non è stato validato).</exception>
    /// <exception cref="InvalidOperationException">La scena non esiste più nel progetto.</exception>
    public string Apply(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(this._name);

        Scene scene = project.FindScene(SceneId)
            ?? throw new InvalidOperationException("The scene is no longer available.");

        scene.Name = this._name;

        return scene.Id;
    }
}
