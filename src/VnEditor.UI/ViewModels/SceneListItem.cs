using System;
using System.Collections.Generic;
using System.Text;

namespace VnEditor.UI.ViewModels;
/// <summary>
/// Rappresenta una scena nell'elenco della UI attraverso il suo ID stabile,
/// il nome visibile e l'indicazione della scena iniziale.
/// Conserva dati immutabili senza riferimenti alle entità del progetto.
/// </summary>
public sealed record SceneListItem(string SceneId, string Name, bool IsStartScene);

