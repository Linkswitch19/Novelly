using System;
using System.Collections.Generic;
using System.Text;
using VnEditor.Domain;

namespace VnEditor.AppService.Scenes;

/// <summary>
/// Definisce una modifica alle scene attraverso i dati della richiesta,
/// la descrizione per la history e la separazione tra validazione
/// senza mutazioni e applicazione della modifica.
/// Non conserva riferimenti al progetto o alle sue entità.
/// </summary>
public interface ISceneEditCommand
{
    /// <summary>
    /// Descrizione della modifica, usata per la history.
    /// </summary>
    string Description { get; }

    /// <summary>
    /// Identificatore della scena interessata dalla modifica.
    /// È null se la modifica non riguarda una scena in particolare
    /// (per esempio la creazione di una nuova scena).
    /// </summary>
    string? SceneId { get; }

    /// <summary>
    /// Controlla se la modifica può essere applicata al progetto indicato.
    /// Non modifica il progetto.
    /// </summary>
    /// <param name="project">Progetto su cui verificare la modifica.</param>
    /// <returns>Esito della validazione.</returns>
    SceneEditStatus Validate(Project project);


    /// <summary>
    /// Applica la modifica al progetto indicato.
    /// Va chiamato dopo una validazione andata a buon fine.
    /// </summary>
    /// <param name="project">Progetto da modificare.</param>
    /// <returns>
    /// Una stringa con il risultato dell'operazione.
    /// </returns>
    string Apply(Project project);
}
