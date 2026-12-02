using System.Text.Json;
using VnEditor.Domain;
using VnEditor.Domain.Assets;
using VnEditor.Domain.Characters;
using VnEditor.Domain.Scenes;
using VnEditor.Domain.Scenes.Blocks;
using VnEditor.Domain.Variables;
using VnEditor.Infrastructure.Serialization;
using Xunit;

namespace VnEditor.Tests.Infrastructure.Serialization;
/// <summary>
/// Verifica la serializzazione e il ripristino del progetto.
/// Controlla tipi supportati, identità e contatori,
/// anche dopo la rinomina o l'eliminazione delle scene.
/// </summary>
public sealed class ProjectJsonSerializerTests
{
    [Fact]
    public void EmptyProjectRoundTrips()
    {
        Project original = new() { Title = "Story" };
        ProjectJsonSerializer serializer = new();

        string json = serializer.Serialize(original);
        Project restored = serializer.Deserialize(json);

        using JsonDocument document = JsonDocument.Parse(json);

        Assert.Equal(
            Project.CurrentFormatVersion,
            document.RootElement.GetProperty("format_version").GetInt32());

        Assert.Equal(original.Title, restored.Title);
        Assert.Equal(original.FormatVersion, restored.FormatVersion);
        Assert.Null(restored.StartSceneId);
        Assert.Empty(restored.Scenes);
        Assert.Empty(restored.Variables);
    }

    [Theory]
    [InlineData("background")]
    [InlineData("dialogue")]
    [InlineData("music")]
    [InlineData("show_character")]
    public void EachBlockRoundTrips(string discriminator)
    {
        Project original = new() { Title = "Story" };

        Character character = original.AddCharacter("Anna");
        Expression expression = character.AddExpression("Happy", "happy.png");
        Background background = original.AddBackground("Room", "room.png");
        MusicTrack music = original.AddMusic("Theme", "theme.ogg");
        Scene scene = original.AddScene("Start");

        Block block = discriminator switch
        {
            "background" => new BackgroundBlock { BackgroundId = background.Id },
            "dialogue" => new DialogueBlock { CharacterId = character.Id, Text = "Hello" },
            "music" => new MusicBlock { MusicId = music.Id },
            "show_character" => new ShowCharacterBlock
            {
                CharacterId = character.Id,
                ExpressionId = expression.Id
            },
            _ => throw new ArgumentOutOfRangeException(nameof(discriminator))
        };

        scene.Blocks.Add(block);

        ProjectJsonSerializer serializer = new();
        string json = serializer.Serialize(original);
        Project restored = serializer.Deserialize(json);

        Block restoredBlock = Assert.Single(Assert.Single(restored.Scenes).Blocks);

        Assert.Equal(block.GetType(), restoredBlock.GetType());
        Assert.Equal(block.Id, restoredBlock.Id);
        Assert.Equivalent(block, restoredBlock, strict: true);

        using JsonDocument document = JsonDocument.Parse(json);

        string? savedDiscriminator = document.RootElement
            .GetProperty("scenes")[0]
            .GetProperty("blocks")[0]
            .GetProperty("type")
            .GetString();

        Assert.Equal(discriminator, savedDiscriminator);
    }

    [Theory]
    [InlineData("number")]
    [InlineData("boolean")]
    [InlineData("text")]
    public void EachVariableRoundTrips(string discriminator)
    {
        Project original = new() { Title = "Story" };

        Variable variable = discriminator switch
        {
            "number" => original.AddNumberVariable("Score", 12.5m),
            "boolean" => original.AddBooleanVariable("DoorOpen", true),
            "text" => original.AddTextVariable("HeroName", "Anna"),
            _ => throw new ArgumentOutOfRangeException(nameof(discriminator))
        };

        ProjectJsonSerializer serializer = new();
        string json = serializer.Serialize(original);
        Project restored = serializer.Deserialize(json);

        Variable restoredVariable = Assert.Single(restored.Variables);

        Assert.Equal(variable.GetType(), restoredVariable.GetType());
        Assert.Equal(variable.Id, restoredVariable.Id);
        Assert.Equal(variable.Name, restoredVariable.Name);
        Assert.Equivalent(variable, restoredVariable, strict: true);

        using JsonDocument document = JsonDocument.Parse(json);

        string? savedDiscriminator = document.RootElement
            .GetProperty("variables")[0]
            .GetProperty("type")
            .GetString();

        Assert.Equal(discriminator, savedDiscriminator);
    }

