using System;
using System.IO;
using VnEditor.AppService.History;
using VnEditor.AppService.Interaction;
using VnEditor.AppService.Persistence;
using VnEditor.AppService.Projects;
using VnEditor.AppService.Projects.Actions;
using VnEditor.AppService.Scenes;
using VnEditor.AppService.Sessions;
using VnEditor.Infrastructure.History;
using VnEditor.Infrastructure.Persistence;
using VnEditor.Infrastructure.Projects;
using VnEditor.Infrastructure.Serialization;
using VnEditor.UI.Dialogs;
using VnEditor.UI.Projects;
using VnEditor.UI.Scenes;
using VnEditor.UI.Selection;
using VnEditor.UI.ViewModels;
using VnEditor.UI.Views;

namespace VnEditor.UI;

/// <summary>
/// Compone la finestra principale, il menu File e la gestione delle scene.
/// Condivide sessione, history e selezione tra i componenti
/// e ne gestisce il rilascio alla chiusura della finestra.
/// </summary>
public static class CompositionRoot
{
    /// <summary>
    /// Crea la finestra principale e collega i suoi componenti.
    /// Alla chiusura rilascia ViewModel, history e sessione.
    /// </summary>
    /// <returns>La finestra principale pronta per essere mostrata.</returns>
    public static MainWindow CreateMainWindow()
    {
        MainWindow window = new();
        ProjectSession session = new();
        SessionProjectHistory history = new(session);

        WorkspaceSelection selection = new();
        selection.SelectSection(ProjectSection.Scenes);

        AvaloniaProjectDialogs dialogs = new(window);

        IProjectPersistence persistence =
            new FileProjectPersistence(new ProjectJsonSerializer());

        string templatePath = Path.Combine(AppContext.BaseDirectory, "resources", "renpy_template");

        ProjectCreationService creationService = new(templatePath);
        ProjectSaveAsService saveAsService = new(templatePath, persistence);

        IProjectWorkspace workspace =
            new FileProjectWorkspace(creationService, saveAsService);

        FileMenuViewModel fileMenu =
            CreateFileMenuViewModel(session, dialogs, persistence, workspace);

        ProjectPanelViewModel projectPanel = new(selection);
        SceneListViewModel sceneList = new(session, history, selection);

        SceneInteractionCoordinator interactions =
            CreateSceneInteractionCoordinator(session, history, dialogs);

        ScenesPanelViewModel scenesPanel = new(sceneList, interactions);

        MainViewModel viewModel = new(selection, projectPanel, session, fileMenu, scenesPanel);
        window.DataContext = viewModel;

        window.Closed += (_, _) =>
        {
            scenesPanel.Dispose();
            viewModel.Dispose();
            sceneList.Dispose();
            fileMenu.Dispose();
            history.Dispose();
            session.Dispose();
        };

        return window;
    }

    private static SceneInteractionCoordinator CreateSceneInteractionCoordinator(ProjectSession session, IProjectHistory history, ISceneDialogs dialogs)
    {
        SceneManagementService management = new(session, history);
        SceneDeletionQuery deletionQuery = new(session, history);

        ICreateSceneInteraction creation =
            new CreateSceneInteraction(session, management, dialogs);

        IRenameSceneInteraction rename =
            new RenameSceneInteraction(session, history, management, dialogs);

        IDeleteSceneInteraction deletion =
            new DeleteSceneInteraction(session, deletionQuery, management, dialogs);

        ISceneEditResultPresenter results = new SceneEditErrorPresenter(dialogs);

        SceneOrderingInteraction ordering = new(session, management);

        return new SceneInteractionCoordinator(creation, rename, deletion, results, ordering);
    }

    /// <summary>
    /// Costruisce il ViewModel del menu File, creando le azioni Nuovo, Apri,
    /// Salva, Salva con nome e Chiudi. Ogni azione è avvolta in un
    /// ErrorHandlingProjectFileAction che presenta gli errori previsti.
    /// Le azioni condividono sessione e protezione delle modifiche non salvate.
    /// </summary>
    /// <param name="session">Sessione del progetto condivisa da tutte le azioni.</param>
    /// <param name="dialogs">Dialoghi di conferma, selezione ed errore.</param>
    /// <param name="persistence">Servizio per leggere e salvare i progetti.</param>
    /// <param name="workspace">Servizio per creare e copiare le cartelle di progetto.</param>
    /// <returns>Il ViewModel del menu File configurato.</returns>
    private static FileMenuViewModel CreateFileMenuViewModel(ProjectSession session, IProjectDialogs dialogs, IProjectPersistence persistence, IProjectWorkspace workspace)
    {
        IProjectHistoryFactory historyFactory = new PassThroughProjectHistoryFactory();
        ProjectFileErrorPresenter errors = new(dialogs);

        IProjectFileAction saveAction = new ErrorHandlingProjectFileAction(
            new SaveProjectAction(session, persistence),
            errors,
            "Unable to save project",
            "The project could not be saved. Check the folder and try again.");

        UnsavedChangesGuard unsavedChanges = new(session, dialogs, saveAction);

        IProjectFileAction newAction = new ErrorHandlingProjectFileAction(
            new NewProjectAction(session, dialogs, workspace, historyFactory, unsavedChanges),
            errors,
            "Unable to create project",
            "The project could not be created. Check the project name and selected location, then try again.");

        IProjectFileAction openAction = new ErrorHandlingProjectFileAction(
            new OpenProjectAction(session, dialogs, persistence, historyFactory, unsavedChanges),
            errors,
            "Unable to open project",
            "The project could not be opened. Check the selected folder and try again.");

        IProjectFileAction saveAsAction = new ErrorHandlingProjectFileAction(
            new SaveProjectAsAction(session, dialogs, workspace),
            errors,
            "Unable to save project",
            "The project could not be saved. Choose a new or empty destination folder and try again.");

        IProjectFileAction closeAction = new ErrorHandlingProjectFileAction(
            new ConfirmProjectCloseAction(unsavedChanges),
            errors,
            "Unable to close project",
            "The project could not be closed. Please try again.");

        return new FileMenuViewModel(
            session, newAction, openAction, saveAction, saveAsAction, closeAction);
    }
}