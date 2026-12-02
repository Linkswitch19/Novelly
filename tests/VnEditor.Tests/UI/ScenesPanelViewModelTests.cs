using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using NSubstitute;
using VnEditor.AppService.History;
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
/// Verifica disponibilità e delega dei comandi del pannello delle scene.
/// Controlla selezione, operazioni senza cambiamenti, concorrenza,
/// recupero dagli errori e annullamento al rilascio del pannello.
/// </summary>
public sealed class ScenesPanelViewModelTests : IDisposable
{
    private readonly Project _project = new() { Title = "Story" };
    private readonly ProjectSession _session = new();
    private readonly WorkspaceSelection _selection = new();

    private readonly ICreateSceneInteraction _creation =
        Substitute.For<ICreateSceneInteraction>();

    private readonly IRenameSceneInteraction _rename =
        Substitute.For<IRenameSceneInteraction>();

    private readonly IDeleteSceneInteraction _deletion =
        Substitute.For<IDeleteSceneInteraction>();

    private readonly ISceneEditResultPresenter _results =
        Substitute.For<ISceneEditResultPresenter>();

    private readonly SessionProjectHistory _history;
    private readonly SceneManagementService _management;
    private readonly SceneListViewModel _sceneList;
    private readonly ScenesPanelViewModel _viewModel;

    private readonly string _projectFolder =
        Path.Combine(Path.GetTempPath(), "NovellyScenesPanelTests");

