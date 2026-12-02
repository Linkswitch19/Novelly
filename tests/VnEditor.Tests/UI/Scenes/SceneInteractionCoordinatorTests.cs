using System;
using System.Threading;
using System.Threading.Tasks;
using NSubstitute;
using VnEditor.AppService.Scenes;
using VnEditor.UI.Scenes;
using Xunit;
using System.IO;
using VnEditor.AppService.History;
using VnEditor.AppService.Sessions;
using VnEditor.Domain;
using VnEditor.Domain.Scenes;
using VnEditor.Infrastructure.History;

namespace VnEditor.Tests.UI.Scenes;

/// <summary>
/// Verifica la delega ai flussi dedicati e la presentazione degli esiti.
/// Controlla annullamento, attesa dei collaboratori e propagazione
/// degli errori, preservando i risultati già restituiti.
/// </summary>
public sealed class SceneInteractionCoordinatorTests : IDisposable
{
    private const string SceneId = "scene_42";

    private readonly ICreateSceneInteraction _creation =
        Substitute.For<ICreateSceneInteraction>();

    private readonly IRenameSceneInteraction _rename =
        Substitute.For<IRenameSceneInteraction>();

    private readonly IDeleteSceneInteraction _deletion =
        Substitute.For<IDeleteSceneInteraction>();

    private readonly ISceneEditResultPresenter _results =
        Substitute.For<ISceneEditResultPresenter>();
    private readonly ProjectSession _session = new();
    private readonly SessionProjectHistory _history;
    private readonly SceneInteractionCoordinator _coordinator;

