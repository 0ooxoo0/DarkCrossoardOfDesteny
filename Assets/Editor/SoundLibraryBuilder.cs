using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Собирает Assets/Resources/Audio/SoundLibrary.asset из карты клипов ниже.
/// Запуск: Tools/Audio/Build Sound Library. Повторный запуск перезаписывает ассет,
/// поэтому карту клипов можно править в одном месте — здесь.
/// </summary>
public static class SoundLibraryBuilder
{
    private const string LibraryFolder = "Assets/Resources/Audio";
    private const string LibraryPath = LibraryFolder + "/SoundLibrary.asset";

    private const string Ipbr = "Assets/Sound/InfinityPBR/Sound Library";
    private const string Brk = "Assets/Ideals/Menu/MenuSaves/Brackeys/2D Mega Pack/Sounds";
    private const string Fan = "Assets/Unity Technologies/Fantacode Studios/Melee Combat System/Sfx";
    private const string IdealsSounds = "Assets/Ideals/Sounds";
    private const string InventorySounds = "Assets/Scripts/Inventary/Sound";
    private const string Music = "Assets/Sound/Free JRPG Music Pack";

    private sealed class Entry
    {
        public string Id;
        public string[] Paths;
        public AudioChannel Channel;
        public float Volume = 1f;
        public float MinPitch = 0.97f;
        public float MaxPitch = 1.03f;
        public float Cooldown = 0.02f;
        public bool Loop;
        public bool Spatial;
        public float MinDistance = 1f;
        public float MaxDistance = 25f;
    }

    [MenuItem("Tools/Audio/Build Sound Library")]
    public static void Build()
    {
        List<SoundDefinition> definitions = new List<SoundDefinition>();
        int missing = 0;

        foreach (Entry entry in BuildEntries())
        {
            AudioClip[] clips = ResolveClips(entry, ref missing);
            if (clips.Length == 0)
            {
                Debug.LogWarning("[SoundLibrary] нет клипов для id=" + entry.Id + " (" + string.Join(", ", entry.Paths) + ")");
                continue;
            }

            definitions.Add(new SoundDefinition
            {
                id = entry.Id,
                clips = clips,
                channel = entry.Channel,
                volume = entry.Volume,
                pitchRange = new Vector2(entry.MinPitch, entry.MaxPitch),
                cooldown = entry.Cooldown,
                loop = entry.Loop,
                spatial = entry.Spatial,
                minDistance = entry.MinDistance,
                maxDistance = entry.MaxDistance
            });
        }

        EnsureFolder(LibraryFolder);

        SoundLibrary library = AssetDatabase.LoadAssetAtPath<SoundLibrary>(LibraryPath);
        if (library == null)
        {
            library = ScriptableObject.CreateInstance<SoundLibrary>();
            AssetDatabase.CreateAsset(library, LibraryPath);
        }

        library.SetSounds(definitions);
        EditorUtility.SetDirty(library);

        ConfigureImporters();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("[SoundLibrary] собрано " + definitions.Count + " звуков, пропущено " + missing + ".");
    }

    /// <summary>Импорт: музыка стримится, короткие SFX распаковываются, длинные лупы — в памяти сжатыми.</summary>
    private static void ConfigureImporters()
    {
        // Свои папки: их импорт можно менять. Сторонние паки (InfinityPBR, Fantacode,
        // Brackeys) не трогаем вообще; музыка JRPG — единственное исключение,
        // потому что 5- треки должны стримиться, а не грузиться в память целиком.
        string[] ownRoots =
        {
            InventorySounds,
            IdealsSounds,
            Music
        };

        string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets" });
        int changed = 0;

        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (string.IsNullOrEmpty(path)) continue;
            if (!ownRoots.Any(root => path.StartsWith(root, StringComparison.Ordinal))) continue;

            // Сторонние паки InfinityPBR/Fantacode лежат внутри Assets/Sound и Assets/Unity Technologies:
            // импорт трогаем только у своих папок и у музыкального пака.
            bool isMusic = path.StartsWith(Music, StringComparison.Ordinal);
            bool isThirdParty = path.StartsWith(Ipbr, StringComparison.Ordinal) ||
                                path.StartsWith(Brk, StringComparison.Ordinal) ||
                                path.Contains("/Fantacode Studios/");
            if (isThirdParty && !isMusic) continue;

            AudioImporter importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null) continue;

