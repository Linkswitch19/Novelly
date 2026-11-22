using System;
using System.Collections.Generic;
using System.Text;
using VnEditor.AppService.Scenes;

namespace VnEditor.AppService.Interaction;

/// <summary>
/// Definisce le interazioni necessarie per gestire le scene:
/// raccolta del nome, conferma dell'eliminazione e presentazione degli errori.
/// L'implementazione concreta appartiene alla UI.
/// L'annullamento restituisce null per il nome e false per l'eliminazione.
/// </summary>
public interface ISceneDialogs
{
    /// <summary>
    /// Mostra una finestra in cui l'utente inserisce il nome di una scena
    /// (per esempio in creazione o rinomina).
    /// </summary>
    /// <param name="title">Titolo della finestra.</param>
    /// <param name="confirmationText">Testo del pulsante di conferma.</param>
    /// <param name="initialName">Nome precompilato nel campo. Vuoto per default.</param>
    /// <returns>
    /// Il nome inserito dall'utente, oppure null se l'utente annulla.
    /// </returns>
    Task<string?> ShowSceneNameAsync(string title, string confirmationText, string initialName = "");

    /// <summary>
    /// Chiede all'utente di confermare l'eliminazione di una scena,
    /// mostrando le informazioni raccolte in precedenza
    /// (riferimenti entranti ed eventuale nuova scena iniziale).
    /// </summary>
    /// <param name="deletion">Dati dell'eliminazione da mostrare all'utente.</param>
    /// <returns>
    /// <c>true</c> se l'utente conferma, <c>false</c> se annulla.
    /// </returns>
    Task<bool> ConfirmSceneDeletionAsync(SceneDeletionInfo deletion);

    /// <summary>
    /// Mostra un messaggio di errore all'utente.
    /// </summary>
    /// <param name="title">Titolo della finestra di errore.</param>
    /// <param name="message">Testo dell'errore.</param>
    Task ShowErrorAsync(string title, string message);
}