    public ScenesPanelViewModelTests()
    {
        _selection.SelectSection(ProjectSection.Scenes);

        _history = new SessionProjectHistory(_session);
        _management = new SceneManagementService(_session, _history);
        _sceneList = new SceneListViewModel(_session, _history, _selection);

        SetInteractionResult(null);

        _results.PresentAsync(
            Arg.Any<SceneEditResult>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        SceneOrderingInteraction ordering = new(_session, _management);
        SceneInteractionCoordinator interactions = new(_creation, _rename, _deletion, _results, ordering);

        _viewModel = new ScenesPanelViewModel(_sceneList, interactions);
    }

    [Fact]
    public async Task EmptySession_DisablesCommandsAndSkipsInteractions()
    {
        AssertCommandsDisabled();

        await _viewModel.CreateCommand.ExecuteAsync(null);
        await _viewModel.RenameCommand.ExecuteAsync(null);
        await _viewModel.DeleteCommand.ExecuteAsync(null);

        Assert.False(_viewModel.IsBusy);
        await AssertNoInteractionsAsync();
    }

    [Fact]
    public async Task ActiveProjectWithoutSelection_EnablesOnlyCreation()
    {
        _project.AddScene("Existing");
        ActivateProject();

        Assert.True(_viewModel.CreateCommand.CanExecute(null));
        Assert.False(_viewModel.RenameCommand.CanExecute(null));
        Assert.False(_viewModel.DeleteCommand.CanExecute(null));

        await _viewModel.RenameCommand.ExecuteAsync(null);
        await _viewModel.DeleteCommand.ExecuteAsync(null);

        await AssertNoInteractionsAsync();
    }

    [Fact]
    public void SelectionChanges_UpdateCommandAvailability()
    {
        Scene scene = _project.AddScene("Existing");
        ActivateProject();

        int notifications = 0;

        _viewModel.RenameCommand.CanExecuteChanged += (_, _) => notifications++;
        _viewModel.DeleteCommand.CanExecuteChanged += (_, _) => notifications++;

        _sceneList.SelectScene(scene.Id);

        Assert.True(_viewModel.RenameCommand.CanExecute(null));
        Assert.True(_viewModel.DeleteCommand.CanExecute(null));
        Assert.True(notifications > 0);

        int previousNotifications = notifications;

        _selection.SelectSection(ProjectSection.Characters);

        Assert.False(_viewModel.RenameCommand.CanExecute(null));
        Assert.False(_viewModel.DeleteCommand.CanExecute(null));
        Assert.True(notifications > previousNotifications);
        Assert.False(_session.IsModified);
    }

    [Fact]
    public async Task SuccessfulCreation_SelectsCreatedScene()
    {
        Scene selected = _project.AddScene("Selected");
        DialogueBlock block = AddDialogue(selected);

        ActivateProject();
        _selection.SelectBlock(selected.Id, block.Id);

        _creation.ExecuteAsync(Arg.Any<CancellationToken>())
            .Returns(_ => ExecuteEditAsync(new CreateSceneCommand("Created")));

        await _viewModel.CreateCommand.ExecuteAsync(null);

        Scene created = _project.Scenes.Single(scene => scene.Name == "Created");

        Assert.Equal(created.Id, _selection.Current.SceneId);
        Assert.Null(_selection.Current.BlockId);
        Assert.Equal(created.Id, _sceneList.SelectedScene?.SceneId);
        Assert.False(_viewModel.IsBusy);
        Assert.True(_session.IsModified);

        await _creation.Received(1).ExecuteAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SuccessfulRename_PreservesSelectedBlock()
    {
        Scene selected = _project.AddScene("Selected");
        DialogueBlock block = AddDialogue(selected);

        ActivateProject();
        _selection.SelectBlock(selected.Id, block.Id);

        SelectionState originalSelection = _selection.Current;

        _rename.ExecuteAsync(selected.Id, Arg.Any<CancellationToken>())
            .Returns(_ => ExecuteEditAsync(
                new RenameSceneCommand(selected.Id, "Renamed")));

        await _viewModel.RenameCommand.ExecuteAsync(null);

        Assert.Equal("Renamed", selected.Name);
        Assert.Equal("Renamed", _sceneList.SelectedScene?.Name);
        Assert.Same(originalSelection, _selection.Current);
        Assert.Equal(block.Id, _selection.Current.BlockId);
        Assert.False(_viewModel.IsBusy);
        Assert.True(_session.IsModified);

        await _rename.Received(1).ExecuteAsync(
            selected.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SuccessfulDeletion_UsesNeighbourSelectionFromList()
    {
        Scene first = _project.AddScene("First");
        Scene selected = _project.AddScene("Selected");
        Scene next = _project.AddScene("Next");
        DialogueBlock block = AddDialogue(selected);

        ActivateProject();
        _selection.SelectBlock(selected.Id, block.Id);

        _deletion.ExecuteAsync(selected.Id, Arg.Any<CancellationToken>())
            .Returns(_ => ExecuteEditAsync(new DeleteSceneCommand(selected.Id)));

        await _viewModel.DeleteCommand.ExecuteAsync(null);

        Assert.Null(_project.FindScene(selected.Id));
        Assert.Equal(next.Id, _selection.Current.SceneId);
        Assert.Null(_selection.Current.BlockId);
        Assert.Equal(next.Id, _sceneList.SelectedScene?.SceneId);
        Assert.Equal(first.Id, _project.StartSceneId);
        Assert.False(_viewModel.IsBusy);
        Assert.True(_session.IsModified);

        await _deletion.Received(1).ExecuteAsync(
            selected.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SetStartScene_UpdatesBadgeAndPreservesSelectedBlock()
    {
        Scene opening = _project.AddScene("Opening");
        Scene alternate = _project.AddScene("Alternate");
        DialogueBlock block = AddDialogue(alternate);

        ActivateProject();
        _selection.SelectBlock(alternate.Id, block.Id);
        SelectionState originalSelection = _selection.Current;

        Assert.True(_viewModel.SetStartSceneCommand.CanExecute(null));

        await _viewModel.SetStartSceneCommand.ExecuteAsync(null);

        Assert.Equal(alternate.Id, _project.StartSceneId);
        Assert.Same(originalSelection, _selection.Current);
        Assert.Equal(block.Id, _selection.Current.BlockId);
        Assert.False(_sceneList.Items.Single(item => item.SceneId == opening.Id).IsStartScene);

        SceneListItem selectedRow = Assert.IsType<SceneListItem>(_sceneList.SelectedScene);
        Assert.Equal(alternate.Id, selectedRow.SceneId);
        Assert.True(selectedRow.IsStartScene);
        Assert.False(_viewModel.SetStartSceneCommand.CanExecute(null));
        Assert.True(_session.IsModified);

        long revision = _session.CaptureSavePoint();
        await _viewModel.SetStartSceneCommand.ExecuteAsync(null);

        Assert.Equal(revision, _session.CaptureSavePoint());
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(3, 2)]
    public void DropScene_MovesToEitherEndAndPreservesSelectedBlock(int insertionIndex, int expectedIndex)
    {
        Scene selected = _project.AddScene("Selected");
        Scene moving = _project.AddScene("Moving");
        Scene last = _project.AddScene("Last");
        DialogueBlock block = AddDialogue(selected);

        ActivateProject();
        _selection.SelectBlock(selected.Id, block.Id);
        SelectionState originalSelection = _selection.Current;
        long revision = _session.CaptureSavePoint();

        SceneDragRequest request = Assert.IsType<SceneDragRequest>(_viewModel.BeginMove(_sceneList.Items[1]));

        Assert.False(_viewModel.CanDropScene(request, 1));
        Assert.False(_viewModel.CanDropScene(request, 2));
        Assert.False(_viewModel.DropScene(request, 1));
        Assert.False(_viewModel.DropScene(request, 2));
        Assert.Equal(revision, _session.CaptureSavePoint());
        Assert.False(_session.IsModified);

        Assert.True(_viewModel.CanDropScene(request, insertionIndex));
        Assert.True(_viewModel.DropScene(request, insertionIndex));

        Assert.Same(moving, _project.Scenes[expectedIndex]);
        Assert.Equal(
            new[] { selected.Id, last.Id },
            _project.Scenes.Where(scene => scene.Id != moving.Id).Select(scene => scene.Id));
        Assert.Equal(
            _project.Scenes.Select(scene => scene.Id),
            _sceneList.Items.Select(item => item.SceneId));
        Assert.Equal(selected.Id, _project.StartSceneId);
        Assert.Equal(selected.Id, _sceneList.SelectedScene?.SceneId);
        Assert.Same(originalSelection, _selection.Current);
        Assert.Equal(block.Id, _selection.Current.BlockId);
        Assert.True(_session.IsModified);
    }

    [Fact]
    public void DropScene_RejectsDragFromPreviousProjectEvenWhenIdsMatch()
    {
        _project.AddScene("First");
        Scene moving = _project.AddScene("Second");
        ActivateProject();

        SceneDragRequest request = Assert.IsType<SceneDragRequest>(_viewModel.BeginMove(_sceneList.Items[1]));

        Project replacement = new() { Title = "Replacement story" };
        Scene first = replacement.AddScene("Replacement first");
        Scene second = replacement.AddScene("Replacement second");
        Assert.Equal(moving.Id, second.Id);

        _session.SetProject(new PassThroughProjectHistory(replacement), _projectFolder, isSaved: true);
        long revision = _session.CaptureSavePoint();

        Assert.True(_viewModel.CanMoveScenes);
        Assert.False(_viewModel.CanDropScene(request, 0));
        Assert.False(_viewModel.DropScene(request, 0));
        Assert.Same(first, replacement.Scenes[0]);
        Assert.Same(second, replacement.Scenes[1]);
        Assert.Equal(revision, _session.CaptureSavePoint());
        Assert.False(_session.IsModified);
    }

    [Theory]
    [InlineData("create", null)]
    [InlineData("create", SceneEditStatus.InvalidName)]
    [InlineData("rename", null)]
    [InlineData("rename", SceneEditStatus.Unchanged)]
    [InlineData("delete", null)]
    [InlineData("delete", SceneEditStatus.Referenced)]
    public async Task OperationsWithoutChanges_PreserveProjectAndSelection(string operation, SceneEditStatus? status)
    {
        Scene selected = _project.AddScene("Selected");
        DialogueBlock block = AddDialogue(selected);

        ActivateProject();
        _selection.SelectBlock(selected.Id, block.Id);

        string? sceneId = operation == "create" ? null : selected.Id;

        SceneEditResult? result = status.HasValue
            ? new SceneEditResult(status.Value, sceneId)
            : null;

        SetInteractionResult(result);

        SelectionState originalSelection = _selection.Current;
        IReadOnlyList<SceneListItem> originalItems = _sceneList.Items;
        long revision = _session.CaptureSavePoint();

        await GetCommand(operation).ExecuteAsync(null);

        Assert.Same(originalSelection, _selection.Current);
        Assert.Same(originalItems, _sceneList.Items);
        Assert.Same(selected, Assert.Single(_project.Scenes));
        Assert.Equal("Selected", selected.Name);
        Assert.Equal(revision, _session.CaptureSavePoint());
        Assert.False(_session.IsModified);
        Assert.False(_viewModel.IsBusy);
    }

    [Fact]
    public async Task PendingOperation_BlocksOtherCommandsUntilCompletion()
    {
        _project.AddScene("Opening");
        Scene selected = _project.AddScene("Selected");
        ActivateProject();
        _sceneList.SelectScene(selected.Id);

        SceneListItem selectedRow = Assert.IsType<SceneListItem>(_sceneList.SelectedScene);
        SceneDragRequest request = Assert.IsType<SceneDragRequest>(_viewModel.BeginMove(selectedRow));
        Assert.True(_viewModel.SetStartSceneCommand.CanExecute(null));

        TaskCompletionSource<SceneEditResult?> completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        _creation.ExecuteAsync(Arg.Any<CancellationToken>())
            .Returns(completion.Task);

        Task execution = _viewModel.CreateCommand.ExecuteAsync(null);

        try
        {
            Assert.True(_viewModel.IsBusy);
            AssertCommandsDisabled();
            Assert.Null(_viewModel.BeginMove(selectedRow));
            Assert.False(_viewModel.DropScene(request, 0));
            await _viewModel.SetStartSceneCommand.ExecuteAsync(null);
            await _viewModel.RenameCommand.ExecuteAsync(null);
            await _viewModel.DeleteCommand.ExecuteAsync(null);
            await _viewModel.CreateCommand.ExecuteAsync(null);

            Assert.True(_viewModel.IsBusy);
        }
        finally
        {
            completion.TrySetResult(null);
            await execution;
        }

        Assert.False(_viewModel.IsBusy);
        Assert.True(_viewModel.CreateCommand.CanExecute(null));
        Assert.True(_viewModel.RenameCommand.CanExecute(null));
        Assert.True(_viewModel.DeleteCommand.CanExecute(null));
        Assert.True(_viewModel.SetStartSceneCommand.CanExecute(null));
        Assert.True(_viewModel.CanMoveScenes);
        Assert.False(_session.IsModified);

        await _creation.Received(1).ExecuteAsync(Arg.Any<CancellationToken>());

        await _rename.DidNotReceive().ExecuteAsync(
            Arg.Any<string>(), Arg.Any<CancellationToken>());

        await _deletion.DidNotReceive().ExecuteAsync(
            Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task OperationFailure_RestoresCommandsAndAllowsRetry()
    {
        Scene selected = _project.AddScene("Selected");
        ActivateProject();
        _sceneList.SelectScene(selected.Id);

        InvalidOperationException expected = new("Interaction failed.");

        _creation.ExecuteAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromException<SceneEditResult?>(expected));

        InvalidOperationException actual =
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => _viewModel.CreateCommand.ExecuteAsync(null));

        Assert.Same(expected, actual);
        Assert.False(_viewModel.IsBusy);
        Assert.True(_viewModel.CreateCommand.CanExecute(null));
        Assert.True(_viewModel.RenameCommand.CanExecute(null));
        Assert.True(_viewModel.DeleteCommand.CanExecute(null));

        _creation.ExecuteAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<SceneEditResult?>(null));

        await _viewModel.CreateCommand.ExecuteAsync(null);

        Assert.False(_viewModel.IsBusy);
        Assert.False(_session.IsModified);
        Assert.Equal(selected.Id, _selection.Current.SceneId);
    }

    [Fact]
    public async Task Dispose_IgnoresLateResultOfAlreadyCommittedCreation()
    {
        Scene selected = _project.AddScene("Selected");
        ActivateProject();
        _sceneList.SelectScene(selected.Id);

        SelectionState originalSelection = _selection.Current;
        CancellationToken receivedToken = default;

        TaskCompletionSource<SceneEditResult?> completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        _creation.ExecuteAsync(Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                receivedToken = call.ArgAt<CancellationToken>(0);
                return completion.Task;
            });

        Task execution = _viewModel.CreateCommand.ExecuteAsync(null);

        try
        {
            Assert.True(receivedToken.CanBeCanceled);

            SceneEditResult committedResult = _management.Execute(
                new CreateSceneCommand("Created"), _session.CaptureSavePoint());

            Assert.Equal(SceneEditStatus.Succeeded, committedResult.Status);

            _viewModel.Dispose();

            Assert.True(receivedToken.IsCancellationRequested);

            completion.SetResult(committedResult);
            await execution;

            Assert.Same(originalSelection, _selection.Current);
            Assert.Equal(selected.Id, _sceneList.SelectedScene?.SceneId);
            Assert.Equal(2, _project.Scenes.Count);
            Assert.True(_session.IsModified);
            AssertCommandsDisabled();
        }
        finally
        {
            completion.TrySetResult(null);
            await execution;
        }
    }

    [Fact]
    public async Task Dispose_CancelsPendingTokenAndHandlesTaskCancellation()
    {
        Scene selected = _project.AddScene("Selected");
        ActivateProject();
        _sceneList.SelectScene(selected.Id);

        SelectionState originalSelection = _selection.Current;
        long revision = _session.CaptureSavePoint();
        CancellationToken receivedToken = default;

        TaskCompletionSource<SceneEditResult?> completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        _creation.ExecuteAsync(Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                receivedToken = call.ArgAt<CancellationToken>(0);
                return completion.Task;
            });

        Task execution = _viewModel.CreateCommand.ExecuteAsync(null);

        try
        {
            _viewModel.Dispose();

            Assert.True(receivedToken.IsCancellationRequested);

            completion.TrySetCanceled(receivedToken);
            await execution;

            Assert.False(_viewModel.IsBusy);
            Assert.Same(originalSelection, _selection.Current);
            Assert.Equal(revision, _session.CaptureSavePoint());
            Assert.False(_session.IsModified);
            AssertCommandsDisabled();
        }
        finally
        {
            completion.TrySetResult(null);
            await execution;
        }
    }

    [Fact]
    public async Task Dispose_StopsObservingListAndRejectsFurtherCommands()
    {
        Scene first = _project.AddScene("First");
        Scene second = _project.AddScene("Second");
        ActivateProject();
        _sceneList.SelectScene(first.Id);

        _viewModel.Dispose();

        int notifications = 0;

        _viewModel.CreateCommand.CanExecuteChanged += (_, _) => notifications++;
        _viewModel.RenameCommand.CanExecuteChanged += (_, _) => notifications++;
        _viewModel.DeleteCommand.CanExecuteChanged += (_, _) => notifications++;

        _history.Edit("Add scene", project => project.AddScene("Added"));
        _sceneList.SelectScene(second.Id);

        Assert.Equal(0, notifications);

        SelectionState currentSelection = _selection.Current;

        await _viewModel.CreateCommand.ExecuteAsync(null);
        await _viewModel.RenameCommand.ExecuteAsync(null);
        await _viewModel.DeleteCommand.ExecuteAsync(null);

        AssertCommandsDisabled();
        Assert.Same(currentSelection, _selection.Current);
        Assert.Equal(3, _sceneList.Items.Count);

        await AssertNoInteractionsAsync();
    }

    public void Dispose()
    {
        _viewModel.Dispose();
        _sceneList.Dispose();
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

    private Task<SceneEditResult?> ExecuteEditAsync(ISceneEditCommand command)
    {
        SceneEditResult result =
            _management.Execute(command, _session.CaptureSavePoint());

        return Task.FromResult<SceneEditResult?>(result);
    }

    private void SetInteractionResult(SceneEditResult? result)
    {
        _creation.ExecuteAsync(Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<SceneEditResult?>(result));

        _rename.ExecuteAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<SceneEditResult?>(result));

        _deletion.ExecuteAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<SceneEditResult?>(result));
    }

    private IAsyncRelayCommand GetCommand(string operation)
    {
        return operation switch
        {
            "create" => _viewModel.CreateCommand,
            "rename" => _viewModel.RenameCommand,
            "delete" => _viewModel.DeleteCommand,
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
    }

    private void AssertCommandsDisabled()
    {
        Assert.False(_viewModel.CreateCommand.CanExecute(null));
        Assert.False(_viewModel.RenameCommand.CanExecute(null));
        Assert.False(_viewModel.DeleteCommand.CanExecute(null));
        Assert.False(_viewModel.SetStartSceneCommand.CanExecute(null));
        Assert.False(_viewModel.CanMoveScenes);
    }

    private async Task AssertNoInteractionsAsync()
    {
        await _creation.DidNotReceive().ExecuteAsync(Arg.Any<CancellationToken>());

        await _rename.DidNotReceive().ExecuteAsync(
            Arg.Any<string>(), Arg.Any<CancellationToken>());

        await _deletion.DidNotReceive().ExecuteAsync(
            Arg.Any<string>(), Arg.Any<CancellationToken>());
    }
}