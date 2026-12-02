namespace VnEditor.UI.Scenes;

/// <summary>
/// Identifica la scena trascinata e la revisione del progetto
/// da verificare al momento del rilascio.
/// </summary>
public sealed record SceneDragRequest(string SceneId, long ExpectedRevision);