    [Fact]
    public void RoundTripDoesNotReuseDeletedIds()
    {
        Project original = new() { Title = "Story" };

        Character character = original.AddCharacter("Anna");
        Character deletedCharacter = original.AddCharacter("Deleted");
        original.Characters.Remove(deletedCharacter);

        character.AddExpression("Happy", "happy.png");
        Expression deletedExpression = character.AddExpression("Sad", "sad.png");
        character.Expressions.Remove(deletedExpression);

        original.AddNumberVariable("Score", 1m);
        BooleanVariable deletedVariable = original.AddBooleanVariable("Deleted", false);
        original.Variables.Remove(deletedVariable);

        ProjectJsonSerializer serializer = new();
        Project restored = serializer.Deserialize(serializer.Serialize(original));
        Character restoredCharacter = Assert.Single(restored.Characters);

        Assert.Equal("char_3", restored.AddCharacter("New").Id);
        Assert.Equal("espr_3", restoredCharacter.AddExpression("New", "new.png").Id);
        Assert.Equal("var_3", restored.AddTextVariable("New", "text").Id);
    }

    [Fact]
    public void RenamedSceneRoundTripsWithStableIdAndBlocks()
    {
        Project original = new() { Title = "Story" };

        Character character = original.AddCharacter("Anna");
        Scene opening = original.AddScene("Original");
        Scene ending = original.AddScene("Ending");

        DialogueBlock dialogue = new()
        {
            CharacterId = character.Id,
            Text = "Hello."
        };

        opening.Blocks.Add(dialogue);

        string originalSceneId = opening.Id;
        opening.Name = "Opening 🌅";

        ProjectJsonSerializer serializer = new();
        Project restored = serializer.Deserialize(serializer.Serialize(original));

        Assert.Equal(2, restored.Scenes.Count);

        Scene restoredOpening = restored.Scenes[0];
        Scene restoredEnding = restored.Scenes[1];

        Assert.Equal(originalSceneId, restoredOpening.Id);
        Assert.Equal("Opening 🌅", restoredOpening.Name);
        Assert.Equal(ending.Id, restoredEnding.Id);
        Assert.Equal("Ending", restoredEnding.Name);
        Assert.Equal(originalSceneId, restored.StartSceneId);
        Assert.Equal(original.IdCounters, restored.IdCounters);

        DialogueBlock restoredDialogue =
            Assert.IsType<DialogueBlock>(Assert.Single(restoredOpening.Blocks));

        Assert.Equal(dialogue.Id, restoredDialogue.Id);
        Assert.Equal(character.Id, restoredDialogue.CharacterId);
        Assert.Equal("Hello.", restoredDialogue.Text);
        Assert.Empty(restoredEnding.Blocks);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DeletedSceneRoundTripsWithConsistentStartAndCounters(bool deleteStartScene)
    {
        Project original = new() { Title = "Story" };

        Scene first = original.AddScene("First");
        Scene second = original.AddScene("Second");

        Scene deleted = deleteStartScene ? first : second;
        Scene survivor = deleteStartScene ? second : first;

        Assert.True(original.RemoveScene(deleted.Id));

        ProjectJsonSerializer serializer = new();
        Project restored = serializer.Deserialize(serializer.Serialize(original));

        Scene restoredSurvivor = Assert.Single(restored.Scenes);

        Assert.Equal(survivor.Id, restoredSurvivor.Id);
        Assert.Equal(survivor.Name, restoredSurvivor.Name);
        Assert.Equal(survivor.Id, restored.StartSceneId);
        Assert.Null(restored.FindScene(deleted.Id));
        Assert.Equal(original.IdCounters, restored.IdCounters);

        Scene nextScene = restored.AddScene("Next");

        Assert.Equal("scene_3", nextScene.Id);
        Assert.NotEqual(deleted.Id, nextScene.Id);
        Assert.Equal(survivor.Id, restored.StartSceneId);
    }

    [Fact]
    public void DeletingAllScenesRoundTripsWithoutResettingIds()
    {
        Project original = new() { Title = "Story" };

        Scene first = original.AddScene("First");
        Scene second = original.AddScene("Second");

        Assert.True(original.RemoveScene(first.Id));
        Assert.True(original.RemoveScene(second.Id));

        ProjectJsonSerializer serializer = new();
        Project restored = serializer.Deserialize(serializer.Serialize(original));

        Assert.Empty(restored.Scenes);
        Assert.Null(restored.StartSceneId);
        Assert.Equal(original.IdCounters, restored.IdCounters);

        Scene nextScene = restored.AddScene("New opening");

        Assert.Equal("scene_3", nextScene.Id);
        Assert.Equal(nextScene.Id, restored.StartSceneId);
        Assert.Same(nextScene, Assert.Single(restored.Scenes));
    }

}