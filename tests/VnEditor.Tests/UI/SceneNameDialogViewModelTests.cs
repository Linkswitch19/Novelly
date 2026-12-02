using System.Collections.Generic;
using VnEditor.UI.ViewModels;
using Xunit;

namespace VnEditor.Tests.UI;

/// <summary>
/// Verifica nome iniziale, validazione e disponibilità della conferma.
/// Controlla notifiche, restituzione del nome normalizzato
/// e annullamento del dialogo senza confermare dati.
/// </summary>
public sealed class SceneNameDialogViewModelTests
{
    private readonly SceneNameDialogViewModel _viewModel = new("New scene", "Create");

    [Theory]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("Opening", true)]
    [InlineData("  Opening  ", true)]
    public void InitialName_DeterminesConfirmationAvailability(string initialName, bool canConfirm)
    {
        SceneNameDialogViewModel viewModel = new("Rename scene", "Rename", initialName);

        Assert.Equal(initialName, viewModel.SceneName);
        Assert.Equal(canConfirm, viewModel.ConfirmCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\r\n")]
    public void InvalidName_DisablesConfirmationAndPreventsClosing(string? name)
    {
        _viewModel.SceneName = name!;

        int closeRequests = 0;
        _viewModel.CloseRequested += _ => closeRequests++;

        Assert.False(_viewModel.ConfirmCommand.CanExecute(null));
        Assert.NotEmpty(_viewModel.ValidationMessage);

        _viewModel.ConfirmCommand.Execute(null);

        Assert.Equal(0, closeRequests);
    }

    [Fact]
    public void NameChanges_UpdateValidationAndCommandAvailability()
    {
        List<string?> changedProperties = [];
        int commandNotifications = 0;

        _viewModel.PropertyChanged += (_, eventArgs) =>
            changedProperties.Add(eventArgs.PropertyName);

        _viewModel.ConfirmCommand.CanExecuteChanged += (_, _) =>
            commandNotifications++;

        Assert.False(_viewModel.ConfirmCommand.CanExecute(null));

        _viewModel.SceneName = "Opening";

        Assert.True(_viewModel.ConfirmCommand.CanExecute(null));
        Assert.Empty(_viewModel.ValidationMessage);
        Assert.Contains(nameof(SceneNameDialogViewModel.SceneName), changedProperties);
        Assert.Contains(nameof(SceneNameDialogViewModel.ValidationMessage), changedProperties);
        Assert.True(commandNotifications > 0);

        int previousNotifications = commandNotifications;
        changedProperties.Clear();

        _viewModel.SceneName = "   ";

        Assert.False(_viewModel.ConfirmCommand.CanExecute(null));
        Assert.NotEmpty(_viewModel.ValidationMessage);
        Assert.Contains(nameof(SceneNameDialogViewModel.ValidationMessage), changedProperties);
        Assert.True(commandNotifications > previousNotifications);
    }

    [Theory]
    [InlineData("  Opening  ", "Opening")]
    [InlineData("  First  meeting  ", "First  meeting")]
    [InlineData("  Café 🌅  ", "Café 🌅")]
    public void Confirm_ReturnsTrimmedName(string input, string expectedName)
    {
        _viewModel.SceneName = input;

        string? result = null;
        int closeRequests = 0;

        _viewModel.CloseRequested += name =>
        {
            result = name;
            closeRequests++;
        };

        Assert.True(_viewModel.ConfirmCommand.CanExecute(null));

        _viewModel.ConfirmCommand.Execute(null);

        Assert.Equal(1, closeRequests);
        Assert.Equal(expectedName, result);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  Opening  ")]
    public void Cancel_ReturnsNullForValidOrInvalidInput(string input)
    {
        _viewModel.SceneName = input;

        string? result = null;
        int closeRequests = 0;

        _viewModel.CloseRequested += name =>
        {
            result = name;
            closeRequests++;
        };

        Assert.True(_viewModel.CancelCommand.CanExecute(null));

        _viewModel.CancelCommand.Execute(null);

        Assert.Equal(1, closeRequests);
        Assert.Null(result);
        Assert.Equal(input, _viewModel.SceneName);
    }
}