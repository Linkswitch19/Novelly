using VnEditor.AppService.Scenes;
using VnEditor.UI.ViewModels;
using Xunit;

namespace VnEditor.Tests.UI;

/// <summary>
/// Verifica la presentazione della conferma di eliminazione:
/// disponibilità dei comandi, riferimenti entranti e conseguenze
/// sulla scena iniziale, insieme alla decisione restituita dall'utente.
/// </summary>
public sealed class SceneDeletionDialogViewModelTests
{
    private const string TargetId = "scene_1";
    private const string TargetName = "Target";

    [Fact]
    public void NoReferences_EnablesDeletionAndReturnsConfirmation()
    {
        SceneDeletionDialogViewModel viewModel = new(CreateDeletion());

        bool confirmed = false;
        int closeRequests = 0;

        viewModel.CloseRequested += result =>
        {
            confirmed = result;
            closeRequests++;
        };

        Assert.Equal(TargetId, viewModel.SceneId);
        Assert.Equal(TargetName, viewModel.SceneName);
        Assert.False(viewModel.HasBlockingReferences);
        Assert.Empty(viewModel.ReferenceDescriptions);
        Assert.True(viewModel.DeleteCommand.CanExecute(null));

        viewModel.DeleteCommand.Execute(null);

        Assert.True(confirmed);
        Assert.Equal(1, closeRequests);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExternalReferences_DisableDeletionAndPreventClosing(bool includeSelfReference)
    {
        IncomingSceneReference external = CreateReference(
            "scene_2", "Source", "External exit");

        IncomingSceneReference[] references = includeSelfReference
            ? [CreateReference(TargetId, TargetName, "Self exit"), external]
            : [external];

        SceneDeletionDialogViewModel viewModel = new(CreateDeletion(references));

        int closeRequests = 0;
        viewModel.CloseRequested += _ => closeRequests++;

        Assert.True(viewModel.HasBlockingReferences);
        Assert.False(viewModel.DeleteCommand.CanExecute(null));

        viewModel.DeleteCommand.Execute(null);

        Assert.Equal(0, closeRequests);
    }

    [Fact]
    public void SelfReferences_AllowDeletionAndExplainRemoval()
    {
        IncomingSceneReference reference = CreateReference(
            TargetId, TargetName, "Self exit");

        SceneDeletionDialogViewModel viewModel = new(CreateDeletion(reference));

        Assert.False(viewModel.HasBlockingReferences);
        Assert.True(viewModel.DeleteCommand.CanExecute(null));

        string description = Assert.Single(viewModel.ReferenceDescriptions);

        Assert.Contains("Self exit", description);
        Assert.Contains("removed with this scene", description);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Cancel_AlwaysReturnsFalse(bool hasExternalReference)
    {
        IncomingSceneReference[] references = hasExternalReference
            ? [CreateReference("scene_2", "Source", "External exit")]
            : [];

        SceneDeletionDialogViewModel viewModel = new(CreateDeletion(references));

        bool confirmed = true;
        int closeRequests = 0;

        viewModel.CloseRequested += result =>
        {
            confirmed = result;
            closeRequests++;
        };

        Assert.True(viewModel.CancelCommand.CanExecute(null));

        viewModel.CancelCommand.Execute(null);

        Assert.False(confirmed);
        Assert.Equal(1, closeRequests);
    }

    [Fact]
    public void NonStartScene_HasNoStartSceneMessage()
    {
        SceneDeletionDialogViewModel viewModel = new(CreateDeletion());

        Assert.False(viewModel.HasStartSceneMessage);
        Assert.Empty(viewModel.StartSceneMessage);
    }

    [Fact]
    public void StartSceneWithReplacement_ShowsCandidate()
    {
        SceneDeletionInfo deletion = CreateDeletion() with
        {
            IsStartScene = true,
            ReplacementStartSceneId = "scene_2",
            ReplacementStartSceneName = "Next scene"
        };

        SceneDeletionDialogViewModel viewModel = new(deletion);

        Assert.True(viewModel.HasStartSceneMessage);
        Assert.Contains("Next scene", viewModel.StartSceneMessage);
        Assert.Contains("scene_2", viewModel.StartSceneMessage);
        Assert.True(viewModel.DeleteCommand.CanExecute(null));
    }

    [Fact]
    public void LastScene_ExplainsThatStoryWillHaveNoScenes()
    {
        SceneDeletionInfo deletion = CreateDeletion() with
        {
            IsStartScene = true
        };

        SceneDeletionDialogViewModel viewModel = new(deletion);

        Assert.True(viewModel.HasStartSceneMessage);
        Assert.Contains("no scenes", viewModel.StartSceneMessage);
        Assert.True(viewModel.DeleteCommand.CanExecute(null));
    }

    [Fact]
    public void ReferenceDescription_ContainsSourceContext()
    {
        IncomingSceneReference reference = CreateReference(
            "scene_2", "Source scene", "Incoming exit", 3);

        SceneDeletionDialogViewModel viewModel = new(CreateDeletion(reference));

        string description = Assert.Single(viewModel.ReferenceDescriptions);

        Assert.Contains("Source scene", description);
        Assert.Contains("scene_2", description);
        Assert.Contains("event 3", description);
        Assert.Contains("Incoming exit", description);
    }

    [Fact]
    public void MultipleExits_ArePreservedInOrder()
    {
        IncomingSceneReference first = CreateReference(
            "scene_2", "Source", "First exit");

        IncomingSceneReference second = CreateReference(
            "scene_2", "Source", "Second exit");

        SceneDeletionDialogViewModel viewModel = new(CreateDeletion(first, second));

        Assert.Collection(
            viewModel.ReferenceDescriptions,
            description => Assert.Contains("First exit", description),
            description => Assert.Contains("Second exit", description));
    }

    private static SceneDeletionInfo CreateDeletion(params IncomingSceneReference[] references)
    {
        return new SceneDeletionInfo
        {
            ExpectedRevision = 1,
            SceneId = TargetId,
            SceneName = TargetName,
            IsStartScene = false,
            IncomingReferences = references
        };
    }

    private static IncomingSceneReference CreateReference(string sourceSceneId, string sourceSceneName, string description, int position = 1)
    {
        return new IncomingSceneReference
        {
            SourceSceneId = sourceSceneId,
            SourceSceneName = sourceSceneName,
            SourceBlockId = $"block_{sourceSceneId}_{position}",
            SourceBlockPosition = position,
            TargetSceneId = TargetId,
            Description = description
        };
    }
}