using System;
using System.Collections.Generic;
using System.Text;
using VnEditor.Domain;
using VnEditor.Domain.Scenes;
using VnEditor.Domain.Scenes.Blocks;

namespace VnEditor.AppService.Scenes;

/// <summary>
/// Individua le uscite dei blocchi che richiamano una scena tramite ID.
/// Restituisce il contesto di ciascun riferimento, conservando ordine
/// e ripetizioni, senza modificare il progetto.
/// </summary>
public static class SceneReferenceFinder
{
    /// <summary>
    /// Cerca tutti i riferimenti in ingresso verso una scena.
    /// </summary>
    /// <param name="project">Progetto in cui cercare.</param>
    /// <param name="targetSceneId">Identificatore della scena di destinazione.</param>
    /// <returns>
    /// Elenco di sola lettura dei riferimenti trovati, nell'ordine in cui
    /// compaiono nel progetto. È vuoto se nessun blocco punta alla scena.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="project"/> è null.</exception>
    /// <exception cref="ArgumentException"><paramref name="targetSceneId"/> è null, vuoto o composto solo da spazi.</exception>
    public static IReadOnlyList<IncomingSceneReference> FindIncomingReferences(Project project,string targetSceneId)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetSceneId);

        List<IncomingSceneReference> references = [];

        foreach(Scene scene in project.Scenes)
        {
            AddSceneReferences(scene, targetSceneId, references);
        }

        return references.AsReadOnly();


    }

    /// <summary>
    /// Controlla tutti i blocchi di una scena e aggiunge alla lista
    /// quelli che puntano alla scena cercata.
    /// </summary>
    private static void AddSceneReferences(Scene scene, string targetSceneId, List<IncomingSceneReference> references)
    {
        for (int index = 0; index < scene.Blocks.Count; index++)
        {
            AddBlockReferences(scene, index, targetSceneId, references);
        }
    }

    /// <summary>
    /// Controlla un singolo blocco e aggiunge alla lista un riferimento
    /// per ogni sua uscita che punta alla scena cercata.
    /// I blocchi senza uscite verso altre scene vengono ignorati.
    /// </summary>
    private static void AddBlockReferences(Scene scene, int blockIndex, string targetSceneId, List<IncomingSceneReference> references)
    {
        Block block = scene.Blocks[blockIndex];
        if (block is not ISceneReferencingBlock referencingBlock) return;
        foreach (SceneReference reference in referencingBlock.GetSceneReferences())
        {
            if (!string.Equals(reference.TargetSceneId,targetSceneId,StringComparison.Ordinal))
            {
                continue; 
            }
            references.Add(new IncomingSceneReference
            {
                SourceSceneId = scene.Id,
                SourceSceneName = scene.Name,
                SourceBlockId = block.Id,
                SourceBlockPosition = blockIndex + 1,
                TargetSceneId = reference.TargetSceneId,
                Description = reference.Description,

            });

        }
    }
}