            bool longClip = isMusic || new FileInfo(path).Length > 2_000_000;
            AudioImporterSampleSettings settings = importer.defaultSampleSettings;

            if (isMusic)
            {
                settings.loadType = AudioClipLoadType.Streaming;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = 0.7f;
                importer.forceToMono = false;
                settings.preloadAudioData = false;
            }
            else if (longClip)
            {
                settings.loadType = AudioClipLoadType.CompressedInMemory;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = 0.6f;
                settings.preloadAudioData = false;
            }
            else
            {
                settings.loadType = AudioClipLoadType.DecompressOnLoad;
                settings.compressionFormat = AudioCompressionFormat.ADPCM;
                importer.forceToMono = true;
                settings.preloadAudioData = true;
            }

            importer.defaultSampleSettings = settings;
            importer.SaveAndReimport();
            changed++;
        }

        if (changed > 0) Debug.Log("[SoundLibrary] обновлён импорт " + changed + " клипов.");
    }

    private static AudioClip[] ResolveClips(Entry entry, ref int missing)
    {
        var clips = new List<AudioClip>();

        foreach (string path in entry.Paths)
        {
            if (AssetDatabase.IsValidFolder(path))
            {
                string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { path });
                var files = guids
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .OrderBy(p => p, StringComparer.Ordinal)
                    .ToList();

                foreach (string file in files)
                {
                    if (!entry.Loop && Path.GetFileNameWithoutExtension(file).IndexOf("Loop", StringComparison.OrdinalIgnoreCase) >= 0)
                        continue;

                    AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(file);
                    if (clip != null) clips.Add(clip);
                }
            }
            else
            {
                AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip != null) clips.Add(clip);
                else missing++;
            }
        }

        return clips.ToArray();
    }

    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;

        string parent = Path.GetDirectoryName(folder)?.Replace('\\', '/');
        string name = Path.GetFileName(folder);
        if (!string.IsNullOrEmpty(parent)) EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, name);
    }

    private static IEnumerable<Entry> BuildEntries()
    {
        // UI
        yield return E("ui.hover", AudioChannel.Ui, 0.6f, path: Brk + "/ButtonHover.wav");
        yield return E("ui.click", AudioChannel.Ui, 0.8f, path: Brk + "/ButtonPress.wav");
        yield return E("ui.back", AudioChannel.Ui, 0.7f, minPitch: 0.8f, maxPitch: 0.8f, path: Brk + "/Click.wav");
        yield return E("ui.cancel", AudioChannel.Ui, 0.7f, minPitch: 0.8f, maxPitch: 0.8f, path: Brk + "/Click.wav");
        yield return E("ui.open", AudioChannel.Ui, 0.8f, path: InventorySounds + "/OpenWindow.mp3");
        yield return E("ui.close", AudioChannel.Ui, 0.7f, minPitch: 0.9f, maxPitch: 0.9f, path: InventorySounds + "/OpenWindow.mp3");
        yield return E("ui.confirm", AudioChannel.Ui, 0.8f, path: Brk + "/Bonus.wav");
        yield return E("ui.reward", AudioChannel.Ui, 0.8f, path: Brk + "/Bonus.wav");
        yield return E("ui.error", AudioChannel.Ui, 0.8f, path: Ipbr + "/Magic (Stereo)/Generic/Spell Fail");
        yield return E("ui.tab", AudioChannel.Ui, 0.7f, path: IdealsSounds + "/Buttons/CURSOL_SELECT.wav.mp3");
        yield return E("ui.slider", AudioChannel.Ui, 0.4f, cooldown: 0.08f, path: IdealsSounds + "/Buttons/c3490_move6.wav.mp3");
        yield return E("ui.toggle", AudioChannel.Ui, 0.7f, path: Brk + "/ButtonPress.wav");
        yield return E("ui.countdown", AudioChannel.Ui, 0.8f, path: Brk + "/RespawnCountdown.wav");
        yield return E("ui.item.add", AudioChannel.Ui, 0.6f, minPitch: 1.1f, maxPitch: 1.1f, cooldown: 0.1f, path: Brk + "/Bonus.wav");
        yield return E("ui.equip", AudioChannel.Ui, 0.8f, minPitch: 0.9f, maxPitch: 0.9f, path: Brk + "/ButtonPress.wav");
        yield return E("ui.denied", AudioChannel.Ui, 0.7f, minPitch: 0.7f, maxPitch: 0.7f, path: Brk + "/Click.wav");
        yield return E("ui.respawn", AudioChannel.Ui, 0.9f, path: Brk + "/RespawnCountdown.wav");

        // Бой
        yield return E("combat.swing.light", AudioChannel.Combat, 0.7f, path: Fan + "/sword swoosh.wav");
        yield return E("combat.swing.heavy", AudioChannel.Combat, 0.8f, minPitch: 0.85f, maxPitch: 0.85f, path: Fan + "/sword swoosh.wav");
        yield return E("combat.hit.flesh", AudioChannel.Combat, 0.8f, path: Fan + "/sword-hit-flesh.wav");
        yield return E("combat.hit.wood", AudioChannel.Combat, 0.8f, path: Ipbr + "/Battle 1/Sword/Sword_On_Wood/Impact");
        yield return E("combat.hit.stone", AudioChannel.Combat, 0.8f, path: Ipbr + "/Battle 1/Sword/Sword_On_Metal/Impact");
        yield return E("combat.block", AudioChannel.Combat, 0.9f, path: Fan + "/hit blocked.wav");
        yield return E("combat.clash", AudioChannel.Combat, 0.9f, path: Fan + "/sword clash.wav");
        yield return E("combat.death.humanoid", AudioChannel.Combat, 0.8f, path: Fan + "/scream.wav");
        yield return E("combat.death.animal", AudioChannel.Combat, 0.8f, path: Brk + "/GruntVoice01.wav");
        yield return E("combat.death.player", AudioChannel.Combat, 0.9f, path: Brk + "/DeathVoice.wav");
        yield return E("combat.hurt.player", AudioChannel.Combat, 0.9f, cooldown: 0.15f, path: IdealsSounds + "/Girl/TakeDamage");
        yield return E("combat.telegraph", AudioChannel.Combat, 0.7f, cooldown: 0.1f, path: Fan + "/hand swoosh delayed.wav");
        yield return E("combat.cast.fire", AudioChannel.Combat, 0.8f, path: Ipbr + "/Magic (Stereo)/Fire/Warmup Short");
        yield return E("combat.cast.thunder", AudioChannel.Combat, 0.8f, path: Ipbr + "/Magic (Stereo)/Electric/Warmup Short");
        yield return E("combat.cast.generic", AudioChannel.Combat, 0.8f, path: Ipbr + "/Magic (Stereo)/Generic/Buff");
        yield return E("combat.impact.fire", AudioChannel.Combat, 0.8f, path: Ipbr + "/Magic (Stereo)/Fire/Hit");
        yield return E("combat.impact.thunder", AudioChannel.Combat, 0.8f, path: Ipbr + "/Magic (Stereo)/Electric/Hit");
        yield return E("combat.impact.generic", AudioChannel.Combat, 0.8f, path: Ipbr + "/Magic (Stereo)/Generic/Whoosh");
        yield return E("combat.explosion.fire", AudioChannel.Combat, 0.9f, path: Ipbr + "/Magic (Stereo)/Fire/Explosion");
        yield return E("combat.explosion.thunder", AudioChannel.Combat, 0.9f, path: Ipbr + "/Magic (Stereo)/Electric/Explosion");
        yield return E("combat.spell.fail", AudioChannel.Combat, 0.7f, cooldown: 0.25f, path: Ipbr + "/Magic (Stereo)/Generic/Spell Fail");
        yield return E("combat.spell.fizzle", AudioChannel.Combat, 0.7f, path: Ipbr + "/Magic (Stereo)/Generic/Spell Fizzle");
        yield return E("combat.arrow.shot", AudioChannel.Combat, 0.7f, path: Ipbr + "/Battle 1/Bow & Arrow/Arrow Shot");
        yield return E("combat.arrow.hit", AudioChannel.Combat, 0.7f, path: Ipbr + "/Battle 1/Bow & Arrow/Arrow_On_Flesh/Flesh");
        yield return E("combat.miss", AudioChannel.Combat, 0.6f, path: Ipbr + "/Battle 1/Miss");

        // Движение
        yield return E("movement.jump", AudioChannel.Footsteps, 0.6f, minPitch: 1.15f, maxPitch: 1.15f, path: Fan + "/hand swoosh.wav");
        yield return E("movement.land", AudioChannel.Footsteps, 0.5f, minPitch: 1.2f, maxPitch: 1.2f, path: Fan + "/Slam.wav");
        yield return E("movement.dodge", AudioChannel.Footsteps, 0.6f, minPitch: 1.25f, maxPitch: 1.25f, path: Fan + "/sword swoosh.wav");
        yield return E("footstep.sand", AudioChannel.Footsteps, 0.5f, minPitch: 1.4f, maxPitch: 1.4f, cooldown: 0.1f, path: Ipbr + "/Battle 1/Fist/Fist On Flesh/Impact");
        yield return E("footstep.stone", AudioChannel.Footsteps, 0.45f, minPitch: 1.5f, maxPitch: 1.5f, cooldown: 0.1f, path: Ipbr + "/Battle 1/Club/Club On Wood/Impact");
        yield return E("footstep.generic", AudioChannel.Footsteps, 0.4f, minPitch: 1.2f, maxPitch: 1.2f, cooldown: 0.1f, path: Ipbr + "/Battle 1/Fist/Fist On Flesh/Fist");

        // Мир
        yield return E("world.harvest.wood", AudioChannel.Combat, 0.8f, path: Ipbr + "/Battle 1/Sword/Sword_On_Wood/Impact");
        yield return E("world.harvest.stone", AudioChannel.Combat, 0.8f, path: Ipbr + "/Battle 1/Sword/Sword_On_Metal/Impact");
        yield return E("world.harvest.flesh", AudioChannel.Combat, 0.8f, path: Ipbr + "/Battle 1/Sword/Sword_On_Flesh/Impact");
        yield return E("world.tree.fall", AudioChannel.Combat, 0.8f, minPitch: 0.7f, maxPitch: 0.7f, spatial: true, path: Brk + "/Explosion.wav");
        yield return E("world.stone.break", AudioChannel.Combat, 0.8f, spatial: true, path: Ipbr + "/Battle 1/Breaks/Metal Armour");
        yield return E("world.crate.break", AudioChannel.Combat, 0.8f, spatial: true, path: Ipbr + "/Battle 1/Breaks/Wood Weapon");
        yield return E("world.loot.pickup", AudioChannel.Ui, 0.7f, cooldown: 0.1f, path: Brk + "/Bonus.wav");
        yield return E("world.chest.empty", AudioChannel.Ui, 0.6f, minPitch: 0.8f, maxPitch: 0.8f, path: InventorySounds + "/OpenWindow.mp3");
        yield return E("world.chest.open", AudioChannel.Ui, 0.7f, path: InventorySounds + "/OpenWindow.mp3");
        yield return E("world.fire.loop", AudioChannel.Ambience, 0.3f, loop: true, spatial: true, path: Ipbr + "/Magic (Mono)/Fire/Loop/Fire_Loop_Medium_M.wav");
        yield return E("world.water.splash", AudioChannel.Ambience, 0.5f, spatial: true, path: Ipbr + "/Magic (Mono)/Water/Explosion");
        yield return E("amb.fire", AudioChannel.Ambience, 0.25f, loop: true, spatial: true, path: Ipbr + "/Magic (Mono)/Fire/Loop/Fire_Loop_Medium_M.wav");
        yield return E("amb.water", AudioChannel.Ambience, 0.3f, loop: true, spatial: true, path: Ipbr + "/Magic (Mono)/Water/Warmup Long/Water_Warmup_Long_1_M.wav");

        // Культивация
        yield return E("cultivation.cast.fire", AudioChannel.Combat, 0.8f, path: Ipbr + "/Magic (Stereo)/Fire/Warmup Short");
        yield return E("cultivation.cast.thunder", AudioChannel.Combat, 0.8f, path: Ipbr + "/Magic (Stereo)/Electric/Warmup Short");
        yield return E("cultivation.cast.generic", AudioChannel.Combat, 0.8f, path: Ipbr + "/Magic (Stereo)/Generic/Buff");
        yield return E("cultivation.qi.gain", AudioChannel.Ui, 0.6f, path: IdealsSounds + "/Girl/spark.WAV.mp3");
        yield return E("cultivation.qi.empty", AudioChannel.Combat, 0.7f, path: Ipbr + "/Magic (Stereo)/Generic/Spell Fizzle");
        yield return E("cultivation.meditate.start", AudioChannel.Ambience, 0.6f, path: Ipbr + "/Magic (Stereo)/Generic/Humming & Pulsing/Generic_Pulsing_1_S.wav");
        yield return E("cultivation.meditate.loop", AudioChannel.Ambience, 0.4f, loop: true, path: Ipbr + "/Magic (Stereo)/Generic/Humming & Pulsing/Humming_Loop_1_S.wav");
        yield return E("cultivation.breakthrough.start", AudioChannel.Combat, 0.9f, path: Ipbr + "/Magic (Stereo)/HolyLight/Warmup Long");
        yield return E("cultivation.breakthrough.success", AudioChannel.Combat, 0.9f, path: Ipbr + "/Magic (Stereo)/HolyLight/Explosion");
        yield return E("cultivation.breakthrough.fail", AudioChannel.Combat, 0.8f, path: Ipbr + "/Magic (Stereo)/EvilDark/Hit");
        yield return E("cultivation.dao.unlock", AudioChannel.Ui, 0.9f, path: Ipbr + "/Magic (Stereo)/HolyLight/Warmup Short");
        yield return E("cultivation.technique.learn", AudioChannel.Ui, 0.8f, path: Brk + "/Bonus.wav");
        yield return E("cultivation.alchemy.start", AudioChannel.Ambience, 0.5f, path: Ipbr + "/Magic (Mono)/Fire/Loop/Fire_Loop_Small_M.wav");
        yield return E("cultivation.alchemy.success", AudioChannel.Ui, 0.8f, path: Ipbr + "/_Combined Clips (Magic)/Buffs/BuffCombo_0.wav");
        yield return E("cultivation.alchemy.fail", AudioChannel.Combat, 0.7f, path: Ipbr + "/Magic (Stereo)/Generic/Spell Fizzle");

        // Музыка
        yield return E("music.menu", AudioChannel.Music, 0.8f, loop: true, path: Music + "/Tracks/ogg/1. Immortal Dream.ogg");
        yield return E("music.exploration.1", AudioChannel.Music, 0.8f, loop: true, path: Music + "/Loops/ogg/3. Whispers Beyond (Loop).ogg");
        yield return E("music.exploration.2", AudioChannel.Music, 0.8f, loop: true, path: Music + "/Loops/ogg/7. Eternal Mists (Loop).ogg");
        yield return E("music.exploration.3", AudioChannel.Music, 0.8f, loop: true, path: Music + "/Loops/ogg/10. Moonlit Journey (Loop).ogg");
        yield return E("music.exploration.4", AudioChannel.Music, 0.8f, loop: true, path: Music + "/Loops/ogg/8. Azure Memories (Loop).ogg");
        yield return E("music.dungeon.1", AudioChannel.Music, 0.8f, loop: true, path: Music + "/Loops/ogg/4. Echoed Blades (Loop).ogg");
        yield return E("music.dungeon.2", AudioChannel.Music, 0.8f, loop: true, path: Music + "/Loops/ogg/12. Harmony Blades (Loop).ogg");
        yield return E("music.dungeon.3", AudioChannel.Music, 0.8f, loop: true, path: Music + "/Loops/ogg/9. Frostfire Tales (Loop).ogg");
        yield return E("music.combat", AudioChannel.Music, 0.8f, loop: true, path: Music + "/Loops/ogg/12. Harmony Blades (Loop).ogg");
        yield return E("music.breakthrough", AudioChannel.Music, 0.9f, path: Music + "/Tracks/ogg/6. Divine Echo.ogg");
        yield return E("music.death", AudioChannel.Music, 0.9f, path: Brk + "/GameOver.wav");
        yield return E("music.victory", AudioChannel.Music, 0.9f, path: Music + "/Tracks/ogg/11. Celestial Path.ogg");
    }

    private static Entry E(string id, AudioChannel channel, float volume,
        string path = null, float minPitch = 0.97f, float maxPitch = 1.03f,
        float cooldown = 0.02f, bool loop = false, bool spatial = false)
    {
        return new Entry
        {
            Id = id,
            Paths = string.IsNullOrEmpty(path) ? Array.Empty<string>() : new[] { path },
            Channel = channel,
            Volume = volume,
            MinPitch = minPitch,
            MaxPitch = maxPitch,
            Cooldown = cooldown,
            Loop = loop,
            Spatial = spatial
        };
    }
}