    public SceneInteractionCoordinatorTests()
    {
        SetInteractionResult(null);

        _results.PresentAsync(
            Arg.Any<SceneEditResult>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        _history = new SessionProjectHistory(_session);
        SceneManagementService management = new(_session, _history);
        SceneOrderingInteraction ordering = new(_session, management);

        _coordinator = new SceneInteractionCoordinator(_creation, _rename, _deletion, _results, ordering);
    }

    [Fact]
    public async Task Create_DelegatesTokenAndPresentsSameResult()
    {
        SceneEditResult expected = new(SceneEditStatus.Succeeded, SceneId);
        SetInteractionResult(expected);

        using CancellationTokenSource cancellation = new();

        SceneEditResult? actual =
            await _coordinator.CreateAsync(cancellation.Token);

        Assert.Same(expected, actual);

        await _creation.Received(1).ExecuteAsync(cancellation.Token);

        await _rename.DidNotReceive().ExecuteAsync(
            Arg.Any<string>(), Arg.Any<CancellationToken>());

        await _deletion.DidNotReceive().ExecuteAsync(
            Arg.Any<string>(), Arg.Any<CancellationToken>());

        await _results.Received(1).PresentAsync(
            Arg.Is<SceneEditResult>(result => ReferenceEquals(result, expected)),
            cancellation.Token);
    }

    [Fact]
    public async Task Rename_DelegatesIdAndTokenAndPresentsUnchangedResult()
    {
        SceneEditResult expected = new(SceneEditStatus.Unchanged, SceneId);
        SetInteractionResult(expected);

        using CancellationTokenSource cancellation = new();

        SceneEditResult? actual =
            await _coordinator.RenameAsync(SceneId, cancellation.Token);

        Assert.Same(expected, actual);

        await _rename.Received(1).ExecuteAsync(SceneId, cancellation.Token);

        await _creation.DidNotReceive().ExecuteAsync(
            Arg.Any<CancellationToken>());

        await _deletion.DidNotReceive().ExecuteAsync(
            Arg.Any<string>(), Arg.Any<CancellationToken>());

        await _results.Received(1).PresentAsync(
            Arg.Is<SceneEditResult>(result => ReferenceEquals(result, expected)),
            cancellation.Token);
    }

    [Fact]
    public async Task Delete_DelegatesIdAndTokenAndPresentsRejectedResult()
    {
        SceneEditResult expected = new(SceneEditStatus.Referenced, SceneId);
        SetInteractionResult(expected);

        using CancellationTokenSource cancellation = new();

        SceneEditResult? actual =
            await _coordinator.DeleteAsync(SceneId, cancellation.Token);

        Assert.Same(expected, actual);

        await _deletion.Received(1).ExecuteAsync(SceneId, cancellation.Token);

        await _creation.DidNotReceive().ExecuteAsync(
            Arg.Any<CancellationToken>());

        await _rename.DidNotReceive().ExecuteAsync(
            Arg.Any<string>(), Arg.Any<CancellationToken>());

        await _results.Received(1).PresentAsync(
            Arg.Is<SceneEditResult>(result => ReferenceEquals(result, expected)),
            cancellation.Token);
    }

    [Fact]
    public async Task SetStartScene_UpdatesProjectAndPresentsResult()
    {
        Project project = new() { Title = "Story" };
        project.AddScene("Opening");
        Scene alternate = project.AddScene("Alternate opening");
        _session.SetProject(new PassThroughProjectHistory(project), Path.GetTempPath(), isSaved: true);

        using CancellationTokenSource cancellation = new();

        SceneEditResult result = Assert.IsType<SceneEditResult>(
            await _coordinator.SetStartSceneAsync(alternate.Id, cancellation.Token));

        Assert.Equal(SceneEditStatus.Succeeded, result.Status);
        Assert.Equal(alternate.Id, project.StartSceneId);

        await _results.Received(1).PresentAsync(
            Arg.Is<SceneEditResult>(received => ReferenceEquals(received, result)),
            cancellation.Token);
    }

    [Fact]
    public async Task MoveScene_UpdatesOrderWithoutPresentingResult()
    {
        Project project = new() { Title = "Story" };
        Scene opening = project.AddScene("Opening");
        Scene alternate = project.AddScene("Alternate opening");
        _session.SetProject(new PassThroughProjectHistory(project), Path.GetTempPath(), isSaved: true);

        SceneDragRequest request = Assert.IsType<SceneDragRequest>(_coordinator.BeginMove(alternate.Id));

        SceneEditResult result = _coordinator.MoveScene(request, 0);

        Assert.Equal(SceneEditStatus.Succeeded, result.Status);
        Assert.Same(alternate, project.Scenes[0]);
        Assert.Same(opening, project.Scenes[1]);
        Assert.Equal(opening.Id, project.StartSceneId);

        await AssertPresenterNotCalledAsync();
    }

    [Theory]
    [InlineData("Create")]
    [InlineData("Rename")]
    [InlineData("Delete")]
    public async Task CancelledInteraction_ReturnsNullWithoutPresentation(string operation)
    {
        SceneEditResult? result = await ExecuteAsync(operation);

        Assert.Null(result);

        await AssertPresenterNotCalledAsync();
    }

    [Theory]
    [InlineData("Create")]
    [InlineData("Rename")]
    [InlineData("Delete")]
    public async Task CancellationBeforeStarting_SkipsAllCollaborators(string operation)
    {
        SetInteractionResult(new SceneEditResult(SceneEditStatus.Succeeded, SceneId));

        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        SceneEditResult? result =
            await ExecuteAsync(operation, cancellation.Token);

        Assert.Null(result);

        await _creation.DidNotReceive().ExecuteAsync(
            Arg.Any<CancellationToken>());

        await _rename.DidNotReceive().ExecuteAsync(
            Arg.Any<string>(), Arg.Any<CancellationToken>());

        await _deletion.DidNotReceive().ExecuteAsync(
            Arg.Any<string>(), Arg.Any<CancellationToken>());

        await AssertPresenterNotCalledAsync();
    }

    [Fact]
    public async Task PendingInteraction_DefersPresentationUntilResultArrives()
    {
        TaskCompletionSource<SceneEditResult?> completion =
            PreparePendingInteraction();

        SceneEditResult expected = new(SceneEditStatus.StaleContext, SceneId);
        Task<SceneEditResult?> execution = _coordinator.CreateAsync();

        try
        {
            Assert.False(execution.IsCompleted);

            await AssertPresenterNotCalledAsync();

            completion.SetResult(expected);

            SceneEditResult? actual = await execution;

            Assert.Same(expected, actual);

            await _results.Received(1).PresentAsync(
                Arg.Is<SceneEditResult>(result => ReferenceEquals(result, expected)),
                CancellationToken.None);
        }
        finally
        {
            completion.TrySetResult(null);
            await execution;
        }
    }

    [Theory]
    [InlineData("Create")]
    [InlineData("Rename")]
    [InlineData("Delete")]
    public async Task CancellationDuringInteraction_PreservesResultWithoutPresentation(string operation)
    {
        TaskCompletionSource<SceneEditResult?> completion =
            PreparePendingInteraction();

        SceneEditResult expected = new(SceneEditStatus.Succeeded, SceneId);

        using CancellationTokenSource cancellation = new();

        Task<SceneEditResult?> execution =
            ExecuteAsync(operation, cancellation.Token);

        try
        {
            Assert.False(execution.IsCompleted);

            cancellation.Cancel();
            completion.SetResult(expected);

            SceneEditResult? actual = await execution;

            Assert.Same(expected, actual);

            await AssertPresenterNotCalledAsync();
        }
        finally
        {
            completion.TrySetResult(null);
            await execution;
        }
    }

    [Fact]
    public async Task PendingPresentation_KeepsCoordinatorOperationPending()
    {
        SceneEditResult expected = new(SceneEditStatus.InvalidName, SceneId);
        SetInteractionResult(expected);

        TaskCompletionSource<bool> completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        _results.PresentAsync(
            Arg.Any<SceneEditResult>(), Arg.Any<CancellationToken>())
            .Returns(completion.Task);

        Task<SceneEditResult?> execution = _coordinator.CreateAsync();

        try
        {
            await _results.Received(1).PresentAsync(
                Arg.Is<SceneEditResult>(result => ReferenceEquals(result, expected)),
                CancellationToken.None);

            Assert.False(execution.IsCompleted);

            completion.SetResult(true);

            SceneEditResult? actual = await execution;

            Assert.Same(expected, actual);
        }
        finally
        {
            completion.TrySetResult(true);
            await execution;
        }
    }

    [Theory]
    [InlineData("Create")]
    [InlineData("Rename")]
    [InlineData("Delete")]
    public async Task InteractionFailure_PropagatesWithoutPresentation(string operation)
    {
        InvalidOperationException expected = new("Interaction failed.");

        SetInteractionTask(
            Task.FromException<SceneEditResult?>(expected));

        InvalidOperationException actual =
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => ExecuteAsync(operation));

        Assert.Same(expected, actual);

        await AssertPresenterNotCalledAsync();
    }

