using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VnEditor.AppService.History;
using VnEditor.AppService.Scenes;
using VnEditor.AppService.Sessions;
using VnEditor.Domain;
using VnEditor.Domain.Scenes;
using VnEditor.Domain.Scenes.Blocks;
using VnEditor.Infrastructure.History;
using Xunit;

namespace VnEditor.Tests.AppService.Scenes;

/// <summary>
/// Verifica il riepilogo dell'eliminazione: identità della scena,
/// revisione, riferimenti entranti e scena iniziale sostitutiva.
/// Controlla l'assenza di modifiche durante la query e la stabilità
/// della fotografia restituita dopo modifiche o sostituzioni del progetto.
/// </summary>
public sealed class SceneDeletionQueryTests : IDisposable
{
    private readonly Project _project = new() { Title = "Story" };
    private readonly ProjectSession _session = new();
    private readonly Scene _target;
    private readonly SessionProjectHistory _history;
    private readonly SceneDeletionQuery _query;

    private readonly string _projectFolder =
        Path.Combine(Path.GetTempPath(), "NovellySceneDeletionQueryTests");

    public SceneDeletionQueryTests()
    {
        _target = _project.AddScene("Target");
        _history = new SessionProjectHistory(_session);
        _query = new SceneDeletionQuery(_session, _history);
    }

    [Fact]
    public void NoProject_ReturnsNull()
    {
        SceneDeletionInfo? result = _query.Execute(_target.Id);

        Assert.Null(result);
        Assert.False(_session.HasProject);
    }

    [Fact]
    public void MissingScene_ReturnsNullWithoutChangingSession()
    {
        long revision = ActivateProject();
        Dictionary<string, int> counters = _project.IdCounters;

        SceneDeletionInfo? result = _query.Execute("scene_missing");

        Assert.Null(result);
        Assert.Same(_target, Assert.Single(_project.Scenes));
        Assert.Equal(_target.Id, _project.StartSceneId);
        Assert.Equal(counters, _project.IdCounters);
        Assert.Equal(revision, _session.CaptureSavePoint());
        Assert.False(_session.IsModified);
    }

    [Fact]
    public void ExistingScene_ContainsIdentityAndCurrentRevision()
    {
        long revision = ActivateProject();

        SceneDeletionInfo result =
            Assert.IsType<SceneDeletionInfo>(_query.Execute(_target.Id));

        Assert.Equal(_target.Id, result.SceneId);
        Assert.Equal("Target", result.SceneName);
        Assert.Equal(revision, result.ExpectedRevision);
        Assert.Empty(result.IncomingReferences);
    }

    [Fact]
    public void StartScene_ReportsFirstRemainingScene()
    {
        Scene start = _project.AddScene("Start");
        _project.AddScene("Last");
        _project.StartSceneId = start.Id;
        ActivateProject();

        SceneDeletionInfo result =
            Assert.IsType<SceneDeletionInfo>(_query.Execute(start.Id));

        Assert.True(result.IsStartScene);
        Assert.Equal(start.Id, result.SceneId);
        Assert.Equal(_target.Id, result.ReplacementStartSceneId);
        Assert.Equal("Target", result.ReplacementStartSceneName);
        Assert.Equal(start.Id, _project.StartSceneId);
        Assert.Equal(3, _project.Scenes.Count);
    }

    [Fact]
    public void NonStartScene_DoesNotReportReplacement()
    {
        Scene other = _project.AddScene("Other");
        ActivateProject();

        SceneDeletionInfo result =
            Assert.IsType<SceneDeletionInfo>(_query.Execute(other.Id));

        Assert.False(result.IsStartScene);
        Assert.Null(result.ReplacementStartSceneId);
        Assert.Null(result.ReplacementStartSceneName);
        Assert.Empty(result.IncomingReferences);
        Assert.Equal(_target.Id, _project.StartSceneId);
    }

    [Fact]
    public void LastScene_ReportsNoReplacement()
    {
        ActivateProject();

        SceneDeletionInfo result =
            Assert.IsType<SceneDeletionInfo>(_query.Execute(_target.Id));

        Assert.True(result.IsStartScene);
        Assert.Null(result.ReplacementStartSceneId);
        Assert.Null(result.ReplacementStartSceneName);
        Assert.Same(_target, Assert.Single(_project.Scenes));
        Assert.Equal(_target.Id, _project.StartSceneId);
    }

    [Fact]
    public void References_IncludeSelfAndExternalExitsInOrder()
    {
        Block selfReference = new ReferencingTestBlock(
            new SceneReference(_target.Id, "Self exit"));

        _target.Blocks.Add(selfReference);

        Scene source = _project.AddScene("Source");

        Block externalReference = new ReferencingTestBlock(
            new SceneReference(_target.Id, "First external exit"),
            new SceneReference(_target.Id, "Second external exit"));

        source.Blocks.Add(externalReference);
        _project.StartSceneId = source.Id;

        ActivateProject();

        SceneDeletionInfo result =
            Assert.IsType<SceneDeletionInfo>(_query.Execute(_target.Id));

        string[] expectedDescriptions =
            ["Self exit", "First external exit", "Second external exit"];

        Assert.False(result.IsStartScene);

        Assert.Equal(
            expectedDescriptions,
            result.IncomingReferences.Select(reference => reference.Description));

        Assert.Equal(_target.Id, result.IncomingReferences[0].SourceSceneId);
        Assert.Equal(selfReference.Id, result.IncomingReferences[0].SourceBlockId);

        Assert.Equal(source.Id, result.IncomingReferences[1].SourceSceneId);
        Assert.Equal(source.Id, result.IncomingReferences[2].SourceSceneId);

        Assert.All(result.IncomingReferences, reference =>
        {
            Assert.Equal(_target.Id, reference.TargetSceneId);
        });
    }

