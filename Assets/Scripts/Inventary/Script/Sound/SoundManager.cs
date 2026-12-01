using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class SoundItem
{
    public string name;
    public AudioClip clip;
}

// Facade over AudioService. The legacy scene API is kept, the logic lives in Runtime.
public class SoundManager : MonoBehaviour
{
    public static SoundManager Instance { get; private set; }

    [SerializeField] private List<SoundItem> soundList = new List<SoundItem>();

    private AudioSource audioSource;
    private Dictionary<string, AudioClip> soundDictionary = new Dictionary<string, AudioClip>();

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
            return;
        }

        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
        }

        InitializeSoundDictionary();
    }

    private void InitializeSoundDictionary()
    {
        soundDictionary.Clear();
        foreach (SoundItem sound in soundList)
        {
            if (sound != null && !string.IsNullOrEmpty(sound.name) && sound.clip != null)
            {
                if (!soundDictionary.ContainsKey(sound.name))
                {
                    soundDictionary.Add(sound.name, sound.clip);
                }
                else
                {
                    Debug.LogWarning($"Duplicate sound name found: {sound.name}");
                }
            }
        }
    }

    public void PlaySound(string name)
    {
        AudioService.EnsureExists().Play(name);
    }

    public void PlaySound(string name, float volume)
    {
        AudioService.EnsureExists().Play(name, volume);
    }

    public void StopSound()
    {
        AudioService.EnsureExists().StopAll();
    }

    public bool SoundExists(string name)
    {
        return AudioService.EnsureExists().Exists(name);
    }

    // The clip registry moved to SoundLibrary; these stay only for compatibility.
    [System.Obsolete("Use AudioService and SoundLibrary; this registry is unused.")]
    public void AddSound(string name, AudioClip clip)
    {
    }

    [System.Obsolete("Use AudioService and SoundLibrary; this registry is unused.")]
    public void RemoveSound(string name)
    {
    }

    // Rebuild the inspector dictionary in the editor.
    private void OnValidate()
    {
        InitializeSoundDictionary();
    }
}