using System;
using System.Collections.Generic;
using System.Text;

namespace VnEditor.AppService.Scenes;

/// <summary>
/// Rappresenta l'esito di una richiesta di modifica delle scene
/// e l'identificatore della scena interessata, quando disponibile.
/// Indica se l'operazione ha effettivamente applicato una modifica.
/// </summary>
public sealed record SceneEditResult(SceneEditStatus Status, string? SceneId = null)
{
    public bool HasChanges => Status == SceneEditStatus.Succeeded;
}
