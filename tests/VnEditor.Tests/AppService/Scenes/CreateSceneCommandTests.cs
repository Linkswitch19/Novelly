using System;
using System.Collections.Generic;
using VnEditor.AppService.Scenes;
using VnEditor.Domain;
using VnEditor.Domain.Scenes;
using Xunit;

namespace VnEditor.Tests.AppService.Scenes;

/// <summary>
/// Verifica la validazione e la normalizzazione del nome nella creazione.
/// Controlla la scena creata, l'assegnazione iniziale, i nomi duplicati
/// e l'assenza di modifiche durante la validazione o in caso di rifiuto.
/// </summary>
public sealed class CreateSceneCommandTests
{
    private readonly Project _project = new() { Title = "Story" };

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\r\n")]
    public void InvalidName_IsRejectedWithoutChangingProject(string? name)
    {
        CreateSceneCommand command = new(name);

        Assert.Equal(SceneEditStatus.InvalidName, command.Validate(_project));

        Assert.ThrowsAny<ArgumentException>(() => command.Apply(_project));

        Assert.Empty(_project.Scenes);
        Assert.Empty(_project.IdCounters);
        Assert.Null(_project.StartSceneId);
    }

    [Theory]
    [InlineData("Opening", "Opening")]
    [InlineData("  Opening  ", "Opening")]
    [InlineData("  First  meeting  ", "First  meeting")]
    [InlineData("  Café 🌅  ", "Café 🌅")]
    [InlineData("  Scene: a / b?  ", "Scene: a / b?")]
    public void ValidName_CreatesFirstSceneWithNormalizedName(string name, string expectedName)
    {
        CreateSceneCommand command = new(name);

        Assert.Equal(SceneEditStatus.Succeeded, command.Validate(_project));

        string sceneId = command.Apply(_project);
        Scene scene = Assert.Single(_project.Scenes);

        Assert.NotEmpty(sceneId);
        Assert.Equal(sceneId, scene.Id);
        Assert.Equal(expectedName, scene.Name);
        Assert.Equal(sceneId, _project.StartSceneId);
    }

    [Fact]
    public void Validation_DoesNotChangeProjectOrConsumeIds()
    {
        Scene existing = _project.AddScene("Existing");
        Dictionary<string, int> counters = _project.IdCounters;
        CreateSceneCommand command = new("Next scene");

        SceneEditStatus first = command.Validate(_project);
        SceneEditStatus second = command.Validate(_project);

        Assert.Equal(SceneEditStatus.Succeeded, first);
        Assert.Equal(first, second);
        Assert.Same(existing, Assert.Single(_project.Scenes));
        Assert.Equal("Existing", existing.Name);
        Assert.Equal(existing.Id, _project.StartSceneId);
        Assert.Equal(counters, _project.IdCounters);
    }

    [Fact]
    public void Apply_PreservesExistingStartScene()
    {
        Scene existing = _project.AddScene("Existing");
        CreateSceneCommand command = new("Next scene");

        string sceneId = command.Apply(_project);

        Assert.Equal(existing.Id, _project.StartSceneId);
        Assert.NotEqual(existing.Id, sceneId);

        Assert.Collection(
            _project.Scenes,
            scene => Assert.Same(existing, scene),
            scene =>
            {
                Assert.Equal(sceneId, scene.Id);
                Assert.Equal("Next scene", scene.Name);
            });
    }

    [Fact]
    public void Apply_AllowsDuplicateNamesWithDistinctIds()
    {
        Scene existing = _project.AddScene("Opening");
        CreateSceneCommand command = new("  Opening  ");

        Assert.Equal(SceneEditStatus.Succeeded, command.Validate(_project));

        string sceneId = command.Apply(_project);

        Assert.Equal(2, _project.Scenes.Count);
        Assert.NotEqual(existing.Id, sceneId);
        Assert.Equal(existing.Name, _project.FindScene(sceneId)?.Name);
        Assert.Equal(existing.Id, _project.StartSceneId);
    }
}