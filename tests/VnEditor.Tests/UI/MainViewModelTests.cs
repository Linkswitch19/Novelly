using System;
using System.Collections.Generic;
using System.IO;
using NSubstitute;
using VnEditor.AppService.History;
using VnEditor.AppService.Projects.Actions;
using VnEditor.AppService.Scenes;
using VnEditor.AppService.Sessions;
using VnEditor.Domain;
using VnEditor.Infrastructure.History;
using VnEditor.UI.Scenes;
using VnEditor.UI.Selection;
using VnEditor.UI.ViewModels;

namespace VnEditor.Tests.UI;

/// <summary>
/// Verifica la navigazione e la sincronizzazione del ViewModel principale
/// con la sessione: progetto attivo, titolo e indicazione delle modifiche.
/// Utilizza dipendenze isolate per ogni test e ne gestisce il rilascio.
/// </summary>
public sealed class MainViewModelTests : IDisposable
{
    private readonly ProjectSession _session = new();
    private readonly WorkspaceSelection _selection = new();

    private readonly SessionProjectHistory _sessionHistory;
    private readonly SceneListViewModel _sceneList;
    private readonly ScenesPanelViewModel _scenesPanel;
    private readonly ProjectPanelViewModel _projectPanel;
    private readonly FileMenuViewModel _fileMenu;
    private readonly MainViewModel _viewModel;

    private readonly string _projectFolder =
        Path.Combine(Path.GetTempPath(), "NovellyMainViewModelTests");

    public MainViewModelTests()
    {
        _selection.SelectSection(ProjectSection.Scenes);

        _sessionHistory = new SessionProjectHistory(_session);
        _sceneList = new SceneListViewModel(_session, _sessionHistory, _selection);
        _scenesPanel = CreateScenesPanel(_sceneList);
        _projectPanel = new ProjectPanelViewModel(_selection);
        _fileMenu = CreateFileMenu(_session);

        _viewModel = new MainViewModel(
            _selection, _projectPanel, _session, _fileMenu, _scenesPanel);
    }

    [Fact]
    public void NavigationAndClear_UpdateSelectedSectionTitle()
    {
        int titleChangedCount = 0;

        _viewModel.PropertyChanged += (_, eventArgs) =>
        {
            if (eventArgs.PropertyName == nameof(MainViewModel.SelectedSectionTitle))
                titleChangedCount++;
        };

        _projectPanel.SelectCharactersCommand.Execute(null);

        Assert.Equal("Characters", _viewModel.SelectedSectionTitle);

        _selection.Clear();

        Assert.Equal("No selection", _viewModel.SelectedSectionTitle);
        Assert.Equal(2, titleChangedCount);
    }

    [Fact]
    public void EmptySession_ShowsApplicationTitle()
    {
        Assert.False(_viewModel.HasProject);
        Assert.Equal(string.Empty, _viewModel.ProjectTitle);
        Assert.Equal("Novelly", _viewModel.WindowTitle);
    }

    [Theory]
    [InlineData(true, "My story - Novelly")]
    [InlineData(false, "My story * - Novelly")]
    public void ProjectActivation_UpdatesTitleAndNotifiesBindings(bool isSaved, string expectedTitle)
    {
        List<string?> changedProperties = [];

        _viewModel.PropertyChanged += (_, eventArgs) =>
            changedProperties.Add(eventArgs.PropertyName);

        ActivateProject(isSaved);

        Assert.True(_viewModel.HasProject);
        Assert.Equal("My story", _viewModel.ProjectTitle);
        Assert.Equal(expectedTitle, _viewModel.WindowTitle);

        Assert.Contains(nameof(MainViewModel.HasProject), changedProperties);
        Assert.Contains(nameof(MainViewModel.ProjectTitle), changedProperties);
        Assert.Contains(nameof(MainViewModel.WindowTitle), changedProperties);
    }

    [Fact]
    public void HistoryEditAndSave_UpdateTitleWithoutResettingNavigation()
    {
        ActivateProject();
        _projectPanel.SelectCharactersCommand.Execute(null);

        List<string?> changedProperties = [];

        _viewModel.PropertyChanged += (_, eventArgs) =>
            changedProperties.Add(eventArgs.PropertyName);

        _sessionHistory.Edit(
            "Rename project", project => project.Title = "Updated story");

        Assert.Equal("Updated story", _viewModel.ProjectTitle);
        Assert.Equal("Updated story * - Novelly", _viewModel.WindowTitle);
        Assert.Equal("Characters", _viewModel.SelectedSectionTitle);

        Assert.Contains(nameof(MainViewModel.ProjectTitle), changedProperties);
        Assert.Contains(nameof(MainViewModel.WindowTitle), changedProperties);

        changedProperties.Clear();

        long savePoint = _session.CaptureSavePoint();
        bool accepted = _session.TryMarkSaved(savePoint, _projectFolder);

        Assert.True(accepted);
        Assert.Equal("Updated story - Novelly", _viewModel.WindowTitle);
        Assert.Equal("Characters", _viewModel.SelectedSectionTitle);
        Assert.Contains(nameof(MainViewModel.WindowTitle), changedProperties);
    }

    public void Dispose()
    {
        _scenesPanel.Dispose();
        _viewModel.Dispose();
        _sceneList.Dispose();
        _fileMenu.Dispose();
        _sessionHistory.Dispose();
        _session.Dispose();
    }

    private void ActivateProject(bool isSaved = true)
    {
        Project project = new() { Title = "My story" };
        PassThroughProjectHistory history = new(project);

        _session.SetProject(history, _projectFolder, isSaved);
    }

    private ScenesPanelViewModel CreateScenesPanel(SceneListViewModel sceneList)
    {
        ICreateSceneInteraction creation = Substitute.For<ICreateSceneInteraction>();
        IRenameSceneInteraction rename = Substitute.For<IRenameSceneInteraction>();
        IDeleteSceneInteraction deletion = Substitute.For<IDeleteSceneInteraction>();
        ISceneEditResultPresenter results = Substitute.For<ISceneEditResultPresenter>();

        SceneManagementService management = new(_session, _sessionHistory);
        SceneOrderingInteraction ordering = new(_session, management);
        SceneInteractionCoordinator interactions = new(creation, rename, deletion, results, ordering);

        return new ScenesPanelViewModel(sceneList, interactions);
    }

    private static FileMenuViewModel CreateFileMenu(ProjectSession session)
    {
        IProjectFileAction action = Substitute.For<IProjectFileAction>();

        return new FileMenuViewModel(session, action, action, action, action, action);
    }
}