using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.Text;
using VnEditor.AppService.Scenes;
using VnEditor.Domain.Scenes;

namespace VnEditor.UI.ViewModels;

/// <summary>
/// Presenta i dati della conferma di eliminazione di una scena.
/// Mostra i riferimenti entranti e le conseguenze sulla scena iniziale.
/// Impedisce la conferma in presenza di riferimenti da altre scene
/// e restituisce la decisione dell'utente senza modificare il progetto.
/// </summary>
public sealed partial class SceneDeletionDialogViewModel : ViewModelBase
{
    /// <summary>
    /// Crea il view model a partire dalle informazioni raccolte
    /// da <see cref="SceneDeletionQuery"/>, preparando tutti i testi da mostrare.
    /// </summary>
    /// <param name="deletion">Dati dell'eliminazione da presentare.</param>
    /// <exception cref="ArgumentNullException"><paramref name="deletion"/> è null.</exception>
    public SceneDeletionDialogViewModel(SceneDeletionInfo deletion)
    {
        ArgumentNullException.ThrowIfNull(deletion);

        SceneName = deletion.SceneName;
        SceneId = deletion.SceneId;


        HasBlockingReferences = deletion.IncomingReferences.Any(
            reference => reference.SourceSceneId != deletion.SceneId);

        ReferenceDescriptions = Array.AsReadOnly(
            deletion.IncomingReferences
                .Select(reference => FormatReference(reference, deletion.SceneId))
                .ToArray());

        StartSceneMessage = BuildStartSceneMessage(deletion);
    }

    /// <summary>Nome della scena da eliminare.</summary>
    public string SceneName { get; }

    /// <summary>Identificatore della scena da eliminare.</summary>
    public string SceneId { get; }

    /// <summary>
    /// Indica se altre scene puntano a quella da eliminare.
    /// I riferimenti che la scena ha verso se stessa non contano.
    /// Se è <c>true</c>, l'eliminazione non può essere confermata.
    /// </summary>
    public bool HasBlockingReferences { get; }

    /// <summary>
    /// Descrizioni leggibili degli eventi che puntano alla scena,
    /// da mostrare come elenco.
    /// </summary>
    public IReadOnlyList<string> ReferenceDescriptions { get; }

    /// <summary>
    /// Messaggio sulle conseguenze per la scena iniziale.
    /// È vuoto se la scena eliminata non è quella iniziale.
    /// </summary>
    public string StartSceneMessage { get; }

    /// <summary>Indica se c'è un messaggio sulla scena iniziale da mostrare.</summary>
    public bool HasStartSceneMessage => StartSceneMessage.Length > 0;

    /// <summary>
    /// Messaggio principale della finestra: avvisa che bisogna sistemare
    /// i collegamenti oppure conferma cosa verrà eliminato.
    /// </summary>
    public string Message => HasBlockingReferences
      ? "Other scenes lead to this scene. Update their destinations before deleting it."
      : "This will delete the scene and all its events.";

    /// <summary>
    /// Titolo dell'elenco dei riferimenti, oppure l'indicazione
    /// che nessun evento punta alla scena.
    /// </summary>
    public string ReferencesMessage => ReferenceDescriptions.Count > 0
        ? "These events lead to this scene:"
        : "No events lead to this scene.";

    /// <summary>
    /// Richiede la chiusura della finestra.
    /// Il parametro è <c>true</c> se l'utente conferma l'eliminazione,
    /// <c>false</c> se annulla.
    /// </summary>
    public event Action<bool>? CloseRequested;

    /// <summary>
    /// Conferma l'eliminazione e chiude la finestra.
    /// Disponibile solo se nessun'altra scena punta a quella da eliminare.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanDelete))]
    private void Delete()
    {
        if (!CanDelete())
            return;

        CloseRequested?.Invoke(true);
    }

    /// <summary>Annulla l'operazione e chiude la finestra.</summary>
    [RelayCommand]
    private void Cancel()
    {
        CloseRequested?.Invoke(false);
    }

    /// <summary>Indica se l'eliminazione può essere confermata (nessun riferimento bloccante).</summary>
    private bool CanDelete()
    {
        return !HasBlockingReferences;
    }

    /// <summary>
    /// Crea la descrizione leggibile di un riferimento (scena, posizione dell'evento, descrizione).
    /// Se il riferimento parte dalla scena stessa, aggiunge che sparisce insieme a lei.
    /// </summary>
    private static string FormatReference(IncomingSceneReference reference, string targetSceneId)
    {
        string description =
            $"Scene \"{reference.SourceSceneName}\" ({reference.SourceSceneId}), event {reference.SourceBlockPosition}: {reference.Description}";

        if (reference.SourceSceneId == targetSceneId)
            return $"{description} — removed with this scene.";

        return description;
    }

    /// <summary>
    /// Crea il messaggio sulla scena iniziale: vuoto se la scena non è quella iniziale,
    /// un avviso se è l'ultima scena, altrimenti indica quale scena prenderebbe il suo posto.
    /// </summary>
    private static string BuildStartSceneMessage(SceneDeletionInfo deletion)
    {
        if (!deletion.IsStartScene)
            return string.Empty;

        if (deletion.ReplacementStartSceneId is null)
            return "This is the last scene. Your story will have no scenes after deletion.";

        return $"\"{deletion.ReplacementStartSceneName}\" ({deletion.ReplacementStartSceneId}) would become the starting scene.";
    }
}
