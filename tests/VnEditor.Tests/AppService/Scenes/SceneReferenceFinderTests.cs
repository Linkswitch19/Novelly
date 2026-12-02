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
/// Verifica la ricerca dei riferimenti entranti alle scene:
/// contesto della sorgente, ordine, ripetizioni e autoriferimenti.
/// Controlla inoltre che la ricerca non modifichi il progetto.
/// </summary>
public sealed class SceneReferenceFinderTests
{
    private readonly Project _project = new() { Title = "Story" };
    private readonly Scene _target;
    private readonly Scene _source;

    public SceneReferenceFinderTests()
    {
        _target = _project.AddScene("Target");
        _source = _project.AddScene("Source");
    }

    [Fact]
    public void MatchingReference_ContainsSourceContextAndOneBasedPosition()
    {
        string musicId = _project.AddMusic("Theme", "theme.ogg").Id;
        _source.Blocks.Add(new MusicBlock { MusicId = musicId });

        Block block = new ReferencingTestBlock(
            new SceneReference(_target.Id, "First exit"));

        _source.Blocks.Add(block);

        IncomingSceneReference reference = Assert.Single(
            SceneReferenceFinder.FindIncomingReferences(_project, _target.Id));

        Assert.Equal(_source.Id, reference.SourceSceneId);
        Assert.Equal(_source.Name, reference.SourceSceneName);
        Assert.Equal(block.Id, reference.SourceBlockId);
        Assert.Equal(2, reference.SourceBlockPosition);
        Assert.Equal(_target.Id, reference.TargetSceneId);
        Assert.Equal("First exit", reference.Description);
    }

    [Fact]
    public void BlocksWithoutSceneReferences_ReturnEmptyList()
    {
        string musicId = _project.AddMusic("Theme", "theme.ogg").Id;
        _source.Blocks.Add(new MusicBlock { MusicId = musicId });

        IReadOnlyList<IncomingSceneReference> references =
            SceneReferenceFinder.FindIncomingReferences(_project, _target.Id);

        Assert.Empty(references);
    }

    [Fact]
    public void RepeatedTargets_ArePreservedAndOtherDestinationsAreIgnored()
    {
        Scene otherTarget = _project.AddScene("Other target");

        Block block = new ReferencingTestBlock(
            new SceneReference(_target.Id, "First exit"),
            new SceneReference(otherTarget.Id, "Other exit"),
            new SceneReference(_target.Id, "Second exit"));

        _source.Blocks.Add(block);

        IReadOnlyList<IncomingSceneReference> references =
            SceneReferenceFinder.FindIncomingReferences(_project, _target.Id);

        string[] expectedDescriptions = ["First exit", "Second exit"];

        Assert.Equal(expectedDescriptions, references.Select(reference => reference.Description));

        Assert.All(references, reference =>
        {
            Assert.Equal(block.Id, reference.SourceBlockId);
            Assert.Equal(_target.Id, reference.TargetSceneId);
        });
    }

    [Fact]
    public void References_FollowSceneBlockAndExitOrder()
    {
        Scene secondSource = _project.AddScene("Second source");

        _source.Blocks.Add(new ReferencingTestBlock(
            new SceneReference(_target.Id, "First exit"),
            new SceneReference(_target.Id, "Second exit")));

        _source.Blocks.Add(new ReferencingTestBlock(
            new SceneReference(_target.Id, "Third exit")));

        secondSource.Blocks.Add(new ReferencingTestBlock(
            new SceneReference(_target.Id, "Fourth exit")));

        IReadOnlyList<IncomingSceneReference> references =
            SceneReferenceFinder.FindIncomingReferences(_project, _target.Id);

        string[] expectedDescriptions = ["First exit", "Second exit", "Third exit", "Fourth exit"];
        string[] expectedSources = [_source.Id, _source.Id, _source.Id, secondSource.Id];
        int[] expectedPositions = [1, 1, 2, 1];

        Assert.Equal(expectedDescriptions, references.Select(reference => reference.Description));
        Assert.Equal(expectedSources, references.Select(reference => reference.SourceSceneId));
        Assert.Equal(expectedPositions, references.Select(reference => reference.SourceBlockPosition));
    }

