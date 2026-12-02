using System;
using System.Threading;
using System.Threading.Tasks;
using NSubstitute;
using VnEditor.AppService.Interaction;
using VnEditor.AppService.Scenes;
using VnEditor.UI.Scenes;
using Xunit;

namespace VnEditor.Tests.UI.Scenes;

/// <summary>
/// Verifica i messaggi associati agli esiti rifiutati.
/// Controlla gli esiti silenziosi, la cancellazione e l'attesa
/// del dialogo, compresa la propagazione dei suoi errori.
/// </summary>
public sealed class SceneEditErrorPresenterTests
{
    private readonly ISceneDialogs _dialogs =
        Substitute.For<ISceneDialogs>();

    private readonly SceneEditErrorPresenter _presenter;

    public SceneEditErrorPresenterTests()
    {
        _dialogs.ShowErrorAsync(Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.CompletedTask);

        _presenter = new SceneEditErrorPresenter(_dialogs);
    }

    [Theory]
    [InlineData(
        SceneEditStatus.NoProject,
        "No project open",
        "Open or create a project before editing scenes.")]
    [InlineData(
        SceneEditStatus.InvalidName,
        "Scene name required",
        "Enter a scene name.")]
    [InlineData(
        SceneEditStatus.SceneNotFound,
        "Scene unavailable",
        "This scene is no longer available. Select another scene and try again.")]
    [InlineData(
        SceneEditStatus.StaleContext,
        "Project changed",
        "The project changed before the scene could be updated. Please try again.")]
    [InlineData(
        SceneEditStatus.Referenced,
        "Scene is in use",
        "Other scenes lead to this scene. Update their destinations before deleting it.")]
    public async Task RejectedResult_ShowsExpectedMessage(SceneEditStatus status, string title, string message)
    {
        SceneEditResult result = new(status, "scene_42");

        await _presenter.PresentAsync(result);

        await _dialogs.Received(1).ShowErrorAsync(title, message);
        await AssertNoEditingDialogsAsync();
    }

    [Theory]
    [InlineData(SceneEditStatus.Succeeded)]
    [InlineData(SceneEditStatus.Unchanged)]
    public async Task SuccessfulOrUnchangedResult_DoesNotOpenDialogs(SceneEditStatus status)
    {
        SceneEditResult result = new(status, "scene_42");

        await _presenter.PresentAsync(result);

        await AssertNoDialogsAsync();
    }

    [Fact]
    public async Task CancellationBeforePresentation_DoesNotOpenDialogs()
    {
        SceneEditResult result = new(SceneEditStatus.Referenced, "scene_42");

        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        await _presenter.PresentAsync(result, cancellation.Token);

        await AssertNoDialogsAsync();
    }

    [Fact]
    public async Task UnknownStatus_ShowsGenericError()
    {
        SceneEditResult result = new((SceneEditStatus)999, "scene_42");

        await _presenter.PresentAsync(result);

        await _dialogs.Received(1).ShowErrorAsync(
            "Unable to update scene",
            "The scene could not be updated. Please try again.");

        await AssertNoEditingDialogsAsync();
    }

    [Fact]
    public async Task PendingDialog_KeepsPresentationPending()
    {
        TaskCompletionSource<bool> completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        _dialogs.ShowErrorAsync(Arg.Any<string>(), Arg.Any<string>())
            .Returns(completion.Task);

        SceneEditResult result = new(SceneEditStatus.InvalidName);
        Task presentation = _presenter.PresentAsync(result);

        try
        {
            Assert.False(presentation.IsCompleted);

            completion.SetResult(true);

            await presentation;

            await _dialogs.Received(1).ShowErrorAsync(
                "Scene name required",
                "Enter a scene name.");

            await AssertNoEditingDialogsAsync();
        }
        finally
        {
            completion.TrySetResult(true);
            await presentation;
        }
    }

    [Fact]
    public async Task DialogFailure_PropagatesWithoutOpeningAnotherDialog()
    {
        InvalidOperationException expected = new("Dialog failed.");

        _dialogs.ShowErrorAsync(Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.FromException(expected));

        SceneEditResult result = new(SceneEditStatus.InvalidName);

        InvalidOperationException actual =
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => _presenter.PresentAsync(result));

        Assert.Same(expected, actual);

        Assert.Single(_dialogs.ReceivedCalls());

        await AssertNoEditingDialogsAsync();
    }

    private async Task AssertNoDialogsAsync()
    {
        await _dialogs.DidNotReceive().ShowErrorAsync(
            Arg.Any<string>(), Arg.Any<string>());

        await AssertNoEditingDialogsAsync();
    }

    private async Task AssertNoEditingDialogsAsync()
    {
        await _dialogs.DidNotReceive().ShowSceneNameAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>());

        await _dialogs.DidNotReceive().ConfirmSceneDeletionAsync(
            Arg.Any<SceneDeletionInfo>());
    }
}