    [Fact]
    public async Task PresenterFailure_PropagatesWithoutRepeatingInteraction()
    {
        SceneEditResult result = new(SceneEditStatus.NoProject);
        SetInteractionResult(result);

        InvalidOperationException expected = new("Presentation failed.");

        _results.PresentAsync(
            Arg.Any<SceneEditResult>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(expected));

        InvalidOperationException actual =
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => _coordinator.CreateAsync());

        Assert.Same(expected, actual);

        await _creation.Received(1).ExecuteAsync(CancellationToken.None);

        await _results.Received(1).PresentAsync(
            Arg.Is<SceneEditResult>(received => ReferenceEquals(received, result)),
            CancellationToken.None);

        await _rename.DidNotReceive().ExecuteAsync(
            Arg.Any<string>(), Arg.Any<CancellationToken>());

        await _deletion.DidNotReceive().ExecuteAsync(
            Arg.Any<string>(), Arg.Any<CancellationToken>());
    }
    public void Dispose()
    {
        _history.Dispose();
        _session.Dispose();
    }
    private Task<SceneEditResult?> ExecuteAsync(string operation,
        CancellationToken cancellationToken = default)
    {
        return operation switch
        {
            "Create" => _coordinator.CreateAsync(cancellationToken),
            "Rename" => _coordinator.RenameAsync(SceneId, cancellationToken),
            "Delete" => _coordinator.DeleteAsync(SceneId, cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(operation))
        };
    }

    private void SetInteractionResult(SceneEditResult? result)
    {
        SetInteractionTask(Task.FromResult<SceneEditResult?>(result));
    }

    private void SetInteractionTask(Task<SceneEditResult?> task)
    {
        _creation.ExecuteAsync(Arg.Any<CancellationToken>())
            .Returns(task);

        _rename.ExecuteAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(task);

        _deletion.ExecuteAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(task);
    }

    private TaskCompletionSource<SceneEditResult?> PreparePendingInteraction()
    {
        TaskCompletionSource<SceneEditResult?> completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        SetInteractionTask(completion.Task);

        return completion;
    }

    private Task AssertPresenterNotCalledAsync()
    {
        return _results.DidNotReceive().PresentAsync(
            Arg.Any<SceneEditResult>(), Arg.Any<CancellationToken>());
    }
}