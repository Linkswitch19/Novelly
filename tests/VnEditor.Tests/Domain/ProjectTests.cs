using VnEditor.Domain;
using Xunit;
using System;
using System.Collections.Generic;
using VnEditor.Domain.Scenes;
namespace VnEditor.Tests.Domain;
/// <summary>
/// Verifica la creazione e la ricerca delle entità del progetto.
/// Controlla la rimozione delle scene, la coerenza della scena iniziale
/// e la conservazione dei contatori degli identificatori.
/// </summary>
public class ProjectTests
{
    private static Project CreaProgetto()
    {
        var progetto = new Project { Title = "Prova" };

        var anna = progetto.AddCharacter("Anna");
        anna.AddExpression("felice", "char_1 espr_1.png");

        progetto.AddBackground("Aula", "bg_1.jpg");
        progetto.AddMusic("Tema", "mus_1.ogg");

        return progetto;
    }

    [Fact]
    public void UnProgettoNuovoEVuoto()
    {
        var progetto = new Project { Title = "Vuoto" };

        Assert.Empty(progetto.Scenes);
        Assert.Empty(progetto.Characters);
        Assert.Null(progetto.StartSceneId);
        Assert.Equal(1, progetto.FormatVersion);
    }

    [Fact]
    public void AggiungereUnPersonaggioGliAssegnaUnId()
    {
        var progetto = new Project { Title = "Prova" };
        var anna = progetto.AddCharacter("Anna");

        Assert.Equal("char_1", anna.Id);
        Assert.Equal("Anna", anna.Name);
        Assert.Single(progetto.Characters);
    }

    [Fact]
    public void DuePersonaggiHannoIdDiversi()
    {
        var progetto = new Project { Title = "Prova" };

        Assert.NotEqual(progetto.AddCharacter("Anna").Id,
                        progetto.AddCharacter("Bruno").Id);
    }

    [Fact]
    public void LaPrimaScenaDiventaQuellaIniziale()
    {
        var progetto = new Project { Title = "Prova" };
        var prima = progetto.AddScene("Inizio");

        Assert.Equal(prima.Id, progetto.StartSceneId);
    }

    [Fact]
    public void LeSceneSuccessiveNonCambianoQuellaIniziale()
    {
        var progetto = new Project { Title = "Prova" };
        var prima = progetto.AddScene("Inizio");
        progetto.AddScene("Seconda");

        Assert.Equal(prima.Id, progetto.StartSceneId);
    }

    [Fact]
    public void TrovaUnPersonaggioEsistente()
    {
        Assert.Equal("Anna", CreaProgetto().FindCharacter("char_1")?.Name);
    }

    [Fact]
    public void RestituisceNullSeIlPersonaggioNonEsiste()
    {
        Assert.Null(CreaProgetto().FindCharacter("char_99"));
    }

    [Fact]
    public void TrovaUnoSfondoEUnaMusica()
    {
        var progetto = CreaProgetto();

        Assert.Equal("Aula", progetto.FindBackground("bg_1")?.Name);
        Assert.Equal("Tema", progetto.FindMusic("mus_1")?.Name);
    }

    [Fact]
    public void AddScene_WithoutStartScene_UsesNewSceneEvenWhenOthersExist()
    {
        Project project = new() { Title = "Story" };
        Scene existing = project.AddScene("Existing");
        project.StartSceneId = null;

        Scene added = project.AddScene("Added");

        Assert.Equal(added.Id, project.StartSceneId);
        Assert.NotEqual(existing.Id, added.Id);
        Assert.Equal(2, project.Scenes.Count);
    }

    [Fact]
    public void RemoveScene_StartScene_UsesFirstRemainingScene()
    {
        Project project = new() { Title = "Story" };
        Scene first = project.AddScene("First");
        Scene start = project.AddScene("Start");
        Scene last = project.AddScene("Last");
        project.StartSceneId = start.Id;

        bool removed = project.RemoveScene(start.Id);

        Assert.True(removed);
        Assert.Equal(first.Id, project.StartSceneId);

        Assert.Collection(
            project.Scenes,
            scene => Assert.Same(first, scene),
            scene => Assert.Same(last, scene));
    }

    [Fact]
    public void RemoveScene_NonStartScene_PreservesStartSceneAndOrder()
    {
        Project project = new() { Title = "Story" };
        Scene first = project.AddScene("First");
        Scene second = project.AddScene("Second");
        Scene third = project.AddScene("Third");

        bool removed = project.RemoveScene(second.Id);

        Assert.True(removed);
        Assert.Equal(first.Id, project.StartSceneId);

        Assert.Collection(
            project.Scenes,
            scene => Assert.Same(first, scene),
            scene => Assert.Same(third, scene));
    }

    [Fact]
    public void RemoveScene_LastScene_ClearsStartScene()
    {
        Project project = new() { Title = "Story" };
        Scene scene = project.AddScene("Only scene");

        bool removed = project.RemoveScene(scene.Id);

        Assert.True(removed);
        Assert.Empty(project.Scenes);
        Assert.Null(project.StartSceneId);
    }

    [Fact]
    public void RemoveScene_MissingScene_PreservesProject()
    {
        Project project = new() { Title = "Story" };
        Scene scene = project.AddScene("Existing");
        Dictionary<string, int> counters = project.IdCounters;

        bool removed = project.RemoveScene("scene_missing");

        Assert.False(removed);
        Assert.Same(scene, Assert.Single(project.Scenes));
        Assert.Equal(scene.Id, project.StartSceneId);
        Assert.Equal(counters, project.IdCounters);
    }

    [Fact]
    public void RemoveScene_PreservesCountersAndDoesNotReuseDeletedId()
    {
        Project project = new() { Title = "Story" };
        Scene original = project.AddScene("Original");
        Dictionary<string, int> counters = project.IdCounters;

        bool removed = project.RemoveScene(original.Id);

        Assert.True(removed);
        Assert.Equal(counters, project.IdCounters);

        Scene replacement = project.AddScene("Replacement");

        Assert.NotEqual(original.Id, replacement.Id);
        Assert.Equal(replacement.Id, project.StartSceneId);
        Assert.Same(replacement, Assert.Single(project.Scenes));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void RemoveScene_InvalidId_ThrowsWithoutChangingProject(string? sceneId)
    {
        Project project = new() { Title = "Story" };
        Scene scene = project.AddScene("Existing");
        Dictionary<string, int> counters = project.IdCounters;

        Assert.ThrowsAny<ArgumentException>(() => project.RemoveScene(sceneId!));

        Assert.Same(scene, Assert.Single(project.Scenes));
        Assert.Equal(scene.Id, project.StartSceneId);
        Assert.Equal(counters, project.IdCounters);
    }
}