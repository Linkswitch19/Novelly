using System;
using System.Collections.Generic;
using System.Linq;
using NSubstitute;
using VnEditor.AppService.History;
using VnEditor.AppService.Scenes;
using VnEditor.AppService.Sessions;
using VnEditor.Domain;
using VnEditor.Domain.Scenes;
using VnEditor.Infrastructure.History;
using Xunit;

namespace VnEditor.Tests.AppService.Scenes;

/// <summary>
/// Verifica che il servizio controlli contesto e validazione prima di Edit.
/// Controlla descrizione, mergeKey, stato modificato e protezione
/// dalle richieste appartenenti a revisioni o progetti precedenti.
/// Verifica inoltre la propagazione degli errori dopo modifiche parziali.
/// </summary>
public sealed class SceneManagementServiceTests : IDisposable
{
    private readonly Project _project = new() { Title = "Story" };
    private readonly ProjectSession _session = new();
    private readonly IProjectHistory _historySpy = Substitute.For<IProjectHistory>();

    private readonly PassThroughProjectHistory _innerHistory;
    private readonly SessionProjectHistory _sessionHistory;
    private readonly SceneManagementService _service;

    private readonly string _projectFolder =
        System.IO.Path.Combine(System.IO.Path.GetTempPath(), "NovellySceneManagementTests");

    public SceneManagementServiceTests()
    {
        _innerHistory = new PassThroughProjectHistory(_project);
        _innerHistory.Changed += OnInnerHistoryChanged;

        _historySpy.CurrentProject.Returns(_project);

        _historySpy
            .When(history => history.Edit(
                Arg.Any<string>(), Arg.Any<Action<Project>>(), Arg.Any<string?>()))
            .Do(call =>
            {
                string description = call.ArgAt<string>(0);
                Action<Project> edit = call.ArgAt<Action<Project>>(1);
                string? mergeKey = call.ArgAt<string?>(2);

                _innerHistory.Edit(description, edit, mergeKey);
            });

        _sessionHistory = new SessionProjectHistory(_session);
        _service = new SceneManagementService(_session, _sessionHistory);
    }

    [Fact]
    public void NoProject_RejectsBeforeValidationOrEdit()
    {
        ISceneEditCommand command = CreateCommand(SceneEditStatus.Succeeded);

        AssertNoEdit(command, 0, SceneEditStatus.NoProject);

        command.DidNotReceive().Validate(Arg.Any<Project>());
        command.DidNotReceive().Apply(Arg.Any<Project>());
    }

    [Fact]
    public void SuccessfulCommand_UsesHistoryOnceAndMarksSessionModified()
    {
        long revision = ActivateProject();
        CreateSceneCommand command = new("  Created scene  ");

        SceneEditResult result = _service.Execute(command, revision);

        Scene created = Assert.Single(_project.Scenes);

        Assert.Equal(SceneEditStatus.Succeeded, result.Status);
        Assert.Equal(created.Id, result.SceneId);
        Assert.Equal("Created scene", created.Name);
        Assert.Equal(created.Id, _project.StartSceneId);
        Assert.True(_session.IsModified);
        Assert.True(_session.CaptureSavePoint() > revision);

        _historySpy.Received(1).Edit(
            Arg.Any<string>(), Arg.Any<Action<Project>>(), Arg.Any<string?>());

        _historySpy.Received(1).Edit(
            "Create scene", Arg.Any<Action<Project>>(), null);
    }

    [Fact]
    public void MoveScene_UsesHistoryOnceAndPreservesStartingScene()
    {
        Scene opening = _project.AddScene("Opening");
        Scene alternate = _project.AddScene("Alternate");
        Dictionary<string, int> counters = _project.IdCounters;
        long revision = ActivateProject();

        SceneEditResult result = _service.Execute(new MoveSceneCommand(alternate.Id, 0), revision);

        Assert.Equal(SceneEditStatus.Succeeded, result.Status);
        Assert.Equal(alternate.Id, result.SceneId);
        Assert.Same(alternate, _project.Scenes[0]);
        Assert.Same(opening, _project.Scenes[1]);
        Assert.Equal(opening.Id, _project.StartSceneId);
        Assert.Equal(counters, _project.IdCounters);
        Assert.True(_session.IsModified);
        Assert.Equal(revision + 1, _session.CaptureSavePoint());

        _historySpy.Received(1).Edit("Reorder scene", Arg.Any<Action<Project>>(), null);
    }

