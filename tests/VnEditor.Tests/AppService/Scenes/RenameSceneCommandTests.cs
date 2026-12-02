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
/// Verifica la validazione e la normalizzazione del nome durante la rinomina.
/// Controlla la conservazione di identità, blocchi, riferimenti e contatori,
/// insieme all'assenza di modifiche nei casi invariati o rifiutati.
/// </summary>
public sealed class RenameSceneCommandTests
{
    private readonly Project _project = new() { Title = "Story" };
    private readonly Scene _scene;

    public RenameSceneCommandTests()
    {
        _scene = _project.AddScene("Original");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\r\n")]
    public void InvalidName_IsRejectedWithoutChangingProject(string? name)
    {
        Dictionary<string, int> counters = _project.IdCounters;
        RenameSceneCommand command = new(_scene.Id, name);

        Assert.Equal(SceneEditStatus.InvalidName, command.Validate(_project));

        Assert.ThrowsAny<ArgumentException>(() => command.Apply(_project));

        AssertOriginalSceneUnchanged(counters);
    }

    [Theory]
    [InlineData("Renamed", "Renamed")]
    [InlineData("  Renamed  ", "Renamed")]
    [InlineData("  First  meeting  ", "First  meeting")]
    [InlineData("  Café 🌅  ", "Café 🌅")]
    public void ValidName_ChangesNameAndPreservesIdentity(string name, string expectedName)
    {
        string originalId = _scene.Id;
        Dictionary<string, int> counters = _project.IdCounters;
        RenameSceneCommand command = new(originalId, name);

        Assert.Equal(SceneEditStatus.Succeeded, command.Validate(_project));

        string sceneId = command.Apply(_project);

        Assert.Equal(originalId, sceneId);
        Assert.Equal(originalId, _scene.Id);
        Assert.Equal(expectedName, _scene.Name);
        Assert.Equal(originalId, _project.StartSceneId);
        Assert.Same(_scene, Assert.Single(_project.Scenes));
        Assert.Equal(counters, _project.IdCounters);
    }

    [Theory]
    [InlineData("Original")]
    [InlineData("  Original  ")]
    public void UnchangedName_ReturnsUnchangedWithoutMutatingProject(string name)
    {
        Dictionary<string, int> counters = _project.IdCounters;
        RenameSceneCommand command = new(_scene.Id, name);

        SceneEditStatus status = command.Validate(_project);

        Assert.Equal(SceneEditStatus.Unchanged, status);
        AssertOriginalSceneUnchanged(counters);
    }

    [Fact]
    public void MissingScene_IsRejectedWithoutChangingProject()
    {
        Dictionary<string, int> counters = _project.IdCounters;
        RenameSceneCommand command = new("scene_missing", "Renamed");

        Assert.Equal(SceneEditStatus.SceneNotFound, command.Validate(_project));

        Assert.Throws<InvalidOperationException>(() => command.Apply(_project));

        AssertOriginalSceneUnchanged(counters);
    }

    [Fact]
    public void Validation_DoesNotChangeProjectOrConsumeIds()
    {
        Dictionary<string, int> counters = _project.IdCounters;
        RenameSceneCommand command = new(_scene.Id, "Renamed");

        SceneEditStatus first = command.Validate(_project);
        SceneEditStatus second = command.Validate(_project);

        Assert.Equal(SceneEditStatus.Succeeded, first);
        Assert.Equal(first, second);
        AssertOriginalSceneUnchanged(counters);
    }

    [Fact]
    public void Apply_AllowsDuplicateNamesWithDistinctIds()
    {
        Scene other = _project.AddScene("Existing name");
        RenameSceneCommand command = new(_scene.Id, "  Existing name  ");

        Assert.Equal(SceneEditStatus.Succeeded, command.Validate(_project));

        string sceneId = command.Apply(_project);

        Assert.Equal(_scene.Id, sceneId);
        Assert.Equal(other.Name, _scene.Name);
        Assert.NotEqual(other.Id, _scene.Id);
        Assert.Equal(2, _project.Scenes.Count);
        Assert.Equal(_scene.Id, _project.StartSceneId);
    }

    [Fact]
    public void Apply_PreservesBlocksAndIncomingReferences()
    {
        string originalId = _scene.Id;

        DialogueBlock dialogue = new()
        {
            CharacterId = _project.AddCharacter("Alex").Id,
            Text = "Hello."
        };

        _scene.Blocks.Add(dialogue);

        Scene source = _project.AddScene("Source");
        Block incomingBlock = new ReferencingTestBlock(originalId);
        source.Blocks.Add(incomingBlock);

        Block[] originalBlocks = _scene.Blocks.ToArray();
        Dictionary<string, int> counters = _project.IdCounters;

        IReadOnlyList<IncomingSceneReference> referencesBefore =
            SceneReferenceFinder.FindIncomingReferences(_project, originalId);

        Assert.Single(referencesBefore);

        RenameSceneCommand command = new(originalId, "Renamed");

        Assert.Equal(SceneEditStatus.Succeeded, command.Validate(_project));

        string sceneId = command.Apply(_project);

        IReadOnlyList<IncomingSceneReference> referencesAfter =
            SceneReferenceFinder.FindIncomingReferences(_project, originalId);

        Assert.Equal(originalId, sceneId);
        Assert.Equal("Renamed", _scene.Name);
        Assert.Same(_scene, _project.FindScene(originalId));
        Assert.Equal(originalId, _project.StartSceneId);
        Assert.Equal(originalBlocks, _scene.Blocks.ToArray());
        Assert.Equal("Hello.", dialogue.Text);
        Assert.Equal(counters, _project.IdCounters);
        Assert.Same(incomingBlock, Assert.Single(source.Blocks));
        Assert.Equal(referencesBefore.ToArray(), referencesAfter.ToArray());
    }

    private void AssertOriginalSceneUnchanged(Dictionary<string, int> counters)
    {
        Assert.Same(_scene, Assert.Single(_project.Scenes));
        Assert.Equal("Original", _scene.Name);
        Assert.Equal(_scene.Id, _project.StartSceneId);
        Assert.Equal(counters, _project.IdCounters);
        Assert.Empty(_scene.Blocks);
    }

    /// <summary>
    /// Espone un riferimento entrante per verificare che la rinomina
    /// conservi il collegamento tramite ID stabile.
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