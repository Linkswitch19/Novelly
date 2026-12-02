using System;
using System.Collections.Generic;
using System.IO;
using NSubstitute;
using VnEditor.AppService.History;
using VnEditor.AppService.Projects.Actions;
using VnEditor.AppService.Scenes;
using VnEditor.AppService.Sessions;
using VnEditor.Domain;
using VnEditor.Domain.Scenes;
using VnEditor.Domain.Scenes.Blocks;
using VnEditor.Infrastructure.History;
using VnEditor.UI.Scenes;
using VnEditor.UI.Selection;
using VnEditor.UI.ViewModels;
using Xunit;

namespace VnEditor.Tests.UI;

/// <summary>
/// Verifica la rappresentazione delle scene e la sincronizzazione
/// della selezione tramite ID stabile.
/// Controlla aggiornamenti, conservazione del blocco selezionato,
/// eliminazioni, sostituzione del progetto e rilascio degli eventi.
/// </summary>
public sealed class SceneListViewModelTests : IDisposable
{
    private readonly Project _project = new() { Title = "Story" };
    private readonly ProjectSession _session = new();
    private readonly WorkspaceSelection _selection = new();
    private readonly SessionProjectHistory _history;
    private readonly SceneListViewModel _viewModel;

    private readonly string _projectFolder =
        Path.Combine(Path.GetTempPath(), "NovellySceneListTests");

    public SceneListViewModelTests()
    {
        _selection.SelectSection(ProjectSection.Scenes);

        _history = new SessionProjectHistory(_session);
        _viewModel = new SceneListViewModel(_session, _history, _selection);
    }

    [Fact]
    public void EmptySession_ShowsEmptyListWithoutSelection()
    {
        Assert.False(_viewModel.HasProject);
        Assert.True(_viewModel.IsEmpty);
        Assert.Empty(_viewModel.Items);
        Assert.Null(_viewModel.SelectedScene);
    }

    [Fact]
    public void Activation_ProjectsScenesInOrderAndMarksStartScene()
    {
        Scene first = _project.AddScene("First");
        Scene second = _project.AddScene("Second");
        _project.StartSceneId = second.Id;

        ActivateProject();

        Assert.True(_viewModel.HasProject);
        Assert.False(_viewModel.IsEmpty);
        Assert.Null(_viewModel.SelectedScene);

        Assert.Collection(
            _viewModel.Items,
            item =>
            {
                Assert.Equal(first.Id, item.SceneId);
                Assert.Equal("First", item.Name);
                Assert.False(item.IsStartScene);
            },
            item =>
            {
                Assert.Equal(second.Id, item.SceneId);
                Assert.Equal("Second", item.Name);
                Assert.True(item.IsStartScene);
            });

        Assert.False(_session.IsModified);
    }

    [Fact]
    public void ConstructionWithActiveProject_UsesExistingSelection()
    {
        Scene scene = _project.AddScene("Existing");
        ActivateProject();
        _selection.SelectScene(scene.Id);

        long revision = _session.CaptureSavePoint();

        using SceneListViewModel viewModel = new(_session, _history, _selection);

        Assert.True(viewModel.HasProject);
        Assert.Same(Assert.Single(viewModel.Items), viewModel.SelectedScene);
        Assert.Equal(scene.Id, viewModel.SelectedScene?.SceneId);
        Assert.Equal(revision, _session.CaptureSavePoint());
        Assert.False(_session.IsModified);
    }

    [Fact]
    public void SelectingRow_UpdatesWorkspaceWithoutModifyingProject()
    {
        _project.AddScene("First");
        Scene second = _project.AddScene("Second");
        ActivateProject();

        long revision = _session.CaptureSavePoint();
        SceneListItem row = _viewModel.Items[1];

        _viewModel.SelectedScene = row;

        Assert.Same(row, _viewModel.SelectedScene);
        Assert.Equal(ProjectSection.Scenes, _selection.Current.Section);
        Assert.Equal(second.Id, _selection.Current.SceneId);
        Assert.Null(_selection.Current.BlockId);
        Assert.Equal(revision, _session.CaptureSavePoint());
        Assert.False(_session.IsModified);
    }

