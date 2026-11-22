using System;
using System.Collections.Generic;
using System.Text;
using VnEditor.AppService.Scenes;

namespace VnEditor.UI.Scenes;

/// <summary>
/// Definisce la presentazione degli esiti delle modifiche alle scene.
/// Gli esiti riusciti o senza cambiamenti non richiedono messaggi.
/// La presentazione non modifica progetto, selezione o risultato ricevuto.
/// </summary>
public interface ISceneEditResultPresenter
{
    /// <summary>
    /// Mostra all'utente l'esito di una modifica alle scene, se serve.
    /// Per gli esiti riusciti o senza cambiamenti non mostra nulla.
    /// </summary>
    /// <param name="result">Risultato della modifica da presentare.</param>
    /// <param name="cancellationToken">Token per annullare l'operazione.</param>
    /// <returns>Un task che termina quando la presentazione è conclusa.</returns>
    Task PresentAsync(SceneEditResult result, CancellationToken cancellationToken = default);
}