    [Fact]
    public void SetStartScene_UsesHistoryOnceAndPreservesSceneOrder()
    {
        Scene opening = _project.AddScene("Opening");
        Scene alternate = _project.AddScene("Alternate");
        long revision = ActivateProject();

        SceneEditResult result = _service.Execute(new SetStartSceneCommand(alternate.Id), revision);

        Assert.Equal(SceneEditStatus.Succeeded, result.Status);
        Assert.Equal(alternate.Id, result.SceneId);
        Assert.Equal(alternate.Id, _project.StartSceneId);
        Assert.Same(opening, _project.Scenes[0]);
        Assert.Same(alternate, _project.Scenes[1]);
        Assert.True(_session.IsModified);
        Assert.Equal(revision + 1, _session.CaptureSavePoint());

        _historySpy.Received(1).Edit("Set starting scene", Arg.Any<Action<Project>>(), null);
    }

    [Theory]
    [InlineData(-1, SceneEditStatus.InvalidDestination)]
    [InlineData(0, SceneEditStatus.Unchanged)]
    [InlineData(2, SceneEditStatus.InvalidDestination)]
    public void MoveScene_InvalidOrUnchangedDestinationDoesNotEnterHistory(int destinationIndex, SceneEditStatus expectedStatus)
    {
        Scene opening = _project.AddScene("Opening");
        _project.AddScene("Alternate");
        long revision = ActivateProject();

        AssertNoEdit(new MoveSceneCommand(opening.Id, destinationIndex), revision, expectedStatus);
    }

    [Fact]
    public void SetStartScene_AlreadyStartingSceneDoesNotEnterHistory()
    {
        Scene opening = _project.AddScene("Opening");
        long revision = ActivateProject();

        AssertNoEdit(new SetStartSceneCommand(opening.Id), revision, SceneEditStatus.Unchanged);
    }

    [Fact]
    public void SceneOrderingCommands_RejectDeletedSceneWithoutEnteringHistory()
    {
        _project.AddScene("Opening");
        Scene deleted = _project.AddScene("Deleted");
        Assert.True(_project.RemoveScene(deleted.Id));
        long revision = ActivateProject();

        AssertNoEdit(new MoveSceneCommand(deleted.Id, 0), revision, SceneEditStatus.SceneNotFound);
        AssertNoEdit(new SetStartSceneCommand(deleted.Id), revision, SceneEditStatus.SceneNotFound);
    }

    [Theory]
    [InlineData(SceneEditStatus.InvalidName)]
    [InlineData(SceneEditStatus.SceneNotFound)]
    [InlineData(SceneEditStatus.Referenced)]
    [InlineData(SceneEditStatus.Unchanged)]
    public void ValidationWithoutChanges_DoesNotEnterHistory(SceneEditStatus status)
    {
        long revision = ActivateProject();
        ISceneEditCommand command = CreateCommand(status);

        SceneEditResult result = AssertNoEdit(command, revision, status);

        Assert.Equal(command.SceneId, result.SceneId);

        command.Received(1).Validate(_project);
        command.DidNotReceive().Apply(Arg.Any<Project>());
    }

    [Fact]
    public void StaleRevision_RejectsBeforeValidationAndPreservesExistingChanges()
    {
        long revision = ActivateProject();

        _sessionHistory.Edit(
            "Other edit", project => project.Title = "Updated story");

        ISceneEditCommand command = CreateCommand(SceneEditStatus.Succeeded);

        AssertNoEdit(command, revision, SceneEditStatus.StaleContext);

        Assert.Equal("Updated story", _project.Title);
        Assert.True(_session.IsModified);

        command.DidNotReceive().Validate(Arg.Any<Project>());
        command.DidNotReceive().Apply(Arg.Any<Project>());
    }

