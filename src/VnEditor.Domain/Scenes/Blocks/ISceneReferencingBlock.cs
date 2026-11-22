using System;
using System.Collections.Generic;
using System.Text;

namespace VnEditor.Domain.Scenes.Blocks;

/// <summary>
/// Espone i riferimenti alle scene contenuti nelle uscite di un blocco.
/// Consente di analizzare le destinazioni senza conoscere il tipo concreto
/// del blocco e senza modificare il progetto.
/// </summary>
public interface ISceneReferencingBlock
{
    IEnumerable<SceneReference> GetSceneReferences();
}
