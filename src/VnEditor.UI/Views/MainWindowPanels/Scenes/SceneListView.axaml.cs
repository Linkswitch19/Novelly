using Avalonia.Controls;

namespace VnEditor.UI.Views.MainWindowPanels.Scenes;

/// <summary>
/// Visualizza l'elenco delle scene e i comandi di gestione.
/// Riceve il ViewModel tramite DataContext e delega
/// le interazioni ai binding definiti nell'AXAML.
/// </summary>
public partial class SceneListView : UserControl
{
    public SceneListView()
    {
        InitializeComponent();
        _ = new SceneListDragDrop(SceneItems, SceneDropIndicatorLayer, SceneDropIndicator);
    }
}