    [Fact]
    public void SelectingSameScene_PreservesSelectedBlock()
    {
        Scene scene = _project.AddScene("Scene");
        DialogueBlock block = AddDialogue(scene);
        ActivateProject();

        _selection.SelectBlock(scene.Id, block.Id);

        SelectionState originalSelection = _selection.Current;
        SceneListItem row = Assert.Single(_viewModel.Items);

        Assert.Same(row, _viewModel.SelectedScene);

        _viewModel.SelectedScene = row;

        Assert.Same(originalSelection, _selection.Current);
        Assert.Equal(block.Id, _selection.Current.BlockId);
        Assert.False(_session.IsModified);
    }

    [Fact]
    public void SelectingOtherSection_ClearsRowSelection()
    {
        Scene scene = _project.AddScene("Scene");
        ActivateProject();
        _selection.SelectScene(scene.Id);

        _selection.SelectSection(ProjectSection.Characters);

        Assert.Null(_viewModel.SelectedScene);
        Assert.Equal(ProjectSection.Characters, _selection.Current.Section);
        Assert.Null(_selection.Current.SceneId);
        Assert.Single(_viewModel.Items);
        Assert.False(_session.IsModified);
    }

    [Fact]
    public void HistoryRename_UpdatesRowAndPreservesSelectedBlock()
    {
        Scene scene = _project.AddScene("Original");
        DialogueBlock block = AddDialogue(scene);
        ActivateProject();
        _selection.SelectBlock(scene.Id, block.Id);

        SceneListItem originalRow =
            Assert.IsType<SceneListItem>(_viewModel.SelectedScene);

        SelectionState originalSelection = _selection.Current;

        _history.Edit("Rename scene", project =>
        {
            project.FindScene(scene.Id)!.Name = "Renamed";
        });

        SceneListItem currentRow = Assert.Single(_viewModel.Items);

        Assert.Equal("Renamed", currentRow.Name);
        Assert.Equal(scene.Id, currentRow.SceneId);
        Assert.NotSame(originalRow, currentRow);
        Assert.Same(currentRow, _viewModel.SelectedScene);
        Assert.Same(originalSelection, _selection.Current);
        Assert.Equal(block.Id, _selection.Current.BlockId);
    }

