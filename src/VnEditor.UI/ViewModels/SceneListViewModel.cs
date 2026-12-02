using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text;
using VnEditor.AppService.History;
using VnEditor.AppService.Sessions;
using VnEditor.Domain;
using VnEditor.UI.Selection;

namespace VnEditor.UI.ViewModels;

/// <summary>
/// Espone le scene del progetto attivo come dati immutabili per la UI.
/// Sincronizza la riga selezionata con la selezione condivisa tramite ID
/// e sceglie una riga vicina quando la scena selezionata viene eliminata.
/// Non modifica il progetto e non gestisce dialoghi.
/// </summary>
public sealed class SceneListViewModel : ViewModelBase, IDisposable
{
    /// <summary>Sessione del progetto attivo, usata per sapere se un progetto è aperto.</summary>
    private readonly ProjectSession _session;

    /// <summary>Cronologia da cui leggere il progetto corrente e ascoltare le modifiche.</summary>
    private readonly IProjectHistory _history;

    /// <summary>Selezione condivisa tra i pannelli dell'editor.</summary>
    private readonly WorkspaceSelection _selection;

    /// <summary>Elenco corrente delle scene mostrate dalla UI.</summary>
    private IReadOnlyList<SceneListItem> _items = Array.Empty<SceneListItem>();

    /// <summary>Riga attualmente selezionata, allineata alla selezione condivisa.</summary>
    private SceneListItem? _selectedScene;

    /// <summary>Ultimo progetto usato per costruire l'elenco, per distinguere un cambio progetto da una modifica.</summary>
    private Project? _displayedProject;

    /// <summary>Vale <c>true</c> durante <see cref="RefreshItems"/> per evitare cicli di notifica.</summary>
    private bool _isRefreshing;

    /// <summary>Vale <c>true</c> dopo <see cref="Dispose"/>; tutte le operazioni vengono ignorate.</summary>
    private bool _isDisposed;

    /// <summary>
    /// Inizializza il ViewModel, si iscrive agli eventi di cronologia e selezione
    /// e costruisce l'elenco iniziale delle scene.
    /// </summary>
    /// <param name="session">Sessione del progetto attivo.</param>
    /// <param name="history">Cronologia da cui leggere il progetto corrente.</param>
    /// <param name="selection">Selezione condivisa tra i pannelli.</param>
    /// <exception cref="ArgumentNullException">Se uno dei parametri è <c>null</c>.</exception>
    public SceneListViewModel(ProjectSession session, IProjectHistory history, WorkspaceSelection selection)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(selection);

        this._session = session;
        this._history = history;
        this._selection = selection;
        this._displayedProject = session.Project;

        this._history.Changed += OnHistoryChanged;
        this._selection.PropertyChanged += OnSelectionChanged;

