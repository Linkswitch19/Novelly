using System.Threading;
using System.Threading.Tasks;
using VnEditor.AppService.Scenes;

namespace VnEditor.UI.Scenes;

/// <summary>
/// Definisce il flusso di interazione per rinominare una scena
/// identificata tramite ID stabile.
/// Restituisce l'esito applicativo oppure null se l'interazione
/// viene annullata, senza gestire la selezione o presentare errori.
/// </summary>
public interface IRenameSceneInteraction
{
    /// <summary>
    /// Guida l'utente nella rinomina di una scena: chiede il nuovo nome
    /// e, se confermato, esegue la rinomina.
    /// </summary>
    /// <param name="sceneId">Identificatore della scena da rinominare.</param>
    /// <param name="cancellationToken">Token per annullare l'operazione.</param>
    /// <returns>
    /// L'esito della rinomina (riuscita o rifiutata), oppure null
    /// se l'utente annulla o l'operazione viene interrotta.
    /// </returns>
    Task<SceneEditResult?> ExecuteAsync(string sceneId, CancellationToken cancellationToken = default);
}