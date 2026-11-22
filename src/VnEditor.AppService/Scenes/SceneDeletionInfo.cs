using System;
using System.Collections.Generic;
using System.Text;

namespace VnEditor.AppService.Scenes;

/// <summary>
/// Conserva una fotografia dei dati necessari per confermare
/// l'eliminazione di una scena: revisione attesa, riferimenti entranti
/// e conseguenze sulla scena iniziale.
/// Non mantiene riferimenti agli oggetti modificabili del progetto.
/// </summary>
public sealed record SceneDeletionInfo
{

    private readonly IReadOnlyList<IncomingSceneReference> _incomingReferences = Array.Empty<IncomingSceneReference>();

    /// <summary>
    /// Revisione del progetto al momento dell'analisi. Serve a verificare
    /// che il progetto non sia cambiato prima di confermare l'eliminazione.
    /// </summary>
    public required long ExpectedRevision { get; init; }

    /// <summary>Identificatore della scena da eliminare.</summary>
    public required string SceneId { get; init; }

    /// <summary>Nome della scena da eliminare.</summary>
    public required string SceneName { get; init; }

    /// <summary>Indica se la scena da eliminare è la scena iniziale del progetto.</summary>
    public required bool IsStartScene { get; init; }

    /// <summary>
    /// Identificatore della scena che diventerebbe iniziale al suo posto.
    /// È null se la scena eliminata non è quella iniziale o se non esiste una sostituta.
    /// </summary>
    public string? ReplacementStartSceneId { get; init; }

    /// <summary>
    /// Nome della scena che diventerebbe iniziale al suo posto.
    /// È null se la scena eliminata non è quella iniziale o se non esiste una sostituta.
    /// </summary>
    public string? ReplacementStartSceneName { get; init; }

    /// <summary>
    /// Blocchi di altre scene che puntano a quella da eliminare.
    /// L'elenco viene copiato in ingresso, quindi modifiche successive
    /// alla lista originale non hanno effetto.
    /// </summary>
    public required IReadOnlyList<IncomingSceneReference> IncomingReferences
    {
        get => this._incomingReferences;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            this._incomingReferences = Array.AsReadOnly(value.ToArray());
        }
    }


}
