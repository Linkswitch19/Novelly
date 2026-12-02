using System;
using System.Collections.Generic;
using System.Linq;
using VnEditor.AppService.Scenes;
using VnEditor.Domain;
using VnEditor.Domain.Scenes;
using VnEditor.Domain.Scenes.Blocks;
using Xunit;

namespace VnEditor.Tests.AppService.Scenes;

/// <summary>
/// Verifica le regole referenziali del comando di eliminazione.
/// Controlla riferimenti esterni, autoriferimenti, destinazioni diverse,
/// coerenza della scena iniziale e assenza di modifiche nella validazione.
/// </summary>
public sealed class DeleteSceneCommandTests
{
    private readonly Project _project = new() { Title = "Story" };
    private readonly Scene _target;

    public DeleteSceneCommandTests()
    {
        _target = _project.AddScene("Target");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExternalReferences_BlockDeletion(bool includeSelfReference)
    {
        if (includeSelfReference)
        {
            _target.Blocks.Add(
                new ReferencingTestBlock(new SceneReference(_target.Id, "Self exit")));
        }

        Scene source = _project.AddScene("Source");
        Block incomingBlock = new ReferencingTestBlock(
            new SceneReference(_target.Id, "External exit"));

        source.Blocks.Add(incomingBlock);

        Scene[] scenes = _project.Scenes.ToArray();
        Block[] targetBlocks = _target.Blocks.ToArray();
        Dictionary<string, int> counters = _project.IdCounters;
        DeleteSceneCommand command = new(_target.Id);

        SceneEditStatus status = command.Validate(_project);

        Assert.Equal(SceneEditStatus.Referenced, status);
        Assert.Equal(scenes, _project.Scenes.ToArray());
        Assert.Equal(targetBlocks, _target.Blocks.ToArray());
        Assert.Same(incomingBlock, Assert.Single(source.Blocks));
        Assert.Same(_target, _project.FindScene(_target.Id));
        Assert.Equal(_target.Id, _project.StartSceneId);
        Assert.Equal(counters, _project.IdCounters);
    }

    [Fact]
    public void MissingScene_IsRejectedWithoutChangingProject()
    {
        Dictionary<string, int> counters = _project.IdCounters;
        DeleteSceneCommand command = new("scene_missing");

        Assert.Equal(SceneEditStatus.SceneNotFound, command.Validate(_project));

        Assert.Throws<InvalidOperationException>(() => command.Apply(_project));

        Assert.Same(_target, Assert.Single(_project.Scenes));
        Assert.Equal(_target.Id, _project.StartSceneId);
        Assert.Equal(counters, _project.IdCounters);
    }

    [Fact]
    public void SelfReferences_AllowDeletionOfLastScene()
    {
        _target.Blocks.Add(
            new ReferencingTestBlock(new SceneReference(_target.Id, "Self exit")));

        Dictionary<string, int> counters = _project.IdCounters;
        DeleteSceneCommand command = new(_target.Id);

        Assert.Equal(SceneEditStatus.Succeeded, command.Validate(_project));

        string sceneId = command.Apply(_project);

        Assert.Equal(_target.Id, sceneId);
        Assert.Empty(_project.Scenes);
        Assert.Null(_project.StartSceneId);
        Assert.Equal(counters, _project.IdCounters);

        Assert.Empty(
            SceneReferenceFinder.FindIncomingReferences(_project, sceneId));
    }

    [Fact]
    public void DeletingNonStartScene_PreservesStartScene()
    {
        Scene other = _project.AddScene("Other");
        Dictionary<string, int> counters = _project.IdCounters;
        DeleteSceneCommand command = new(other.Id);

        Assert.Equal(SceneEditStatus.Succeeded, command.Validate(_project));

        string sceneId = command.Apply(_project);

        Assert.Equal(other.Id, sceneId);
        Assert.Same(_target, Assert.Single(_project.Scenes));
        Assert.Equal(_target.Id, _project.StartSceneId);
        Assert.Equal(counters, _project.IdCounters);
    }

    [Fact]
    public void ReferencesToOtherScenes_DoNotBlockDeletion()
    {
        Scene other = _project.AddScene("Other");
        Scene source = _project.AddScene("Source");

        Block incomingBlock = new ReferencingTestBlock(
            new SceneReference(other.Id, "Other destination"));

        source.Blocks.Add(incomingBlock);

        IReadOnlyList<IncomingSceneReference> referencesBefore =
            SceneReferenceFinder.FindIncomingReferences(_project, other.Id);

        Assert.Single(referencesBefore);

        Dictionary<string, int> counters = _project.IdCounters;
        DeleteSceneCommand command = new(_target.Id);

        Assert.Equal(SceneEditStatus.Succeeded, command.Validate(_project));

        string sceneId = command.Apply(_project);

        IReadOnlyList<IncomingSceneReference> referencesAfter =
            SceneReferenceFinder.FindIncomingReferences(_project, other.Id);

        Assert.Equal(_target.Id, sceneId);
        Assert.Null(_project.FindScene(sceneId));
        Assert.Equal(other.Id, _project.StartSceneId);
        Assert.Equal(counters, _project.IdCounters);
        Assert.Same(incomingBlock, Assert.Single(source.Blocks));
        Assert.Equal(referencesBefore.ToArray(), referencesAfter.ToArray());

        Assert.Collection(
            _project.Scenes,
            scene => Assert.Same(other, scene),
            scene => Assert.Same(source, scene));
    }

    [Fact]
    public void OutgoingReferences_DoNotBlockDeletion()
    {
        Scene other = _project.AddScene("Other");

        _target.Blocks.Add(
            new ReferencingTestBlock(new SceneReference(other.Id, "Outgoing exit")));

        Dictionary<string, int> counters = _project.IdCounters;
        DeleteSceneCommand command = new(_target.Id);

        Assert.Equal(SceneEditStatus.Succeeded, command.Validate(_project));

        string sceneId = command.Apply(_project);

        Assert.Equal(_target.Id, sceneId);
        Assert.Same(other, Assert.Single(_project.Scenes));
        Assert.Equal(other.Id, _project.StartSceneId);
        Assert.Equal(counters, _project.IdCounters);

        Assert.Empty(
            SceneReferenceFinder.FindIncomingReferences(_project, other.Id));
    }

    [Fact]
    public void Validation_DoesNotChangeProjectOrConsumeIds()
    {
        Block selfReference = new ReferencingTestBlock(
            new SceneReference(_target.Id, "Self exit"));

        _target.Blocks.Add(selfReference);

        Dictionary<string, int> counters = _project.IdCounters;
        DeleteSceneCommand command = new(_target.Id);

        SceneEditStatus first = command.Validate(_project);
        SceneEditStatus second = command.Validate(_project);

        Assert.Equal(SceneEditStatus.Succeeded, first);
        Assert.Equal(first, second);
        Assert.Same(_target, Assert.Single(_project.Scenes));
        Assert.Same(selfReference, Assert.Single(_target.Blocks));
        Assert.Equal(_target.Id, _project.StartSceneId);
        Assert.Equal(counters, _project.IdCounters);
    }

    [Fact]
    public void Revalidation_DetectsNewIncomingReference()
    {
        Scene source = _project.AddScene("Source");
        DeleteSceneCommand command = new(_target.Id);

        Assert.Equal(SceneEditStatus.Succeeded, command.Validate(_project));

        Block incomingBlock = new ReferencingTestBlock(
            new SceneReference(_target.Id, "New incoming exit"));

        source.Blocks.Add(incomingBlock);

        SceneEditStatus status = command.Validate(_project);

        Assert.Equal(SceneEditStatus.Referenced, status);
        Assert.Equal(2, _project.Scenes.Count);
        Assert.Same(_target, _project.FindScene(_target.Id));
        Assert.Same(incomingBlock, Assert.Single(source.Blocks));
        Assert.Equal(_target.Id, _project.StartSceneId);
    }

    /// <summary>
    /// Espone riferimenti configurabili per verificare le regole
    /// di eliminazione senza introdurre nuovi blocchi nel dominio.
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