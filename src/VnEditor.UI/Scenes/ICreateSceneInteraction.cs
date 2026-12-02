using System.Threading;
using System.Threading.Tasks;
using VnEditor.AppService.Scenes;

namespace VnEditor.UI.Scenes;

/// <summary>
/// Definisce il flusso di interazione per creare una scena.
/// Restituisce l'esito applicativo oppure null se l'interazione
/// viene annullata, senza gestire la selezione o presentare errori.
/// </summary>
public interface ICreateSceneInteraction
{
    /// <summary>
    /// Guida l'utente nella creazione di una scena: chiede il nome
    /// e, se confermato, esegue la creazione.
    /// </summary>
    /// <param name="cancellationToken">Token per annullare l'operazione.</param>
    /// <returns>
    /// L'esito della creazione (riuscita o rifiutata), oppure null
    /// se l'utente annulla o l'operazione viene interrotta.
    /// </returns>
    Task<SceneEditResult?> ExecuteAsync(CancellationToken cancellationToken = default);
}