using NUnit.Framework;
using UnityEngine;

public class AudioSystemTests
{
    [SetUp]
    public void SetUp()
    {
        PlayerPrefs.DeleteKey(AudioSettingsStore.KeyMaster);
        PlayerPrefs.DeleteKey(AudioSettingsStore.KeyMusic);
        PlayerPrefs.DeleteKey(AudioSettingsStore.KeyUi);
        PlayerPrefs.DeleteKey(AudioSettingsStore.KeyAmbience);
        PlayerPrefs.DeleteKey(AudioSettingsStore.KeyCombat);
        PlayerPrefs.DeleteKey(AudioSettingsStore.KeyFootsteps);
        PlayerPrefs.DeleteKey(AudioSettingsStore.KeyMuted);
    }

    [TearDown]
    public void TearDown()
    {
        AudioSettingsStore.ResetToDefaults();
        PlayerPrefs.DeleteKey(AudioSettingsStore.KeyMaster);
        PlayerPrefs.DeleteKey(AudioSettingsStore.KeyMusic);
        PlayerPrefs.DeleteKey(AudioSettingsStore.KeyUi);
        PlayerPrefs.DeleteKey(AudioSettingsStore.KeyAmbience);
        PlayerPrefs.DeleteKey(AudioSettingsStore.KeyCombat);
        PlayerPrefs.DeleteKey(AudioSettingsStore.KeyFootsteps);
        PlayerPrefs.DeleteKey(AudioSettingsStore.KeyMuted);
    }

    [Test]
    public void SetClampsAndPersistsWithoutSaveCall()
    {
        AudioSettingsStore.Load();

        AudioSettingsStore.Set(AudioChannel.Music, 1.7f);
        Assert.AreEqual(1f, AudioSettingsStore.Get(AudioChannel.Music), 0.0001f);

        AudioSettingsStore.Set(AudioChannel.Music, -3f);
        Assert.AreEqual(0f, AudioSettingsStore.Get(AudioChannel.Music), 0.0001f);

        AudioSettingsStore.Set(AudioChannel.Music, 0.42f);
        Assert.AreEqual(0.42f, PlayerPrefs.GetFloat(AudioSettingsStore.KeyMusic), 0.0001f);
    }

    [Test]
    public void MutedSilencesListenerAndRestoresMaster()
    {
        AudioSettingsStore.Load();
        AudioSettingsStore.Set(AudioChannel.Master, 0.7f);

        AudioSettingsStore.Muted = true;
        Assert.AreEqual(0f, AudioSettingsStore.ListenerVolume, 0.0001f);

        AudioSettingsStore.Muted = false;
        Assert.AreEqual(0.7f, AudioSettingsStore.ListenerVolume, 0.0001f);
    }

    [Test]
    public void ChangedFiresForChannelAndMute()
    {
        AudioSettingsStore.Load();

        int changes = 0;
        System.Action handler = () => changes++;
        AudioSettingsStore.Changed += handler;
        try
        {
            AudioSettingsStore.Set(AudioChannel.Ui, 0.3f);
            AudioSettingsStore.Muted = true;
            AudioSettingsStore.Muted = true;
        }
        finally
        {
            AudioSettingsStore.Changed -= handler;
        }

        // овторная установка того же mute не должна дёргать подписчиков.
        Assert.AreEqual(2, changes);
    }

    [Test]
    public void ResetToDefaultsRestoresEveryChannel()
    {
        AudioSettingsStore.Load();
        AudioSettingsStore.Set(AudioChannel.Master, 0.1f);
        AudioSettingsStore.Set(AudioChannel.Music, 0.1f);
        AudioSettingsStore.Set(AudioChannel.Combat, 0.1f);
        AudioSettingsStore.Muted = true;

        AudioSettingsStore.ResetToDefaults();

        Assert.AreEqual(0.8f, AudioSettingsStore.Get(AudioChannel.Master), 0.0001f);
        Assert.AreEqual(0.6f, AudioSettingsStore.Get(AudioChannel.Music), 0.0001f);
        Assert.AreEqual(0.8f, AudioSettingsStore.Get(AudioChannel.Combat), 0.0001f);
        Assert.AreEqual(0.5f, AudioSettingsStore.Get(AudioChannel.Ambience), 0.0001f);
        Assert.AreEqual(0.7f, AudioSettingsStore.Get(AudioChannel.Footsteps), 0.0001f);
        Assert.IsFalse(AudioSettingsStore.Muted);
    }

    [Test]
    public void SoundDefinitionPicksOnlyNonNullClip()
    {
        var definition = new SoundDefinition
        {
            id = "test",
            clips = new AudioClip[] { null, null }
        };

        Assert.IsNull(definition.PickClip());
        Assert.IsFalse(definition.HasClips);
    }

    [Test]
    public void SoundDefinitionPitchRangeIsOrderIndependent()
    {
        var definition = new SoundDefinition
        {
            pitchRange = new Vector2(1.2f, 0.8f)
        };

        for (int i = 0; i < 20; i++)
        {
            float pitch = definition.PickPitch();
            Assert.GreaterOrEqual(pitch, 0.8f);
            Assert.LessOrEqual(pitch, 1.2f);
        }
    }

    [Test]
    public void SoundLibraryReportsMissingIdWithoutThrowing()
    {
        var library = ScriptableObject.CreateInstance<SoundLibrary>();
        try
        {
            Assert.IsFalse(library.Exists("nope"));
            Assert.IsNull(library.Get("nope"));
            Assert.IsFalse(library.TryGet(null, out _));
        }
        finally
        {
            Object.DestroyImmediate(library);
        }
    }

    [Test]
    public void ProceduralAmbienceIsCachedAndLoopable()
    {
        AudioClip wind = ProceduralAmbience.Wind;
        Assert.IsNotNull(wind);
        Assert.AreSame(wind, ProceduralAmbience.Wind);
        Assert.AreEqual(44100, wind.frequency);
        Assert.AreEqual(1, wind.channels);

        AudioClip drone = ProceduralAmbience.DungeonDrone;
        Assert.IsNotNull(drone);
        Assert.AreNotSame(wind, drone);
    }

    [Test]
    public void AbilityAudioMapsDaoTypeToCastSound()
    {
        Assert.AreEqual("combat.cast.fire", AbilityAudio.ResolveCastId(DaoType.Fire));
        Assert.AreEqual("combat.cast.thunder", AbilityAudio.ResolveCastId(DaoType.Thunder));
        Assert.AreEqual("combat.cast.generic", AbilityAudio.ResolveCastId(DaoType.Sword));
        Assert.AreEqual("combat.cast.generic", AbilityAudio.ResolveCastId((DaoType?)null));
    }
}
