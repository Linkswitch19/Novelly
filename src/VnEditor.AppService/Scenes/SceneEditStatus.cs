using System;
using System.Collections.Generic;
using System.Text;

namespace VnEditor.AppService.Scenes;

/// <summary>
/// Identifica l'esito di una richiesta di modifica delle scene.
/// Distingue le modifiche riuscite, le richieste senza cambiamenti
/// e i rifiuti dovuti allo stato del progetto o ai dati ricevuti.
/// </summary>
public enum SceneEditStatus
{
    Succeeded,
    Unchanged,
    NoProject,
    InvalidName,
    SceneNotFound,
    StaleContext,
    Referenced,
    InvalidDestination

}
