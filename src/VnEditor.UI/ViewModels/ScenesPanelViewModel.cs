using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using VnEditor.AppService.Scenes;
using VnEditor.UI.Scenes;

namespace VnEditor.UI.ViewModels;

/// <summary>
/// Compone l'elenco delle scene e il coordinatore delle interazioni.
/// Gestisce la disponibilità dei comandi e del riordino, seleziona la scena
/// appena creata e annulla le interazioni pendenti quando viene rilasciato.
/// </summary>
public sealed partial class ScenesPanelViewModel : ViewModelBase, IDisposable
{
    /// <summary>Coordinatore delle interazioni sulle scene.</summary>
    private readonly SceneInteractionCoordinator _interactions;

    /// <summary>Sorgente di annullamento legata alla vita del pannello.</summary>
    private readonly CancellationTokenSource _lifetime = new();

    /// <summary>Vale <c>true</c> dopo <see cref="Dispose"/>.</summary>
    private bool _isDisposed;

    /// <summary>
    /// Indica se è in corso un'operazione. Mentre è <c>true</c>,
    /// i comandi e il riordino sono disabilitati.
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateCommand))]
    [NotifyCanExecuteChangedFor(nameof(RenameCommand))]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    [NotifyCanExecuteChangedFor(nameof(SetStartSceneCommand))]
    [NotifyPropertyChangedFor(nameof(CanMoveScenes))]
    private bool _isBusy;

    /// <summary>
    /// Inizializza il pannello e si iscrive alle modifiche dell'elenco scene
    /// per aggiornare l'abilitazione dei comandi.
    /// </summary>
    /// <param name="sceneList">ViewModel dell'elenco delle scene.</param>
    /// <param name="interactions">Coordinatore delle interazioni sulle scene.</param>
    /// <exception cref="ArgumentNullException">Se uno dei parametri è <c>null</c>.</exception>
    public ScenesPanelViewModel(SceneListViewModel sceneList, SceneInteractionCoordinator interactions)
    {
        ArgumentNullException.ThrowIfNull(sceneList);
        ArgumentNullException.ThrowIfNull(interactions);

        SceneList = sceneList;
        this._interactions = interactions;

        SceneList.PropertyChanged += OnSceneListChanged;
    }

    /// <summary>Elenco delle scene mostrato dal pannello.</summary>
    public SceneListViewModel SceneList { get; }

    public bool CanMoveScenes => CanStart() && SceneList.Items.Count > 1;

    public SceneDragRequest? BeginMove(SceneListItem scene)
    {
        ArgumentNullException.ThrowIfNull(scene);

        if (!CanMoveScenes || !SceneList.Items.Any(item => ReferenceEquals(item, scene)))
            return null;

        return this._interactions.BeginMove(scene.SceneId);
    }

    public bool CanDropScene(SceneDragRequest request, int insertionIndex)
    {
        return TryGetMoveDestination(request, insertionIndex, out _);
    }

    public bool DropScene(SceneDragRequest request, int insertionIndex)
    {
        if (!TryGetMoveDestination(request, insertionIndex, out int destinationIndex))
            return false;

        SceneEditResult result = this._interactions.MoveScene(request, destinationIndex);

        return result.HasChanges;
    }

    /// <summary>
    /// Crea una nuova scena. Se l'operazione produce modifiche e il pannello non è stato rilasciato,
    /// seleziona la scena appena creata.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanStart))]
    private async Task CreateAsync()
    {
        SceneEditResult? result = await RunAsync(this._interactions.CreateAsync);

        if (this._isDisposed)
            return;

        if (result is { HasChanges: true, SceneId: string sceneId })
            SceneList.SelectScene(sceneId);
    }

    /// <summary>Rinomina la scena selezionata. Non fa nulla se non c'è una selezione.</summary>
    /// <returns>Task che termina a fine operazione.</returns>
    [RelayCommand(CanExecute = nameof(CanEditSelected))]
    private Task RenameAsync()
    {
        SceneListItem? selectedScene = SceneList.SelectedScene;

        if (selectedScene is null)
            return Task.CompletedTask;

        string sceneId = selectedScene.SceneId;

        return RunAsync(token => this._interactions.RenameAsync(sceneId, token));
    }

    /// <summary>Elimina la scena selezionata. Non fa nulla se non c'è una selezione.</summary>
    /// <returns>Task che termina a fine operazione.</returns>
    [RelayCommand(CanExecute = nameof(CanEditSelected))]
    private Task DeleteAsync()
    {
        SceneListItem? selectedScene = SceneList.SelectedScene;

        if (selectedScene is null)
            return Task.CompletedTask;

        string sceneId = selectedScene.SceneId;

        return RunAsync(token => this._interactions.DeleteAsync(sceneId, token));
    }

    [RelayCommand(CanExecute = nameof(CanSetStartScene))]
    private Task SetStartSceneAsync()
    {
        if (SceneList.SelectedScene is not { IsStartScene: false } scene)
            return Task.CompletedTask;

        return RunAsync(token => this._interactions.SetStartSceneAsync(scene.SceneId, token));
    }

    /// <summary>
    /// Rilascia il pannello: annulla le interazioni pendenti, rimuove l'iscrizione agli eventi
    /// e aggiorna i comandi. Chiamate ripetute non hanno effetto.
    /// </summary>
    public void Dispose()
    {
        if (this._isDisposed)
            return;

        this._isDisposed = true;

        SceneList.PropertyChanged -= OnSceneListChanged;

        this._lifetime.Cancel();
        this._lifetime.Dispose();

        NotifyCommands();
        OnPropertyChanged(nameof(CanMoveScenes));
    }

    /// <summary>Indica se si può avviare un'operazione: pannello attivo, non occupato e progetto aperto.</summary>
    /// <returns><c>true</c> se i comandi possono partire.</returns>
    private bool CanStart()
    {
        return !this._isDisposed && !IsBusy && SceneList.HasProject;
    }

    /// <summary>Indica se si può modificare la scena selezionata: <see cref="CanStart"/> e selezione presente.</summary>
    /// <returns><c>true</c> se rinomina ed eliminazione sono disponibili.</returns>
    private bool CanEditSelected()
    {
        return CanStart() && SceneList.SelectedScene is not null;
    }

    private bool CanSetStartScene()
    {
        return CanStart() && SceneList.SelectedScene is { IsStartScene: false };
    }

    private bool TryGetMoveDestination(SceneDragRequest request, int insertionIndex, out int destinationIndex)
    {
        ArgumentNullException.ThrowIfNull(request);

        destinationIndex = -1;
        IReadOnlyList<SceneListItem> items = SceneList.Items;

        if (!CanMoveScenes || insertionIndex < 0 || insertionIndex > items.Count)
            return false;

        if (!this._interactions.IsMoveCurrent(request))
            return false;

        for (int sourceIndex = 0; sourceIndex < items.Count; sourceIndex++)
        {
            if (items[sourceIndex].SceneId != request.SceneId)
                continue;

            int finalIndex = insertionIndex > sourceIndex ? insertionIndex - 1 : insertionIndex;

            if (finalIndex == sourceIndex)
                return false;

            destinationIndex = finalIndex;
            return true;
        }

        return false;
    }

    /// <summary>
    /// Esegue un'operazione segnando il pannello come occupato.
    /// Restituisce <c>null</c> se non può partire o se viene annullata dal rilascio del pannello.
    /// </summary>
    /// <param name="operation">Operazione da eseguire, che riceve il token di annullamento del pannello.</param>
    /// <returns>Risultato dell'operazione, oppure <c>null</c>.</returns>
    private async Task<SceneEditResult?> RunAsync(Func<CancellationToken, Task<SceneEditResult?>> operation)
    {
        if (!CanStart())
            return null;

        CancellationToken cancellationToken = this._lifetime.Token;

        IsBusy = true;

        try
        {
            return await operation(cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Aggiorna le azioni disponibili quando cambia una proprietà dell'elenco.</summary>
    /// <param name="sender">Origine dell'evento.</param>
    /// <param name="eventArgs">Argomenti dell'evento, con il nome della proprietà modificata.</param>
    private void OnSceneListChanged(object? sender, PropertyChangedEventArgs eventArgs)
    {
        if (this._isDisposed)
            return;

        if (string.IsNullOrEmpty(eventArgs.PropertyName) || eventArgs.PropertyName == nameof(SceneListViewModel.Items))
            OnPropertyChanged(nameof(CanMoveScenes));

        if (AffectsCommandAvailability(eventArgs.PropertyName))
            NotifyCommands();
    }

    /// <summary>
    /// Indica se la proprietà modificata influenza i comandi:
    /// nome vuoto (cambio generico), <c>SelectedScene</c> o <c>HasProject</c>.
    /// </summary>
    /// <param name="propertyName">Nome della proprietà modificata.</param>
    /// <returns><c>true</c> se i comandi vanno rivalutati.</returns>
    private static bool AffectsCommandAvailability(string? propertyName)
    {
        return string.IsNullOrEmpty(propertyName)
            || propertyName == nameof(SceneListViewModel.SelectedScene)
            || propertyName == nameof(SceneListViewModel.HasProject);
    }

    /// <summary>Chiede a tutti i comandi di rivalutare se sono eseguibili.</summary>
    private void NotifyCommands()
    {
        CreateCommand.NotifyCanExecuteChanged();
        RenameCommand.NotifyCanExecuteChanged();
        DeleteCommand.NotifyCanExecuteChanged();
        SetStartSceneCommand.NotifyCanExecuteChanged();
    }
}