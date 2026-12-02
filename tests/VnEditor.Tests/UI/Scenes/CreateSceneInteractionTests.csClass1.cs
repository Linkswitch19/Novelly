using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using NSubstitute;
using VnEditor.AppService.History;
using VnEditor.AppService.Interaction;
using VnEditor.AppService.Scenes;
using VnEditor.AppService.Sessions;
using VnEditor.Domain;
using VnEditor.Domain.Scenes;
using VnEditor.Infrastructure.History;
using VnEditor.UI.Scenes;
using Xunit;

namespace VnEditor.Tests.UI.Scenes;

/// <summary>
/// Verifica il flusso di creazione attraverso dialoghi simulati
/// e sessione, servizio e history reali.
/// Controlla annullamento, cancellazione e protezione dalle modifiche
/// o sostituzioni del progetto durante l'attesa del nome.
/// </summary>
public sealed class CreateSceneInteractionTests : IDisposable
{
    private readonly Project _project = new() { Title = "Story" };
    private readonly ProjectSession _session = new();
    private readonly ISceneDialogs _dialogs = Substitute.For<ISceneDialogs>();

    private readonly SessionProjectHistory _history;
    private readonly CreateSceneInteraction _interaction;

    private readonly string _projectFolder =
        Path.Combine(Path.GetTempPath(), "NovellyCreateSceneInteractionTests");

