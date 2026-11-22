using System;
using System.Collections.Generic;
using System.Text;

namespace VnEditor.Domain.Scenes;

/// <summary>
/// Rappresenta il riferimento di una singola uscita di un blocco
/// a una scena, identificata tramite ID stabile.
/// La descrizione distingue opzioni o rami dello stesso blocco.
/// </summary>
public sealed record SceneReference(string TargetSceneId, string Description);