    [Fact]
    public void MovingScene_PreservesIncomingReferenceToStableTarget()
    {
        string targetId = _target.Id;
        Block block = new ReferencingTestBlock(new SceneReference(targetId, "Continue"));
        _source.Blocks.Add(block);

        IncomingSceneReference before = Assert.Single(
            SceneReferenceFinder.FindIncomingReferences(_project, targetId));

        Assert.True(_project.MoveScene(_source.Id, 0));

        IncomingSceneReference after = Assert.Single(
            SceneReferenceFinder.FindIncomingReferences(_project, targetId));

        Assert.Same(_source, _project.Scenes[0]);
        Assert.Same(_target, _project.Scenes[1]);
        Assert.Same(block, Assert.Single(_source.Blocks));
        Assert.Equal(before, after);
    }

    [Fact]
    public void SelfReference_IsIncluded()
    {
        Block block = new ReferencingTestBlock(
            new SceneReference(_target.Id, "Repeat this scene"));

        _target.Blocks.Add(block);

        IncomingSceneReference reference = Assert.Single(
            SceneReferenceFinder.FindIncomingReferences(_project, _target.Id));

        Assert.Equal(_target.Id, reference.SourceSceneId);
        Assert.Equal(_target.Id, reference.TargetSceneId);
        Assert.Equal(block.Id, reference.SourceBlockId);
        Assert.Equal("Repeat this scene", reference.Description);
    }

    [Fact]
    public void MissingTargetScene_StillFindsReferencesToItsId()
    {
        const string missingId = "scene_missing";

        _source.Blocks.Add(new ReferencingTestBlock(
            new SceneReference(missingId, "Missing destination")));

        IncomingSceneReference reference = Assert.Single(
            SceneReferenceFinder.FindIncomingReferences(_project, missingId));

        Assert.Null(_project.FindScene(missingId));
        Assert.Equal(missingId, reference.TargetSceneId);
        Assert.Equal(_source.Id, reference.SourceSceneId);
        Assert.Equal("Missing destination", reference.Description);
    }

    [Fact]
    public void RepeatedSearches_PreserveProjectAndReturnEquivalentResults()
    {
        Block block = new ReferencingTestBlock(
            new SceneReference(_target.Id, "First exit"));

        _source.Blocks.Add(block);

        Scene[] originalScenes = _project.Scenes.ToArray();
        Block[] originalBlocks = _source.Blocks.ToArray();
        Dictionary<string, int> originalCounters = _project.IdCounters;
        string? originalStartSceneId = _project.StartSceneId;

        IReadOnlyList<IncomingSceneReference> first =
            SceneReferenceFinder.FindIncomingReferences(_project, _target.Id);

        IReadOnlyList<IncomingSceneReference> second =
            SceneReferenceFinder.FindIncomingReferences(_project, _target.Id);

        Assert.Equal(first.ToArray(), second.ToArray());
        Assert.Equal(originalScenes, _project.Scenes.ToArray());
        Assert.Equal(originalBlocks, _source.Blocks.ToArray());
        Assert.Equal(originalCounters, _project.IdCounters);
        Assert.Equal(originalStartSceneId, _project.StartSceneId);
        Assert.Equal("Target", _target.Name);
        Assert.Equal("Source", _source.Name);
    }

    [Fact]
    public void NullProject_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() =>
            SceneReferenceFinder.FindIncomingReferences(null!, _target.Id));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void InvalidTargetId_ThrowsArgumentException(string? targetSceneId)
    {
        Assert.ThrowsAny<ArgumentException>(() =>
            SceneReferenceFinder.FindIncomingReferences(_project, targetSceneId!));
    }

    /// <summary>
    /// Espone uscite configurabili per verificare il contratto dei riferimenti
    /// senza introdurre nuovi tipi di blocco nel dominio.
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