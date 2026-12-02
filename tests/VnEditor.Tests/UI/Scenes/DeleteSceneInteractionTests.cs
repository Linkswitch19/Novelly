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
using VnEditor.Domain.Scenes.Blocks;
using VnEditor.Infrastructure.History;
using VnEditor.UI.Scenes;
using Xunit;

namespace VnEditor.Tests.UI.Scenes;

/// <summary>
/// Verifica il flusso di eliminazione con sessione, query, servizio
/// e history reali. Controlla il riepilogo inviato al dialogo,
/// gli annullamenti e la protezione dalle conferme obsolete.
/// </summary>
public sealed class DeleteSceneInteractionTests : IDisposable
{
    private readonly Project _project = new() { Title = "Story" };
    private readonly ProjectSession _session = new();
    private readonly ISceneDialogs _dialogs = Substitute.For<ISceneDialogs>();

    private readonly Scene _target;
    private readonly Scene _other;
    private readonly Dictionary<string, int> _originalCounters;
    private readonly SessionProjectHistory _history;
    private readonly DeleteSceneInteraction _interaction;

    private readonly string _projectFolder =
        Path.Combine(Path.GetTempPath(), "NovellyDeleteSceneInteractionTests");

    public DeleteSceneInteractionTests()
    {
        _target = _project.AddScene("Target");
        _other = _project.AddScene("Other");
        _originalCounters = _project.IdCounters;

        _history = new SessionProjectHistory(_session);

        SceneDeletionQuery deletionQuery = new(_session, _history);
        SceneManagementService management = new(_session, _history);

        _interaction = new DeleteSceneInteraction(
            _session, deletionQuery, management, _dialogs);

        SetConfirmationResult(false);

        _dialogs.ShowErrorAsync(Arg.Any<string>(), Arg.Any<string>())
            .Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task NoProject_ReturnsNoProjectWithoutOpeningDialog()
    {
        SceneEditResult result =
            Assert.IsType<SceneEditResult>(
                await _interaction.ExecuteAsync(_target.Id));

        Assert.Equal(SceneEditStatus.NoProject, result.Status);
        Assert.Equal(_target.Id, result.SceneId);
        Assert.False(_session.HasProject);
        Assert.Null(_session.CaptureCurrentRevision());
        AssertOriginalScenesUnchanged();

        await AssertDeletionDialogNotCalledAsync();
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
        AssertOriginalProjectState(revision);

        await AssertDeletionDialogNotCalledAsync();
        await AssertErrorNotShownAsync();
    }

    [Fact]
    public async Task ConfirmedDeletion_UsesSummaryAndUpdatesStartScene()
    {
        long revision = ActivateProject();
        SceneDeletionInfo? shown = null;

        _dialogs.ConfirmSceneDeletionAsync(
            Arg.Do<SceneDeletionInfo>(deletion => shown = deletion))
            .Returns(Task.FromResult(true));

        SceneEditResult result =
            Assert.IsType<SceneEditResult>(
                await _interaction.ExecuteAsync(_target.Id));

        SceneDeletionInfo deletion = Assert.IsType<SceneDeletionInfo>(shown);

        Assert.Equal(revision, deletion.ExpectedRevision);
        Assert.Equal(_target.Id, deletion.SceneId);
        Assert.Equal("Target", deletion.SceneName);
        Assert.True(deletion.IsStartScene);
        Assert.Equal(_other.Id, deletion.ReplacementStartSceneId);
        Assert.Equal("Other", deletion.ReplacementStartSceneName);
        Assert.Empty(deletion.IncomingReferences);

        Assert.Equal(SceneEditStatus.Succeeded, result.Status);
        Assert.Equal(_target.Id, result.SceneId);
        Assert.Null(_project.FindScene(_target.Id));
        Assert.Same(_other, Assert.Single(_project.Scenes));
        Assert.Equal(_other.Id, _project.StartSceneId);
        AssertDeletionCommitted(revision);

        await _dialogs.Received(1).ConfirmSceneDeletionAsync(deletion);
        await AssertErrorNotShownAsync();
    }

    [Fact]
    public async Task LastSceneDeletion_ClearsStartScene()
    {
        Assert.True(_project.RemoveScene(_other.Id));

        long revision = ActivateProject();
        SetConfirmationResult(true);

        SceneEditResult result =
            Assert.IsType<SceneEditResult>(
                await _interaction.ExecuteAsync(_target.Id));

        Assert.Equal(SceneEditStatus.Succeeded, result.Status);
        Assert.Equal(_target.Id, result.SceneId);
        Assert.Empty(_project.Scenes);
        Assert.Null(_project.StartSceneId);
        AssertDeletionCommitted(revision);

        await _dialogs.Received(1).ConfirmSceneDeletionAsync(
            Arg.Is<SceneDeletionInfo>(deletion =>
                deletion.SceneId == _target.Id &&
                deletion.IsStartScene &&
                deletion.ReplacementStartSceneId == null &&
                deletion.ReplacementStartSceneName == null));

        await AssertErrorNotShownAsync();
    }

    [Fact]
    public async Task NonStartSceneDeletion_PreservesStartScene()
    {
        long revision = ActivateProject();
        SetConfirmationResult(true);

        SceneEditResult result =
            Assert.IsType<SceneEditResult>(
                await _interaction.ExecuteAsync(_other.Id));

        Assert.Equal(SceneEditStatus.Succeeded, result.Status);
        Assert.Equal(_other.Id, result.SceneId);
        Assert.Same(_target, Assert.Single(_project.Scenes));
        Assert.Equal(_target.Id, _project.StartSceneId);
        AssertDeletionCommitted(revision);

        await _dialogs.Received(1).ConfirmSceneDeletionAsync(
            Arg.Is<SceneDeletionInfo>(deletion =>
                deletion.SceneId == _other.Id &&
                !deletion.IsStartScene &&
                deletion.ReplacementStartSceneId == null &&
                deletion.ReplacementStartSceneName == null));

        await AssertErrorNotShownAsync();
    }

    [Fact]
    public async Task CancelledDialog_ReturnsNullWithoutChanges()
    {
        long revision = ActivateProject();

        SceneEditResult? result = await _interaction.ExecuteAsync(_target.Id);

        Assert.Null(result);
        AssertOriginalProjectState(revision);

        await _dialogs.Received(1).ConfirmSceneDeletionAsync(
            Arg.Is<SceneDeletionInfo>(deletion =>
                deletion.SceneId == _target.Id));

        await AssertErrorNotShownAsync();
    }

    [Fact]
    public async Task IncomingReference_IsShownAndBlocksConfirmedDeletion()
    {
        Block referenceBlock = new ReferencingTestBlock(_target.Id);
        _other.Blocks.Add(referenceBlock);

        long revision = ActivateProject();
        SceneDeletionInfo? shown = null;

        _dialogs.ConfirmSceneDeletionAsync(
            Arg.Do<SceneDeletionInfo>(deletion => shown = deletion))
            .Returns(Task.FromResult(true));

        SceneEditResult result =
            Assert.IsType<SceneEditResult>(
                await _interaction.ExecuteAsync(_target.Id));

        SceneDeletionInfo deletion = Assert.IsType<SceneDeletionInfo>(shown);
        IncomingSceneReference reference = Assert.Single(deletion.IncomingReferences);

        Assert.Equal(_other.Id, reference.SourceSceneId);
        Assert.Equal("Other", reference.SourceSceneName);
        Assert.Equal(referenceBlock.Id, reference.SourceBlockId);
        Assert.Equal(1, reference.SourceBlockPosition);
        Assert.Equal(_target.Id, reference.TargetSceneId);
        Assert.Equal("Destination", reference.Description);

        Assert.Equal(SceneEditStatus.Referenced, result.Status);
        Assert.Equal(_target.Id, result.SceneId);
        AssertOriginalProjectState(revision);
        Assert.Same(referenceBlock, Assert.Single(_other.Blocks));

        await AssertErrorNotShownAsync();
    }

    [Fact]
    public async Task CancellationBeforeStarting_SkipsDialogAndEdit()
    {
        long revision = ActivateProject();

        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        SceneEditResult? result =
            await _interaction.ExecuteAsync(_target.Id, cancellation.Token);

        Assert.Null(result);
        AssertOriginalProjectState(revision);

        await AssertDeletionDialogNotCalledAsync();
        await AssertErrorNotShownAsync();
    }

    [Fact]
    public async Task CancellationDuringDialog_IgnoresLateConfirmation()
    {
        long revision = ActivateProject();
        TaskCompletionSource<bool> completion = PreparePendingDeletionDialog();

        using CancellationTokenSource cancellation = new();

        Task<SceneEditResult?> execution =
            _interaction.ExecuteAsync(_target.Id, cancellation.Token);

        try
        {
            Assert.False(execution.IsCompleted);
            AssertOriginalProjectState(revision);

            cancellation.Cancel();
            completion.SetResult(true);

            SceneEditResult? result = await execution;

            Assert.Null(result);
            AssertOriginalProjectState(revision);

            await AssertErrorNotShownAsync();
        }
        finally
        {
            completion.TrySetResult(false);
            await execution;
        }
    }

    [Fact]
    public async Task NewReferenceDuringDialog_RejectsOutdatedConfirmation()
    {
        ActivateProject();
        TaskCompletionSource<bool> completion = PreparePendingDeletionDialog();

        Task<SceneEditResult?> execution = _interaction.ExecuteAsync(_target.Id);

        try
        {
            Assert.False(execution.IsCompleted);

            Block referenceBlock = new ReferencingTestBlock(_target.Id);

            _history.Edit("Add incoming reference", project =>
            {
                project.FindScene(_other.Id)!.Blocks.Add(referenceBlock);
            });

            long changedRevision = _session.CaptureSavePoint();

            completion.SetResult(true);

            SceneEditResult result =
                Assert.IsType<SceneEditResult>(await execution);

            Assert.Equal(SceneEditStatus.StaleContext, result.Status);
            Assert.Equal(_target.Id, result.SceneId);
            AssertOriginalProjectState(changedRevision, isModified: true);
            Assert.Same(referenceBlock, Assert.Single(_other.Blocks));

            await AssertErrorNotShownAsync();
        }
        finally
        {
            completion.TrySetResult(false);
            await execution;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReplacementDuringDialog_PreservesBothProjects(bool replacementIsSaved)
    {
        ActivateProject();
        TaskCompletionSource<bool> completion = PreparePendingDeletionDialog();

        Task<SceneEditResult?> execution = _interaction.ExecuteAsync(_target.Id);

        try
        {
            Assert.False(execution.IsCompleted);

            Project replacement = new() { Title = "Replacement story" };
            Scene replacementScene = replacement.AddScene("Replacement scene");
            Dictionary<string, int> replacementCounters = replacement.IdCounters;

            Assert.Equal(_target.Id, replacementScene.Id);

            PassThroughProjectHistory replacementHistory = new(replacement);
            string replacementFolder = Path.Combine(_projectFolder, "replacement");

            _session.SetProject(
                replacementHistory, replacementFolder, replacementIsSaved);

            long replacementRevision = _session.CaptureSavePoint();

            completion.SetResult(true);

            SceneEditResult result =
                Assert.IsType<SceneEditResult>(await execution);

            Assert.Equal(SceneEditStatus.StaleContext, result.Status);
            Assert.Equal(_target.Id, result.SceneId);

            Assert.Same(replacement, _session.Project);
            Assert.Equal("Replacement story", replacement.Title);
            Assert.Same(replacementScene, Assert.Single(replacement.Scenes));
            Assert.Equal("Replacement scene", replacementScene.Name);
            Assert.Equal(replacementScene.Id, replacement.StartSceneId);
            Assert.Equal(replacementCounters, replacement.IdCounters);
            Assert.Equal(replacementRevision, _session.CaptureSavePoint());
            Assert.Equal(!replacementIsSaved, _session.IsModified);

            AssertOriginalScenesUnchanged();

            await AssertErrorNotShownAsync();
        }
        finally
        {
            completion.TrySetResult(false);
            await execution;
        }
    }

    [Fact]
    public async Task DialogFailure_PropagatesWithoutChangingProject()
    {
        long revision = ActivateProject();
        InvalidOperationException expected = new("Dialog failed.");

        _dialogs.ConfirmSceneDeletionAsync(Arg.Any<SceneDeletionInfo>())
            .Returns(Task.FromException<bool>(expected));

        InvalidOperationException actual =
            await Assert.ThrowsAsync<InvalidOperationException>(
                () => _interaction.ExecuteAsync(_target.Id));

        Assert.Same(expected, actual);
        AssertOriginalProjectState(revision);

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

    private void SetConfirmationResult(bool confirmed)
    {
        _dialogs.ConfirmSceneDeletionAsync(Arg.Any<SceneDeletionInfo>())
            .Returns(Task.FromResult(confirmed));
    }

    private TaskCompletionSource<bool> PreparePendingDeletionDialog()
    {
        TaskCompletionSource<bool> completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        _dialogs.ConfirmSceneDeletionAsync(Arg.Any<SceneDeletionInfo>())
            .Returns(completion.Task);

        return completion;
    }

    private void AssertDeletionCommitted(long previousRevision)
    {
        Assert.Same(_project, _session.Project);
        Assert.Equal("Story", _project.Title);
        Assert.Equal(_originalCounters, _project.IdCounters);
        Assert.True(_session.IsModified);
        Assert.True(_session.CaptureSavePoint() > previousRevision);
    }

    private void AssertOriginalProjectState(long revision, bool isModified = false)
    {
        Assert.Same(_project, _session.Project);
        Assert.Equal(revision, _session.CaptureSavePoint());
        Assert.Equal(isModified, _session.IsModified);

        AssertOriginalScenesUnchanged();
    }

    private void AssertOriginalScenesUnchanged()
    {
        Assert.Equal("Story", _project.Title);
        Assert.Equal("Target", _target.Name);
        Assert.Equal("Other", _other.Name);
        Assert.Equal(_target.Id, _project.StartSceneId);
        Assert.Equal(_originalCounters, _project.IdCounters);

        Assert.Collection(
            _project.Scenes,
            scene => Assert.Same(_target, scene),
            scene => Assert.Same(_other, scene));
    }

    private Task AssertDeletionDialogNotCalledAsync()
    {
        return _dialogs.DidNotReceive()
            .ConfirmSceneDeletionAsync(Arg.Any<SceneDeletionInfo>());
    }

    private Task AssertErrorNotShownAsync()
    {
        return _dialogs.DidNotReceive().ShowErrorAsync(
            Arg.Any<string>(), Arg.Any<string>());
    }

    /// <summary>
    /// Espone un riferimento di prova per verificare il riepilogo
    /// e il blocco dell'eliminazione senza aggiungere blocchi al dominio.
    /// </summary>
    private sealed class ReferencingTestBlock : Block, ISceneReferencingBlock
    {
        private readonly SceneReference _reference;

        public ReferencingTestBlock(string targetSceneId)
        {
            _reference = new SceneReference(targetSceneId, "Destination");
        }

        public override string Label => "Scene reference";

        public IEnumerable<SceneReference> GetSceneReferences()
        {
            yield return _reference;
        }

        public override string Summary(Project project)
        {
            return Label;
        }

        public override void Accept(IBlockVisitor visitor)
        {
        }
    }
}