    [Fact]
    public void ReplacedProjectWithMatchingSceneId_RejectsOldContext()
    {
        Scene originalScene = _project.AddScene("Original scene");
        long originalRevision = ActivateProject();

        Project replacement = new() { Title = "Replacement story" };
        Scene replacementScene = replacement.AddScene("Replacement scene");

        Assert.Equal(originalScene.Id, replacementScene.Id);

        IProjectHistory replacementHistory = Substitute.For<IProjectHistory>();
        replacementHistory.CurrentProject.Returns(replacement);

        string replacementFolder = System.IO.Path.Combine(_projectFolder, "replacement");
        _session.SetProject(replacementHistory, replacementFolder, isSaved: true);

        RenameSceneCommand command = new(originalScene.Id, "Unwanted name");

        SceneEditResult result =
            AssertNoEdit(command, originalRevision, SceneEditStatus.StaleContext);

        Assert.Equal(originalScene.Id, result.SceneId);
        Assert.Equal("Original scene", originalScene.Name);
        Assert.Equal("Replacement scene", replacementScene.Name);
        Assert.Same(replacement, _session.Project);

        replacementHistory.DidNotReceive().Edit(
            Arg.Any<string>(), Arg.Any<Action<Project>>(), Arg.Any<string?>());
    }

    [Fact]
    public void ApplyFailure_PropagatesAndTracksPartialChanges()
    {
        long revision = ActivateProject();
        ISceneEditCommand command = CreateCommand(SceneEditStatus.Succeeded);
        InvalidOperationException expected = new("Apply failed.");

        command.Apply(_project).Returns(_ =>
        {
            _project.AddScene("Partially created scene");
            throw expected;
        });

        InvalidOperationException actual = Assert.Throws<InvalidOperationException>(
            () => _service.Execute(command, revision));

        Assert.Same(expected, actual);
        Assert.Equal("Partially created scene", Assert.Single(_project.Scenes).Name);
        Assert.True(_session.IsModified);
        Assert.True(_session.CaptureSavePoint() > revision);

        _historySpy.Received(1).Edit(
            "Scene edit", Arg.Any<Action<Project>>(), null);
    }

    public void Dispose()
    {
        _innerHistory.Changed -= OnInnerHistoryChanged;
        _sessionHistory.Dispose();
        _session.Dispose();
    }

    private long ActivateProject()
    {
        _session.SetProject(_historySpy, _projectFolder, isSaved: true);

        return _session.CaptureSavePoint();
    }

    private SceneEditResult AssertNoEdit(ISceneEditCommand command, long expectedRevision, SceneEditStatus expectedStatus)
    {
        Project project = _session.Project ?? _project;

        Scene[] scenes = project.Scenes.ToArray();
        string[] names = project.Scenes.Select(scene => scene.Name).ToArray();
        Dictionary<string, int> counters = project.IdCounters;
        string title = project.Title;
        string? startSceneId = project.StartSceneId;
        long? revision = _session.CaptureCurrentRevision();
        bool isModified = _session.IsModified;

        _historySpy.ClearReceivedCalls();

        SceneEditResult result = _service.Execute(command, expectedRevision);

        Assert.Equal(expectedStatus, result.Status);
        Assert.False(result.HasChanges);
        Assert.Same(project, _session.Project ?? _project);
        Assert.Equal(scenes, project.Scenes.ToArray());
        Assert.Equal(names, project.Scenes.Select(scene => scene.Name).ToArray());
        Assert.Equal(counters, project.IdCounters);
        Assert.Equal(title, project.Title);
        Assert.Equal(startSceneId, project.StartSceneId);
        Assert.Equal(revision, _session.CaptureCurrentRevision());
        Assert.Equal(isModified, _session.IsModified);

        _historySpy.DidNotReceive().Edit(
            Arg.Any<string>(), Arg.Any<Action<Project>>(), Arg.Any<string?>());

        return result;
    }

    private static ISceneEditCommand CreateCommand(SceneEditStatus status)
    {
        ISceneEditCommand command = Substitute.For<ISceneEditCommand>();

        command.Description.Returns("Scene edit");
        command.SceneId.Returns("scene_1");
        command.Validate(Arg.Any<Project>()).Returns(status);

        return command;
    }

    private void OnInnerHistoryChanged(object? sender, EventArgs eventArgs)
    {
        _historySpy.Changed += Raise.EventWith(_historySpy, EventArgs.Empty);
    }
}