    [Fact]
    public void ConservativeRefresh_IgnoresBindingResetsAndUsesCurrentRow()
    {
        _project.AddScene("First");
        Scene second = _project.AddScene("Second");
        DialogueBlock block = AddDialogue(second);
        ActivateProject();
        _selection.SelectBlock(second.Id, block.Id);

        SceneListItem originalRow =
            Assert.IsType<SceneListItem>(_viewModel.SelectedScene);

        SelectionState originalSelection = _selection.Current;

        _viewModel.PropertyChanged += (_, eventArgs) =>
        {
            if (eventArgs.PropertyName == nameof(SceneListViewModel.Items))
            {
                _viewModel.SelectedScene = null;
                _viewModel.SelectedScene = _viewModel.Items[0];
            }
        };

        _history.Edit("Conservative notification", _ => { });

        SceneListItem currentRow = _viewModel.Items[1];

        Assert.Equal(originalRow, currentRow);
        Assert.NotSame(originalRow, currentRow);
        Assert.Same(currentRow, _viewModel.SelectedScene);
        Assert.Same(originalSelection, _selection.Current);
        Assert.Equal(block.Id, _selection.Current.BlockId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InvalidRowSelection_PreservesWorkspace(bool useNull)
    {
        Scene first = _project.AddScene("First");
        Scene second = _project.AddScene("Second");
        ActivateProject();
        _selection.SelectScene(first.Id);

        SelectionState originalSelection = _selection.Current;
        SceneListItem originalRow = _viewModel.Items[0];

        SceneListItem? invalidRow = useNull
            ? null
            : new SceneListItem(second.Id, second.Name, false);

        _viewModel.SelectedScene = invalidRow;

        Assert.Same(originalSelection, _selection.Current);
        Assert.Same(originalRow, _viewModel.SelectedScene);
        Assert.False(_session.IsModified);
    }

    [Fact]
    public void SelectingMissingScene_PreservesWorkspace()
    {
        Scene scene = _project.AddScene("Scene");
        ActivateProject();
        _selection.SelectScene(scene.Id);

        SelectionState originalSelection = _selection.Current;
        SceneListItem originalRow = Assert.Single(_viewModel.Items);

        _viewModel.SelectScene("scene_missing");

        Assert.Same(originalSelection, _selection.Current);
        Assert.Same(originalRow, _viewModel.SelectedScene);
        Assert.False(_session.IsModified);
    }

    [Theory]
    [InlineData(3, 0, 0)]
    [InlineData(3, 1, 1)]
    [InlineData(3, 2, 1)]
    [InlineData(1, 0, -1)]
    public void RemovingSelectedScene_SelectsNeighbourOrSection(int sceneCount, int selectedIndex, int expectedIndex)
    {
        List<Scene> scenes = [];

        for (int index = 0; index < sceneCount; index++)
        {
            scenes.Add(_project.AddScene($"Scene {index + 1}"));
        }

        Scene selected = scenes[selectedIndex];
        DialogueBlock block = AddDialogue(selected);

        ActivateProject();
        _selection.SelectBlock(selected.Id, block.Id);

        _history.Edit("Delete scene", project => project.RemoveScene(selected.Id));

        Assert.Equal(sceneCount - 1, _viewModel.Items.Count);
        Assert.Equal(ProjectSection.Scenes, _selection.Current.Section);
        Assert.Null(_selection.Current.BlockId);

        if (expectedIndex < 0)
        {
            Assert.True(_viewModel.IsEmpty);
            Assert.Null(_selection.Current.SceneId);
            Assert.Null(_viewModel.SelectedScene);
            return;
        }

        SceneListItem expectedRow = _viewModel.Items[expectedIndex];

        Assert.False(_viewModel.IsEmpty);
        Assert.Equal(expectedRow.SceneId, _selection.Current.SceneId);
        Assert.Same(expectedRow, _viewModel.SelectedScene);
    }

    [Fact]
    public void RemovingOtherScene_PreservesSelectedBlock()
    {
        Scene selected = _project.AddScene("Selected");
        Scene other = _project.AddScene("Other");
        DialogueBlock block = AddDialogue(selected);

        ActivateProject();
        _selection.SelectBlock(selected.Id, block.Id);

        SelectionState originalSelection = _selection.Current;

        _history.Edit("Delete scene", project => project.RemoveScene(other.Id));

        Assert.Same(originalSelection, _selection.Current);
        Assert.Equal(block.Id, _selection.Current.BlockId);
        Assert.Equal(selected.Id, Assert.Single(_viewModel.Items).SceneId);
        Assert.Same(_viewModel.Items[0], _viewModel.SelectedScene);
    }

    [Fact]
    public void HistoryRefresh_PreservesNavigationToOtherSection()
    {
        Scene scene = _project.AddScene("Original");
        ActivateProject();
        _selection.SelectSection(ProjectSection.Characters);

        SelectionState originalSelection = _selection.Current;

        _history.Edit("Rename scene", project =>
        {
            project.FindScene(scene.Id)!.Name = "Renamed";
        });

        Assert.Equal("Renamed", Assert.Single(_viewModel.Items).Name);
        Assert.Same(originalSelection, _selection.Current);
        Assert.Null(_viewModel.SelectedScene);
    }

    [Fact]
    public void ProjectReplacement_WithMainViewModel_ResetsMatchingSceneAndBlockSelection()
    {
        Scene original = _project.AddScene("Original");
        DialogueBlock block = AddDialogue(original);
        ActivateProject();

        using FileMenuViewModel fileMenu = CreateFileMenu(_session);
        using ScenesPanelViewModel scenesPanel = CreateScenesPanel(_viewModel);

        ProjectPanelViewModel projectPanel = new(_selection);

        using MainViewModel main = new(_selection, projectPanel, _session, fileMenu, scenesPanel);

        _selection.SelectBlock(original.Id, block.Id);
        SceneListItem originalRow = Assert.Single(_viewModel.Items);

        Project replacement = new() { Title = "Replacement story" };
        Scene replacementScene = replacement.AddScene("Replacement scene");

        Assert.Equal(original.Id, replacementScene.Id);

        PassThroughProjectHistory replacementHistory = new(replacement);
        string replacementFolder = Path.Combine(_projectFolder, "replacement");

        _session.SetProject(replacementHistory, replacementFolder, isSaved: true);

        Assert.Equal("Replacement scene", Assert.Single(_viewModel.Items).Name);
        Assert.Equal(ProjectSection.Scenes, _selection.Current.Section);
        Assert.Null(_selection.Current.SceneId);
        Assert.Null(_selection.Current.BlockId);
        Assert.Null(_viewModel.SelectedScene);
        Assert.Equal("Replacement story - Novelly", main.WindowTitle);
        Assert.False(_session.IsModified);

        _viewModel.SelectedScene = originalRow;

        Assert.Null(_selection.Current.SceneId);
        Assert.Null(_viewModel.SelectedScene);
    }

    [Fact]
    public void Dispose_StopsObservingAndRejectsFurtherSelection()
    {
        Scene first = _project.AddScene("First");
        Scene second = _project.AddScene("Second");
        ActivateProject();
        _selection.SelectScene(first.Id);

        IReadOnlyList<SceneListItem> originalItems = _viewModel.Items;
        SceneListItem? originalSelectedRow = _viewModel.SelectedScene;
        SceneListItem otherRow = _viewModel.Items[1];

        int notifications = 0;
        _viewModel.PropertyChanged += (_, _) => notifications++;

        _viewModel.Dispose();

        _history.Edit("Add scene", project => project.AddScene("Added"));
        _selection.SelectSection(ProjectSection.Characters);

        _viewModel.SelectScene(second.Id);
        _viewModel.SelectedScene = otherRow;
        _viewModel.Dispose();

        Assert.Same(originalItems, _viewModel.Items);
        Assert.Same(originalSelectedRow, _viewModel.SelectedScene);
        Assert.Equal(ProjectSection.Characters, _selection.Current.Section);
        Assert.Null(_selection.Current.SceneId);
        Assert.Equal(0, notifications);
        Assert.True(_session.HasProject);
    }

    public void Dispose()
    {
        _viewModel.Dispose();
        _history.Dispose();
        _session.Dispose();
    }

    private void ActivateProject()
    {
        PassThroughProjectHistory history = new(_project);
        _session.SetProject(history, _projectFolder, isSaved: true);
    }

    private DialogueBlock AddDialogue(Scene scene)
    {
        DialogueBlock block = new()
        {
            CharacterId = _project.AddCharacter("Alex").Id,
            Text = "Hello."
        };

        scene.Blocks.Add(block);

        return block;
    }

    private static FileMenuViewModel CreateFileMenu(ProjectSession session)
    {
        IProjectFileAction action = Substitute.For<IProjectFileAction>();

        return new FileMenuViewModel(session, action, action, action, action, action);
    }

    private ScenesPanelViewModel CreateScenesPanel(SceneListViewModel sceneList)
    {
        ICreateSceneInteraction creation = Substitute.For<ICreateSceneInteraction>();
        IRenameSceneInteraction rename = Substitute.For<IRenameSceneInteraction>();
        IDeleteSceneInteraction deletion = Substitute.For<IDeleteSceneInteraction>();
        ISceneEditResultPresenter results = Substitute.For<ISceneEditResultPresenter>();

        SceneManagementService management = new(_session, _history);
        SceneOrderingInteraction ordering = new(_session, management);
        SceneInteractionCoordinator interactions = new(creation, rename, deletion, results, ordering);

        return new ScenesPanelViewModel(sceneList, interactions);
    }
}