using System;
using System.Collections.Generic;
using System.Text;

namespace VnEditor.AppService.Scenes;

/// <summary>
/// Descrive un riferimento a una scena insieme al contesto della sorgente.
/// Conserva gli identificatori stabili, il nome della scena sorgente,
/// la posizione del blocco a partire da uno e la descrizione dell'uscita,
/// senza mantenere riferimenti agli oggetti modificabili del progetto.
/// </summary>
public sealed record IncomingSceneReference
{
    /// <summary>Identificatore della scena di partenza.</summary>
    public required string SourceSceneId { get; init; }

    /// <summary>Nome della scena di partenza.</summary>
    public required string SourceSceneName { get; init; }

    /// <summary>Identificatore del blocco da cui parte il collegamento.</summary>
    public required string SourceBlockId { get; init; }

    /// <summary>Posizione del blocco nella scena di partenza, a partire da 1.</summary>
    public required int SourceBlockPosition { get; init; }

    /// <summary>Identificatore della scena di destinazione.</summary>
    public required string TargetSceneId { get; init; }

    /// <summary>Descrizione dell'uscita che porta alla scena di destinazione.</summary>
    public required string Description { get; init; }
}
