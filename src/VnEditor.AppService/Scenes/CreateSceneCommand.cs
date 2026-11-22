using System;
using System.Collections.Generic;
using System.Text;
using VnEditor.Domain;
using VnEditor.Domain.Scenes;

namespace VnEditor.AppService.Scenes;

/// <summary>
/// Rappresenta la richiesta di creazione di una scena.
/// Conserva il nome normalizzato, ne verifica la validità
/// e delega al progetto l'assegnazione dell'ID e della scena iniziale.
/// </summary>
public sealed class CreateSceneCommand : ISceneEditCommand
{
    private readonly string _name;

    /// <summary>
    /// Crea il comando di creazione scena.
    /// Il nome viene ripulito dagli spazi iniziali e finali;
    /// se è null diventa una stringa vuota (e la validazione fallirà).
    /// </summary>
    /// <param name="name">Nome della nuova scena.</param>
    public CreateSceneCommand(string? name)
    {
        this._name = name?.Trim() ?? string.Empty;
    }

    /// <summary>Descrizione della modifica, usata per la history.</summary>
    public string Description => "Create scene";

    /// <summary>
    /// Sempre null: la scena non esiste ancora, il suo ID viene
    /// assegnato dal progetto quando il comando viene applicato.
    /// </summary>
    public string? SceneId => null;

    /// <summary>
    /// Controlla che il nome non sia vuoto. Non modifica il progetto.
    /// </summary>
    /// <param name="project">Progetto su cui verificare la modifica.</param>
    /// <returns>
    /// <see cref="SceneEditStatus.Succeeded"/> se il nome è valido,
    /// altrimenti <see cref="SceneEditStatus.InvalidName"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="project"/> è null.</exception>
    public SceneEditStatus Validate(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);

        return this._name.Length > 0
            ? SceneEditStatus.Succeeded
            : SceneEditStatus.InvalidName;
    }

    /// <summary>
    /// Aggiunge la nuova scena al progetto. Il progetto assegna l'ID
    /// e decide se la scena diventa quella iniziale.
    /// </summary>
    /// <param name="project">Progetto a cui aggiungere la scena.</param>
    /// <returns>L'ID della scena appena creata.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="project"/> è null.</exception>
    /// <exception cref="ArgumentException">Il nome è vuoto (il comando non è stato validato).</exception>
    public string Apply(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(this._name);

        Scene scene = project.AddScene(this._name);

        return scene.Id;
    }
}
