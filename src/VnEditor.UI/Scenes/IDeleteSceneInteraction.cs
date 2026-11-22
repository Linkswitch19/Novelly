using System.Threading;
using System.Threading.Tasks;
using VnEditor.AppService.Scenes;

namespace VnEditor.UI.Scenes;

/// <summary>
/// Definisce il flusso di interazione per eliminare una scena
/// identificata tramite ID stabile, dopo averne mostrato il riepilogo.
/// Restituisce l'esito applicativo oppure null se l'interazione
/// viene annullata, senza gestire la selezione o presentare errori.
/// </summary>
public interface IDeleteSceneInteraction
{
    /// <summary>
    /// Guida l'utente nell'eliminazione di una scena: mostra il riepilogo
    /// (riferimenti entranti ed effetti sulla scena iniziale) e, se l'utente
    /// conferma, esegue l'eliminazione.
    /// </summary>
    /// <param name="sceneId">Identificatore della scena da eliminare.</param>
    /// <param name="cancellationToken">Token per annullare l'operazione.</param>
    /// <returns>
    /// L'esito dell'eliminazione (riuscita o rifiutata), oppure null
    /// se l'utente annulla o l'operazione viene interrotta.
    /// </returns>
    Task<SceneEditResult?> ExecuteAsync(string sceneId, CancellationToken cancellationToken = default);
}