    public CreateSceneInteractionTests()
    {
        _history = new SessionProjectHistory(_session);

        SceneManagementService management = new(_session, _history);
        _interaction = new CreateSceneInteraction(_session, management, _dialogs);

        SetNameResult(null);

        _dialogs.ShowErrorAsync(Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task NoProject_ReturnsNoProjectWithoutOpeningDialog()
    {
        SceneEditResult result =
            Assert.IsType<SceneEditResult>(await _interaction.ExecuteAsync());

        Assert.Equal(SceneEditStatus.NoProject, result.Status);
        Assert.Null(result.SceneId);
        Assert.False(_session.HasProject);
        Assert.Empty(_project.Scenes);
        Assert.Null(_session.CaptureCurrentRevision());

        await AssertNameDialogNotCalledAsync();
    }

    [Fact]
    public async Task ConfirmedName_CreatesSceneThroughHistory()
    {
        long revision = ActivateProject();
        SetNameResult("  Opening  ");

        SceneEditResult result =
            Assert.IsType<SceneEditResult>(await _interaction.ExecuteAsync());

        Scene scene = Assert.Single(_project.Scenes);

        Assert.Equal(SceneEditStatus.Succeeded, result.Status);
        Assert.Equal(scene.Id, result.SceneId);
        Assert.Equal("Opening", scene.Name);
        Assert.Equal(scene.Id, _project.StartSceneId);
        Assert.True(_session.IsModified);
        Assert.True(_session.CaptureSavePoint() > revision);

        await _dialogs.Received(1)
            .ShowSceneNameAsync("New scene", "Create", string.Empty);

        await AssertErrorNotShownAsync();
    }

    [Fact]
    public async Task CancelledDialog_ReturnsNullWithoutChanges()
    {
        long revision = ActivateProject();

        SceneEditResult? result = await _interaction.ExecuteAsync();

        Assert.Null(result);
        AssertEmptyProjectUnchanged(revision);

        await _dialogs.Received(1)
            .ShowSceneNameAsync("New scene", "Create", string.Empty);

        await AssertErrorNotShownAsync();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\r\n")]
    public async Task InvalidName_ReturnsRejectionWithoutChanges(string name)
    {
        long revision = ActivateProject();
        SetNameResult(name);

        SceneEditResult result =
            Assert.IsType<SceneEditResult>(await _interaction.ExecuteAsync());

        Assert.Equal(SceneEditStatus.InvalidName, result.Status);
        Assert.Null(result.SceneId);
        AssertEmptyProjectUnchanged(revision);

        await AssertErrorNotShownAsync();
    }

    [Fact]
    public async Task CancellationBeforeStarting_SkipsDialogAndEdit()
    {
        long revision = ActivateProject();

        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        SceneEditResult? result =
            await _interaction.ExecuteAsync(cancellation.Token);

        Assert.Null(result);
        AssertEmptyProjectUnchanged(revision);

        await AssertNameDialogNotCalledAsync();
    }

    [Fact]
    public async Task CancellationDuringDialog_IgnoresLateConfirmation()
    {
        long revision = ActivateProject();
        TaskCompletionSource<string?> completion = PreparePendingNameDialog();

        using CancellationTokenSource cancellation = new();

        Task<SceneEditResult?> execution =
            _interaction.ExecuteAsync(cancellation.Token);

        try
        {
            Assert.False(execution.IsCompleted);
            AssertEmptyProjectUnchanged(revision);

            cancellation.Cancel();
            completion.SetResult("Opening");

            SceneEditResult? result = await execution;

            Assert.Null(result);
            AssertEmptyProjectUnchanged(revision);
        }
        finally
        {
            completion.TrySetResult(null);
            await execution;
        }
    }

    [Fact]
    public async Task EditDuringDialog_RejectsNameAndPreservesExistingChanges()
    {
        ActivateProject();
        TaskCompletionSource<string?> completion = PreparePendingNameDialog();

        Task<SceneEditResult?> execution = _interaction.ExecuteAsync();

        try
        {
            _history.Edit("Rename project", project => project.Title = "Updated story");
            long changedRevision = _session.CaptureSavePoint();

            completion.SetResult("Opening");

            SceneEditResult result =
                Assert.IsType<SceneEditResult>(await execution);

            Assert.Equal(SceneEditStatus.StaleContext, result.Status);
            Assert.Null(result.SceneId);
            Assert.Equal("Updated story", _project.Title);
            Assert.Empty(_project.Scenes);
            Assert.Empty(_project.IdCounters);
            Assert.Null(_project.StartSceneId);
            Assert.Equal(changedRevision, _session.CaptureSavePoint());
            Assert.True(_session.IsModified);
        }
        finally
        {
            completion.TrySetResult(null);
            await execution;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReplacementDuringDialog_RejectsNameAndPreservesBothProjects(bool replacementIsSaved)
    {
        Scene originalScene = _project.AddScene("Original");
        Dictionary<string, int> originalCounters = _project.IdCounters;

        ActivateProject();
        TaskCompletionSource<string?> completion = PreparePendingNameDialog();

        Task<SceneEditResult?> execution = _interaction.ExecuteAsync();

        try
        {
            Project replacement = new() { Title = "Replacement story" };
            Scene replacementScene = replacement.AddScene("Replacement scene");

            Assert.Equal(originalScene.Id, replacementScene.Id);

            PassThroughProjectHistory replacementHistory = new(replacement);
            string replacementFolder = Path.Combine(_projectFolder, "replacement");

            _session.SetProject(replacementHistory, replacementFolder, replacementIsSaved);

            long replacementRevision = _session.CaptureSavePoint();
            Dictionary<string, int> replacementCounters = replacement.IdCounters;

            completion.SetResult("Unwanted scene");

            SceneEditResult result =
                Assert.IsType<SceneEditResult>(await execution);

            Assert.Equal(SceneEditStatus.StaleContext, result.Status);
            Assert.Null(result.SceneId);

            Assert.Same(replacement, _session.Project);
            Assert.Same(replacementScene, Assert.Single(replacement.Scenes));
            Assert.Equal("Replacement scene", replacementScene.Name);
            Assert.Equal(replacementScene.Id, replacement.StartSceneId);
            Assert.Equal(replacementCounters, replacement.IdCounters);
            Assert.Equal(replacementRevision, _session.CaptureSavePoint());
            Assert.Equal(!replacementIsSaved, _session.IsModified);

            Assert.Same(originalScene, Assert.Single(_project.Scenes));
            Assert.Equal("Original", originalScene.Name);
            Assert.Equal(originalScene.Id, _project.StartSceneId);
            Assert.Equal(originalCounters, _project.IdCounters);
        }
        finally
        {
            completion.TrySetResult(null);
            await execution;
        }
    }

    [Fact]
    public async Task DialogFailure_PropagatesWithoutChangingProject()
    {
        long revision = ActivateProject();
        InvalidOperationException expected = new("Dialog failed.");

        _dialogs.ShowSceneNameAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.FromException<string?>(expected));

        InvalidOperationException actual =
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => _interaction.ExecuteAsync());

        Assert.Same(expected, actual);
        AssertEmptyProjectUnchanged(revision);

        await AssertErrorNotShownAsync();
    }

    public void Dispose()
    {
        _history.Dispose();
        _session.Dispose();
    }

    private long ActivateProject()
    {
        PassThroughProjectHistory history = new(_project);
        _session.SetProject(history, _projectFolder, isSaved: true);

        return _session.CaptureSavePoint();
    }

    private void SetNameResult(string? name)
    {
        _dialogs.ShowSceneNameAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.FromResult<string?>(name));
    }

    private TaskCompletionSource<string?> PreparePendingNameDialog()
    {
        TaskCompletionSource<string?> completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        _dialogs.ShowSceneNameAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>())
            .Returns(completion.Task);

        return completion;
    }

    private void AssertEmptyProjectUnchanged(long revision)
    {
        Assert.Same(_project, _session.Project);
        Assert.Equal("Story", _project.Title);
        Assert.Empty(_project.Scenes);
        Assert.Empty(_project.IdCounters);
        Assert.Null(_project.StartSceneId);
        Assert.Equal(revision, _session.CaptureSavePoint());
        Assert.False(_session.IsModified);
    }

    private Task AssertNameDialogNotCalledAsync()
    {
        return _dialogs.DidNotReceive().ShowSceneNameAsync(
            Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>());
    }

    private Task AssertErrorNotShownAsync()
    {
        return _dialogs.DidNotReceive().ShowErrorAsync(
            Arg.Any<string>(), Arg.Any<string>());
    }
}