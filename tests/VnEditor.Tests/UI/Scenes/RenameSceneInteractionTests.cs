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
/// Verifica il flusso di rinomina con sessione, servizio e history reali.
/// Controlla il nome iniziale del dialogo, gli esiti senza modifiche
/// e il rifiuto delle conferme appartenenti a una revisione precedente.
/// </summary>
public sealed class RenameSceneInteractionTests : IDisposable
{
    private readonly Project _project = new() { Title = "Story" };
    private readonly ProjectSession _session = new();
    private readonly ISceneDialogs _dialogs = Substitute.For<ISceneDialogs>();

    private readonly Scene _scene;
    private readonly Dictionary<string, int> _originalCounters;
    private readonly SessionProjectHistory _history;
    private readonly RenameSceneInteraction _interaction;

    private readonly string _projectFolder =
        Path.Combine(Path.GetTempPath(), "NovellyRenameSceneInteractionTests");

    public RenameSceneInteractionTests()
    {
        _scene = _project.AddScene("Original");
        _originalCounters = _project.IdCounters;
        _history = new SessionProjectHistory(_session);

        SceneManagementService management = new(_session, _history);
        _interaction = new RenameSceneInteraction(
            _session, _history, management, _dialogs);

        SetNameResult(null);

        _dialogs.ShowErrorAsync(Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task NoProject_ReturnsNoProjectWithoutOpeningDialog()
    {
        SceneEditResult result =
            Assert.IsType<SceneEditResult>(
                await _interaction.ExecuteAsync(_scene.Id));

        Assert.Equal(SceneEditStatus.NoProject, result.Status);
        Assert.Equal(_scene.Id, result.SceneId);
        Assert.False(_session.HasProject);
        Assert.Null(_session.CaptureCurrentRevision());
        AssertOriginalSceneUnchanged();

        await AssertNameDialogNotCalledAsync();
        await AssertErrorNotShownAsync();
    }

    [Fact]
    public async Task MissingScene_ReturnsNotFoundWithoutOpeningDialog()
    {
        long revision = ActivateProject();

        SceneEditResult result =
            Assert.IsType<SceneEditResult>(
                await _interaction.ExecuteAsync("scene_missing"));

        Assert.Equal(SceneEditStatus.SceneNotFound, result.Status);
        Assert.Equal("scene_missing", result.SceneId);
        AssertProjectUnchanged(revision);

        await AssertNameDialogNotCalledAsync();
        await AssertErrorNotShownAsync();
    }

    [Fact]
    public async Task ConfirmedName_RenamesSceneThroughHistory()
    {
        long revision = ActivateProject();
        SetNameResult("  Renamed  ");

        SceneEditResult result =
            Assert.IsType<SceneEditResult>(
                await _interaction.ExecuteAsync(_scene.Id));

        Assert.Equal(SceneEditStatus.Succeeded, result.Status);
        Assert.Equal(_scene.Id, result.SceneId);
        Assert.Same(_project, _session.Project);
        Assert.Same(_scene, Assert.Single(_project.Scenes));
        Assert.Equal("Renamed", _scene.Name);
        Assert.Equal(_scene.Id, _project.StartSceneId);
        Assert.Equal(_originalCounters, _project.IdCounters);
        Assert.True(_session.IsModified);
        Assert.True(_session.CaptureSavePoint() > revision);

        await _dialogs.Received(1)
            .ShowSceneNameAsync("Rename scene", "Rename", "Original");

        await AssertErrorNotShownAsync();
    }

    [Fact]
    public async Task CancelledDialog_ReturnsNullWithoutChanges()
    {
        long revision = ActivateProject();

        SceneEditResult? result = await _interaction.ExecuteAsync(_scene.Id);

        Assert.Null(result);
        AssertProjectUnchanged(revision);

        await _dialogs.Received(1)
            .ShowSceneNameAsync("Rename scene", "Rename", "Original");

        await AssertErrorNotShownAsync();
    }

    [Theory]
    [InlineData("Original")]
    [InlineData("  Original  ")]
    public async Task UnchangedName_DoesNotAdvanceHistory(string name)
    {
        long revision = ActivateProject();
        SetNameResult(name);

        SceneEditResult result =
            Assert.IsType<SceneEditResult>(
                await _interaction.ExecuteAsync(_scene.Id));

        Assert.Equal(SceneEditStatus.Unchanged, result.Status);
        Assert.Equal(_scene.Id, result.SceneId);
        AssertProjectUnchanged(revision);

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
            Assert.IsType<SceneEditResult>(
                await _interaction.ExecuteAsync(_scene.Id));

        Assert.Equal(SceneEditStatus.InvalidName, result.Status);
        Assert.Equal(_scene.Id, result.SceneId);
        AssertProjectUnchanged(revision);

        await AssertErrorNotShownAsync();
    }

    [Fact]
    public async Task CancellationBeforeStarting_SkipsDialogAndEdit()
    {
        long revision = ActivateProject();

        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        SceneEditResult? result =
            await _interaction.ExecuteAsync(_scene.Id, cancellation.Token);

        Assert.Null(result);
        AssertProjectUnchanged(revision);

        await AssertNameDialogNotCalledAsync();
        await AssertErrorNotShownAsync();
    }

    [Fact]
    public async Task CancellationDuringDialog_IgnoresLateConfirmation()
    {
        long revision = ActivateProject();
        TaskCompletionSource<string?> completion = PreparePendingNameDialog();

        using CancellationTokenSource cancellation = new();

        Task<SceneEditResult?> execution =
            _interaction.ExecuteAsync(_scene.Id, cancellation.Token);

        try
        {
            Assert.False(execution.IsCompleted);
            AssertProjectUnchanged(revision);

            cancellation.Cancel();
            completion.SetResult("Renamed");

            SceneEditResult? result = await execution;

            Assert.Null(result);
            AssertProjectUnchanged(revision);

            await AssertErrorNotShownAsync();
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

        Task<SceneEditResult?> execution = _interaction.ExecuteAsync(_scene.Id);

        try
        {
            Assert.False(execution.IsCompleted);

            _history.Edit("Rename scene elsewhere", project =>
            {
                project.FindScene(_scene.Id)!.Name = "Updated elsewhere";
            });

            long changedRevision = _session.CaptureSavePoint();

            completion.SetResult("Outdated confirmation");

            SceneEditResult result =
                Assert.IsType<SceneEditResult>(await execution);

            Assert.Equal(SceneEditStatus.StaleContext, result.Status);
            Assert.Equal(_scene.Id, result.SceneId);
            Assert.Same(_project, _session.Project);
            Assert.Same(_scene, Assert.Single(_project.Scenes));
            Assert.Equal("Updated elsewhere", _scene.Name);
            Assert.Equal(_scene.Id, _project.StartSceneId);
            Assert.Equal(_originalCounters, _project.IdCounters);
            Assert.Equal(changedRevision, _session.CaptureSavePoint());
            Assert.True(_session.IsModified);

            await _dialogs.Received(1)
                .ShowSceneNameAsync("Rename scene", "Rename", "Original");

            await AssertErrorNotShownAsync();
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
    public async Task ReplacementDuringDialog_PreservesBothProjects(bool replacementIsSaved)
    {
        ActivateProject();
        TaskCompletionSource<string?> completion = PreparePendingNameDialog();

        Task<SceneEditResult?> execution = _interaction.ExecuteAsync(_scene.Id);

        try
        {
            Assert.False(execution.IsCompleted);

            Project replacement = new() { Title = "Replacement story" };
            Scene replacementScene = replacement.AddScene("Replacement scene");
            Dictionary<string, int> replacementCounters = replacement.IdCounters;

            Assert.Equal(_scene.Id, replacementScene.Id);

            PassThroughProjectHistory replacementHistory = new(replacement);
            string replacementFolder = Path.Combine(_projectFolder, "replacement");

            _session.SetProject(
                replacementHistory, replacementFolder, replacementIsSaved);

            long replacementRevision = _session.CaptureSavePoint();

            completion.SetResult("Outdated confirmation");

            SceneEditResult result =
                Assert.IsType<SceneEditResult>(await execution);

            Assert.Equal(SceneEditStatus.StaleContext, result.Status);
            Assert.Equal(_scene.Id, result.SceneId);

            Assert.Same(replacement, _session.Project);
            Assert.Equal("Replacement story", replacement.Title);
            Assert.Same(replacementScene, Assert.Single(replacement.Scenes));
            Assert.Equal("Replacement scene", replacementScene.Name);
            Assert.Equal(replacementScene.Id, replacement.StartSceneId);
            Assert.Equal(replacementCounters, replacement.IdCounters);
            Assert.Equal(replacementRevision, _session.CaptureSavePoint());
            Assert.Equal(!replacementIsSaved, _session.IsModified);

            AssertOriginalSceneUnchanged();

            await AssertErrorNotShownAsync();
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
                () => _interaction.ExecuteAsync(_scene.Id));

        Assert.Same(expected, actual);
        AssertProjectUnchanged(revision);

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

    private void AssertProjectUnchanged(long revision)
    {
        Assert.Same(_project, _session.Project);
        Assert.Equal(revision, _session.CaptureSavePoint());
        Assert.False(_session.IsModified);

        AssertOriginalSceneUnchanged();
    }

    private void AssertOriginalSceneUnchanged()
    {
        Assert.Equal("Story", _project.Title);
        Assert.Same(_scene, Assert.Single(_project.Scenes));
        Assert.Equal("Original", _scene.Name);
        Assert.Equal(_scene.Id, _project.StartSceneId);
        Assert.Equal(_originalCounters, _project.IdCounters);
        Assert.Empty(_scene.Blocks);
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