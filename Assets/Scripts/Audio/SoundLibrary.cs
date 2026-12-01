using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Список всех звуков проекта. Ассет лежит в Resources, чтобы сервис мог
/// подняться в любой сцене без ссылок на объекты сцены.
/// Создаётся и пересобирается через Tools/Audio/Build Sound Library.
/// </summary>
[CreateAssetMenu(menuName = "Dark Crossroad/Sound Library", fileName = "SoundLibrary")]
public class SoundLibrary : ScriptableObject
{
    public const string ResourcesPath = "Audio/SoundLibrary";

    [SerializeField] private List<SoundDefinition> sounds = new List<SoundDefinition>();

    private Dictionary<string, SoundDefinition> lookup;

    public IReadOnlyList<SoundDefinition> Sounds => sounds;

    public bool TryGet(string id, out SoundDefinition definition)
    {
        EnsureLookup();

        if (string.IsNullOrEmpty(id))
        {
            definition = null;
            return false;
        }

        return lookup.TryGetValue(id, out definition) && definition != null;
    }

    public SoundDefinition Get(string id)
    {
        return TryGet(id, out SoundDefinition definition) ? definition : null;
    }

    public bool Exists(string id)
    {
        return TryGet(id, out _);
    }

    public void SetSounds(List<SoundDefinition> definitions)
    {
        sounds = definitions ?? new List<SoundDefinition>();
        lookup = null;
    }

    public void InvalidateCache()
    {
        lookup = null;
    }

    private void EnsureLookup()
    {
        if (lookup != null) return;

        lookup = new Dictionary<string, SoundDefinition>(System.StringComparer.Ordinal);
        for (int i = 0; i < sounds.Count; i++)
        {
            SoundDefinition sound = sounds[i];
            if (sound == null || string.IsNullOrWhiteSpace(sound.id)) continue;
            lookup[sound.id] = sound;
        }
    }

    private void OnEnable()
    {
        lookup = null;
    }
}