        RefreshItems();
    }

    /// <summary>Scene del progetto corrente come elenco immutabile.</summary>
    public IReadOnlyList<SceneListItem> Items => this._items;

    /// <summary>Indica se è aperto un progetto.</summary>
    public bool HasProject => this._session.HasProject;

    /// <summary>Indica se l'elenco delle scene è vuoto.</summary>
    public bool IsEmpty => this._items.Count == 0;

    /// <summary>
    /// Scena selezionata nella lista. Il setter ignora valori <c>null</c>, elementi non presenti
    /// in <see cref="Items"/> e chiamate durante il refresh o dopo il dispose;
    /// aggiorna la selezione condivisa solo se l'ID è cambiato.
    /// </summary>
    public SceneListItem? SelectedScene
    {
        get => this._selectedScene;
        set
        {
            if (this._isDisposed || this._isRefreshing || value is null)
                return;

            if (!this._items.Any(item => ReferenceEquals(item, value)))
                return;

            if (this._selection.Current.SceneId != value.SceneId)
                this._selection.SelectScene(value.SceneId);
        }
    }

    /// <summary>Seleziona la scena con l'ID indicato, se presente nell'elenco.</summary>
    /// <param name="sceneId">ID della scena da selezionare.</param>
    /// <exception cref="ArgumentException">Se <paramref name="sceneId"/> è <c>null</c> o vuoto.</exception>
    public void SelectScene(string sceneId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sceneId);

        if (this._isDisposed)
            return;

        SelectedScene = this._items.FirstOrDefault(item => item.SceneId == sceneId);
    }

    /// <summary>Annulla le iscrizioni agli eventi. Chiamate ripetute non hanno effetto.</summary>
    public void Dispose()
    {
        if (this._isDisposed)
            return;

        this._isDisposed = true;

        this._history.Changed -= OnHistoryChanged;
        this._selection.PropertyChanged -= OnSelectionChanged;
    }

    /// <summary>Ricostruisce l'elenco quando la cronologia del progetto cambia.</summary>
    /// <param name="sender">Origine dell'evento.</param>
    /// <param name="eventArgs">Argomenti dell'evento.</param>
    private void OnHistoryChanged(object? sender, EventArgs eventArgs)
    {
        if (this._isDisposed)
            return;

        RefreshItems();
    }

    /// <summary>Riallinea <see cref="SelectedScene"/> quando cambia <see cref="WorkspaceSelection.Current"/>.</summary>
    /// <param name="sender">Origine dell'evento.</param>
    /// <param name="eventArgs">Argomenti dell'evento, contenenti il nome della proprietà modificata.</param>
    private void OnSelectionChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (this._isDisposed || this._isRefreshing)
            return;

        if (eventArgs.PropertyName != nameof(WorkspaceSelection.Current))
            return;

        SynchronizeSelectedScene();
    }

    /// <summary>
    /// Ricostruisce l'elenco dal progetto corrente e, se la scena selezionata è stata eliminata
    /// nello stesso progetto, seleziona un fallback. Blocca i cicli di notifica con <c>_isRefreshing</c>.
    /// </summary>
    private void RefreshItems()
    {
        string? selectedSceneId = this._selection.Current.SceneId;
        int previousIndex = FindSceneIndex(selectedSceneId);

        Project? project = this._session.HasProject ? this._history.CurrentProject : null;
        bool isSameProject = ReferenceEquals(this._displayedProject, project);

        this._isRefreshing = true;

        try
        {
            this._displayedProject = project;
            this._items = CreateItems(project);

            OnPropertyChanged(nameof(Items));

            if (ShouldSelectFallback(selectedSceneId, previousIndex, isSameProject))
                SelectFallback(previousIndex);

            SynchronizeSelectedScene();

            OnPropertyChanged(nameof(HasProject));
            OnPropertyChanged(nameof(IsEmpty));
        }
        finally
        {
            this._isRefreshing = false;
        }
    }

    /// <summary>Verifica se serve un fallback: stesso progetto, scena selezionata non più presente.</summary>
    /// <param name="sceneId">ID della scena selezionata prima del refresh.</param>
    /// <param name="previousIndex">Indice che la scena aveva prima del refresh, o -1.</param>
    /// <param name="isSameProject">Se il progetto è lo stesso di prima del refresh.</param>
    /// <returns><c>true</c> se va selezionata una scena vicina.</returns>
    private bool ShouldSelectFallback(string? sceneId, int previousIndex, bool isSameProject)
    {
        return isSameProject
            && sceneId is not null
            && previousIndex >= 0
            && FindSceneIndex(sceneId) < 0;
    }

    /// <summary>
    /// Seleziona la scena all'indice precedente (limitato all'ultima);
    /// se l'elenco è vuoto passa alla sezione <see cref="ProjectSection.Scenes"/>.
    /// </summary>
    /// <param name="previousIndex">Indice della scena eliminata.</param>
    private void SelectFallback(int previousIndex)
    {
        if (this._items.Count == 0)
        {
            this._selection.SelectSection(ProjectSection.Scenes);
            return;
        }

        int nextIndex = Math.Min(previousIndex, this._items.Count - 1);

        this._selection.SelectScene(this._items[nextIndex].SceneId);
    }

    /// <summary>Allinea <see cref="SelectedScene"/> alla selezione condivisa, cercando per ID.</summary>
    private void SynchronizeSelectedScene()
    {
        string? sceneId = this._selection.Current.SceneId;

        SceneListItem? selectedScene = sceneId is null
            ? null
            : this._items.FirstOrDefault(item => item.SceneId == sceneId);

        if (ReferenceEquals(this._selectedScene, selectedScene))
            return;

        this._selectedScene = selectedScene;

        OnPropertyChanged(nameof(SelectedScene));
    }

    /// <summary>Restituisce l'indice della scena con l'ID dato, oppure -1 se assente.</summary>
    /// <param name="sceneId">ID da cercare; se <c>null</c> restituisce -1.</param>
    /// <returns>Indice nell'elenco corrente, o -1.</returns>
    private int FindSceneIndex(string? sceneId)
    {
        if (sceneId is null)
            return -1;

        for (int index = 0; index < this._items.Count; index++)
        {
            if (this._items[index].SceneId == sceneId)
                return index;
        }

        return -1;
    }

    /// <summary>Crea gli elementi immutabili della lista, marcando la scena iniziale.</summary>
    /// <param name="project">Progetto da cui leggere le scene; se <c>null</c> restituisce un elenco vuoto.</param>
    /// <returns>Elenco di sola lettura di <see cref="SceneListItem"/>.</returns>
    private static IReadOnlyList<SceneListItem> CreateItems(Project? project)
    {
        if (project is null)
            return Array.Empty<SceneListItem>();

        SceneListItem[] items = project.Scenes
            .Select(scene => new SceneListItem(scene.Id, scene.Name, project.StartSceneId == scene.Id))
            .ToArray();

        return Array.AsReadOnly(items);
    }
}