    [Fact]
    public void Query_PreservesProjectRevisionAndDirtyState()
    {
        Scene source = _project.AddScene("Source");

        Block block = new ReferencingTestBlock(
            new SceneReference(_target.Id, "Incoming exit"));

        source.Blocks.Add(block);
        ActivateProject();

        _history.Edit("Rename project", project => project.Title = "Updated story");

        long revision = _session.CaptureSavePoint();
        Scene[] scenes = _project.Scenes.ToArray();
        Dictionary<string, int> counters = _project.IdCounters;
        string? startSceneId = _project.StartSceneId;

        int historyNotifications = 0;
        int stateNotifications = 0;

        _history.Changed += (_, _) => historyNotifications++;
        _session.StateChanged += (_, _) => stateNotifications++;

        SceneDeletionInfo result =
            Assert.IsType<SceneDeletionInfo>(_query.Execute(_target.Id));

        Assert.Equal(revision, result.ExpectedRevision);
        Assert.Equal(revision, _session.CaptureSavePoint());
        Assert.True(_session.IsModified);
        Assert.Equal("Updated story", _project.Title);
        Assert.Equal("Target", _target.Name);
        Assert.Equal("Source", source.Name);
        Assert.Equal(scenes, _project.Scenes.ToArray());
        Assert.Equal(counters, _project.IdCounters);
        Assert.Equal(startSceneId, _project.StartSceneId);
        Assert.Same(block, Assert.Single(source.Blocks));
        Assert.Equal(0, historyNotifications);
        Assert.Equal(0, stateNotifications);
    }

    [Fact]
    public void Snapshot_PreservesValuesAfterLaterEdits()
    {
        Scene source = _project.AddScene("Source");

        source.Blocks.Add(new ReferencingTestBlock(
            new SceneReference(_target.Id, "Incoming exit")));

        long revision = ActivateProject();

        SceneDeletionInfo result =
            Assert.IsType<SceneDeletionInfo>(_query.Execute(_target.Id));

        _history.Edit("Update scenes", project =>
        {
            project.FindScene(_target.Id)!.Name = "Updated target";
            project.FindScene(source.Id)!.Name = "Updated source";
            project.StartSceneId = source.Id;
        });

        IncomingSceneReference reference = Assert.Single(result.IncomingReferences);

        Assert.Equal("Target", result.SceneName);
        Assert.True(result.IsStartScene);
        Assert.Equal(source.Id, result.ReplacementStartSceneId);
        Assert.Equal("Source", result.ReplacementStartSceneName);
        Assert.Equal("Source", reference.SourceSceneName);
        Assert.Equal(_target.Id, reference.TargetSceneId);
        Assert.Equal(revision, result.ExpectedRevision);
        Assert.True(_session.CaptureSavePoint() > result.ExpectedRevision);

        Assert.Equal("Updated target", _target.Name);
        Assert.Equal("Updated source", source.Name);
        Assert.Equal(source.Id, _project.StartSceneId);
    }

    [Fact]
    public void ProjectReplacement_UsesCurrentProjectWithMatchingIds()
    {
        long originalRevision = ActivateProject();

        Project replacement = new() { Title = "Replacement story" };
        Scene replacementScene = replacement.AddScene("Replacement scene");

        Assert.Equal(_target.Id, replacementScene.Id);

        PassThroughProjectHistory replacementHistory = new(replacement);
        string replacementFolder = Path.Combine(_projectFolder, "replacement");

        _session.SetProject(replacementHistory, replacementFolder, isSaved: true);

        SceneDeletionInfo result =
            Assert.IsType<SceneDeletionInfo>(_query.Execute(_target.Id));

        Assert.Equal(replacementScene.Id, result.SceneId);
        Assert.Equal("Replacement scene", result.SceneName);
        Assert.Equal(_session.CaptureSavePoint(), result.ExpectedRevision);
        Assert.NotEqual(originalRevision, result.ExpectedRevision);
        Assert.Same(replacement, _history.CurrentProject);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void InvalidSceneId_ThrowsWithoutChangingSession(string? sceneId)
    {
        long revision = ActivateProject();

        Assert.ThrowsAny<ArgumentException>(() => _query.Execute(sceneId!));

        Assert.Same(_target, Assert.Single(_project.Scenes));
        Assert.Equal(_target.Id, _project.StartSceneId);
        Assert.Equal(revision, _session.CaptureSavePoint());
        Assert.False(_session.IsModified);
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

    /// <summary>
    /// Espone uscite configurabili per verificare i riferimenti
    /// presenti nella fotografia dell'eliminazione.
    /// </summary>
    private sealed class ReferencingTestBlock : Block, ISceneReferencingBlock
    {
        private readonly IReadOnlyList<SceneReference> _references;

        public ReferencingTestBlock(params SceneReference[] references)
        {
            _references = Array.AsReadOnly(references);
        }

        public override string Label => "Scene reference";

        public IEnumerable<SceneReference> GetSceneReferences()
        {
            return _references;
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