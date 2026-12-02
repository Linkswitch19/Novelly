
using System.Xml.Linq;
using VnEditor.Domain.Assets;
using VnEditor.Domain.Characters;
using VnEditor.Domain.Scenes;
using VnEditor.Domain.Variables;

namespace VnEditor.Domain;
/// <summary>
/// Radice del modello: tutto ciò che l'utente ha creato.
/// È l'unica fonte di verità; lo script Ren'Py si rigenera sempre da qui.
/// </summary>
public sealed class Project
{

    private IdGenerator _ids = new();

    public const int CurrentFormatVersion = 1;
    /// <summary>Versione del formato del file salvato.</summary>
    public int FormatVersion { get; init; } = CurrentFormatVersion;

    /// <summary>
    /// Contatori degli ID da conservare insieme al progetto.
    /// La copia impedisce di modificare direttamente lo stato del generatore.
    /// </summary>
    public Dictionary<string,int> IdCounters
    {
        get => new Dictionary<string,int>(this._ids.Counters);
        init => this._ids.Restore(value);

    }


    /// <summary>Titolo del gioco.</summary>
    public required string Title { get; set; }

    /// <summary>Id della scena da cui parte il gioco.</summary>
    public string? StartSceneId { get; set; }

    //Assets
    public List<Character> Characters { get; } = [];
    public List<Background> Backgrounds { get; } = [];
    public List<MusicTrack> Music { get; } = [];
    public List<Scene> Scenes { get; } = [];
    public List<Variable> Variables { get; } = [];

    public Character AddCharacter(string name)
    {
        Character character = new(){Id = this._ids.Next<Character>(), Name = name};
        Characters.Add(character);
        return character;
    }
    public Background AddBackground (string name, string filename)
    {
        Background Background = new() 
        { 
            Id= this._ids.Next<Background>(),Name   = name,FileName = filename
        };
        Backgrounds.Add(Background);
        return Background;
    }
    public MusicTrack AddMusic(string name, string fileName)
    {
        var track = new MusicTrack
        {
            Id = _ids.Next<MusicTrack>(),
            Name = name,
            FileName = fileName
        };
        Music.Add(track);
        return track;
    }

    /// <summary>
    /// Crea una scena. La prima diventa automaticamente quella iniziale,
    /// così un progetto nuovo è subito avviabile.
    /// </summary>
    public Scene AddScene(string name)
    {
        var scene = new Scene { Id = _ids.Next<Scene>(), Name = name };
        Scenes.Add(scene);
        StartSceneId ??= scene.Id;
        return scene;
    }

    public bool RemoveScene(string sceneId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sceneId);

        int sceneIndex = Scenes.FindIndex(scene => scene.Id == sceneId);

        if (sceneIndex < 0)
            return false;

        Scenes.RemoveAt(sceneIndex);

        if (Scenes.Count == 0 || StartSceneId == sceneId)
        {
            StartSceneId = Scenes.FirstOrDefault()?.Id;
        }

        return true;
    }

    public NumberVariable AddNumberVariable(string name, decimal initialValue)
    {
        NumberVariable variable = new()
        {
            Id = this._ids.Next<NumberVariable>(),
            Name = name,
            InitialValue = initialValue
        };
        Variables.Add(variable);
        return variable;
    }

    public BooleanVariable AddBooleanVariable(string name, bool initialValue)
    {
        BooleanVariable variable = new()
        {
            Id = this._ids.Next<BooleanVariable>(),
            Name = name,
            InitialValue = initialValue
        };
        Variables.Add(variable);
        return variable;
    }

    public TextVariable AddTextVariable(string name, string initialValue)
    {
        TextVariable variable = new()
        {
            Id = this._ids.Next<TextVariable>(),
            Name = name,
            InitialValue = initialValue
        };

        Variables.Add(variable);
        return variable;
    }

    public bool MoveScene(string sceneId, int destinationIndex)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sceneId);

        int sourceIndex = Scenes.FindIndex(scene => scene.Id == sceneId);

        if (sourceIndex < 0)
            return false;

        ArgumentOutOfRangeException.ThrowIfNegative(destinationIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(destinationIndex, Scenes.Count);

        if (sourceIndex == destinationIndex)
            return false;

        Scene scene = Scenes[sourceIndex];
        Scenes.RemoveAt(sourceIndex);
        Scenes.Insert(destinationIndex, scene);

        return true;
    }

    public bool SetStartScene(string sceneId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sceneId);

        if (StartSceneId == sceneId || FindScene(sceneId) is null)
            return false;

        StartSceneId = sceneId;

        return true;
    }




    public Character? FindCharacter(string id) =>
        Characters.FirstOrDefault(c => c.Id == id);

    public Background? FindBackground(string id) =>
        Backgrounds.FirstOrDefault(b => b.Id == id);

    public MusicTrack? FindMusic(string id) =>
        Music.FirstOrDefault(m => m.Id == id);

    public Scene? FindScene(string id) =>
        Scenes.FirstOrDefault(s => s.Id == id);

    public Variable? FindVariable(string id) =>
        Variables.FirstOrDefault(v=> v.Id == id);

}
