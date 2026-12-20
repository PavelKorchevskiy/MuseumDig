using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Музыка и звуковые эффекты (автозагрузка).
///
/// Музыка: два плейлиста по три трека — музей и раскопки. Треки идут по
/// очереди по кругу; при смене сцены плейлист меняется с плавным переходом,
/// а место в каждом плейлисте запоминается — вернувшись в музей, музыка
/// продолжится с того трека и того момента, где её прервали.
///
/// Эффекты: Play("coins") и т. п. — ключи в таблице Sounds ниже. Для
/// частых звуков (лопата, кирка, монеты) ограничено число одновременных и
/// минимальный интервал, чтобы толпа рабочих не сливалась в шум.
///
/// Кнопки: звук нажатия вешается на все кнопки игры сам (через NodeAdded).
/// Другой звук кнопке задаётся метаданными: button.SetMeta("sfx", "toggle"),
/// без звука — "none".
///
/// Громкость музыки и эффектов — отдельные шины Music и SFX; значения
/// хранятся в user://settings.cfg.
/// </summary>
public partial class AudioManager : Node
{
    public static AudioManager Instance { get; private set; }

    private const string MusicDir = "res://assets/audio/music/";
    private const string SfxDir = "res://assets/audio/sfx/";
    private const string SettingsPath = "user://settings.cfg";

    public const string MusicBus = "Music";
    public const string SfxBus = "SFX";

    private const float MusicFadeTime = 1.5f;
    private const float SilentDb = -40f;

    private static readonly Dictionary<string, string[]> Playlists = new()
    {
        ["museum"] = new[] { "museum_1_ducks_in_a_pond.ogg", "museum_2_wildflowers_by_the_river.ogg", "museum_3_main.ogg" },
        ["dig"] = new[] { "dig_1_sunlight_through_leaves.ogg", "dig_2_forgotten_biomes.ogg", "dig_3_main.ogg" },
    };

    /// <summary>Описание эффекта: файлы (выбирается случайный), громкость, разброс высоты, ограничения.</summary>
    private class Sound
    {
        public string[] Files;
        public float VolumeDb;
        public float PitchJitter = 0.04f;
        public float MinInterval = 0.03f; // не чаще, с
        public int MaxVoices = 4;         // одновременно звучащих
        public bool ReplacesClick;        // заглушает щелчок кнопки, которой вызван
    }

    private static readonly Dictionary<string, Sound> Sounds = new()
    {
        ["click"] = new Sound { Files = new[] { "ui_click.wav" }, VolumeDb = -2f, PitchJitter = 0.03f },
        ["toggle"] = new Sound { Files = new[] { "ui_toggle.wav" }, VolumeDb = -6f },
        ["confirm"] = new Sound { Files = new[] { "ui_confirm.wav" }, VolumeDb = -4f, PitchJitter = 0f, ReplacesClick = true },
        ["buy"] = new Sound { Files = new[] { "buy.wav" }, VolumeDb = 2f, PitchJitter = 0f, MaxVoices = 1, ReplacesClick = true },
        ["coins"] = new Sound { Files = new[] { "coins_1.wav", "coins_2.wav", "coins_3.wav" }, VolumeDb = -3f, MinInterval = 0.15f, MaxVoices = 2, ReplacesClick = true },
        ["place"] = new Sound { Files = new[] { "place_1.wav", "place_2.wav" }, VolumeDb = -4f, ReplacesClick = true },
        ["skill"] = new Sound { Files = new[] { "skill.wav" }, VolumeDb = 4f, PitchJitter = 0f, MaxVoices = 1, ReplacesClick = true },
        // Подбор находки: звук длится ~1.7 с, поэтому два голоса — иначе быстрый второй подбор был бы беззвучным
        ["rare_find"] = new Sound { Files = new[] { "rare_find.wav" }, VolumeDb = -6f, PitchJitter = 0f, MaxVoices = 2, MinInterval = 0.2f, ReplacesClick = true },
        ["shovel"] = new Sound { Files = new[] { "shovel.wav" }, VolumeDb = -9f, PitchJitter = 0.08f, MinInterval = 0.08f, MaxVoices = 3 },
        ["pickaxe"] = new Sound { Files = new[] { "pickaxe_1.wav", "pickaxe_2.wav" }, VolumeDb = -9f, PitchJitter = 0.08f, MinInterval = 0.08f, MaxVoices = 3 },
        ["bulldozer"] = new Sound { Files = new[] { "bulldozer.wav" }, VolumeDb = -8f, PitchJitter = 0f, MaxVoices = 2 },
        ["dig_complete"] = new Sound { Files = new[] { "dig_complete.wav" }, VolumeDb = 0f, PitchJitter = 0f, MaxVoices = 1, ReplacesClick = true },
    };

    private readonly Dictionary<string, AudioStream> _streams = new();
    private readonly Dictionary<string, double> _lastPlayed = new();
    private readonly List<(AudioStreamPlayer Player, string Key)> _voices = new();
    private const int VoicePool = 16;
    private readonly Random _rng = new();
    private double _lastReplaceClick = -1;

    private AudioStreamPlayer _musicA;
    private AudioStreamPlayer _musicB;
    private AudioStreamPlayer _musicCurrent;
    private string _playlist = "";
    private readonly Dictionary<string, int> _trackIndex = new();
    private readonly Dictionary<string, float> _trackPosition = new();
    private Tween _musicTween;
    private Tween _duckTween;

    public float MusicVolume { get; private set; } = 0.7f;
    public float SfxVolume { get; private set; } = 0.8f;

    public override void _Ready()
    {
        Instance = this;
        ProcessMode = ProcessModeEnum.Always;

        EnsureBus(MusicBus);
        EnsureBus(SfxBus);
        LoadSettings();

        _musicA = new AudioStreamPlayer { Bus = MusicBus };
        _musicB = new AudioStreamPlayer { Bus = MusicBus };
        AddChild(_musicA);
        AddChild(_musicB);
        _musicA.Finished += () => OnMusicFinished(_musicA);
        _musicB.Finished += () => OnMusicFinished(_musicB);

        for (int i = 0; i < VoicePool; i++)
        {
            var p = new AudioStreamPlayer { Bus = SfxBus };
            AddChild(p);
            _voices.Add((p, ""));
        }

        // Звук нажатия на все кнопки, уже существующие и будущие
        GetTree().NodeAdded += OnNodeAdded;
        HookButtons(GetTree().Root);
    }

    // ===== ШИНЫ И НАСТРОЙКИ =====

    private static void EnsureBus(string name)
    {
        if (AudioServer.GetBusIndex(name) >= 0) return;
        AudioServer.AddBus();
        int idx = AudioServer.BusCount - 1;
        AudioServer.SetBusName(idx, name);
        AudioServer.SetBusSend(idx, "Master");
    }

    private static void ApplyBusVolume(string bus, float linear)
    {
        int idx = AudioServer.GetBusIndex(bus);
        if (idx < 0) return;
        AudioServer.SetBusMute(idx, linear <= 0.001f);
        AudioServer.SetBusVolumeDb(idx, Mathf.LinearToDb(Mathf.Max(linear, 0.001f)));
    }

    /// <param name="save">false — только применить (пока тянут ползунок), сохранить в конце.</param>
    public void SetMusicVolume(float linear, bool save = true)
    {
        MusicVolume = Mathf.Clamp(linear, 0f, 1f);
        _duckTween?.Kill();
        ApplyBusVolume(MusicBus, MusicVolume);
        if (save) SaveSettings();
    }

    public void SetSfxVolume(float linear, bool save = true)
    {
        SfxVolume = Mathf.Clamp(linear, 0f, 1f);
        ApplyBusVolume(SfxBus, SfxVolume);
        if (save) SaveSettings();
    }

    private void LoadSettings()
    {
        var cfg = new ConfigFile();
        if (cfg.Load(SettingsPath) == Error.Ok)
        {
            MusicVolume = Mathf.Clamp(cfg.GetValue("audio", "music", MusicVolume).AsSingle(), 0f, 1f);
            SfxVolume = Mathf.Clamp(cfg.GetValue("audio", "sfx", SfxVolume).AsSingle(), 0f, 1f);
        }
        ApplyBusVolume(MusicBus, MusicVolume);
        ApplyBusVolume(SfxBus, SfxVolume);
    }

    private void SaveSettings()
    {
        var cfg = new ConfigFile();
        cfg.Load(SettingsPath); // сохраняем остальные секции, если есть
        cfg.SetValue("audio", "music", (double)MusicVolume);
        cfg.SetValue("audio", "sfx", (double)SfxVolume);
        cfg.Save(SettingsPath);
    }

    // ===== МУЗЫКА =====

    /// <summary>Включить плейлист ("museum" / "dig"). Тот же — ничего не делает.</summary>
    public void PlayPlaylist(string name)
    {
        if (name == _playlist && _musicCurrent != null && _musicCurrent.Playing) return;
        if (!Playlists.ContainsKey(name)) return;

        // Запоминаем, где остановился уходящий плейлист
        if (!string.IsNullOrEmpty(_playlist) && _musicCurrent != null && _musicCurrent.Playing)
            _trackPosition[_playlist] = _musicCurrent.GetPlaybackPosition();

        _playlist = name;
        int index = _trackIndex.TryGetValue(name, out int i) ? i : 0;
        float position = _trackPosition.TryGetValue(name, out float pos) ? pos : 0f;
        CrossfadeTo(LoadMusic(Playlists[name][index]), position);
    }

    private void OnMusicFinished(AudioStreamPlayer player)
    {
        if (player != _musicCurrent || string.IsNullOrEmpty(_playlist)) return;
        var list = Playlists[_playlist];
        int next = ((_trackIndex.TryGetValue(_playlist, out int i) ? i : 0) + 1) % list.Length;
        _trackIndex[_playlist] = next;
        _trackPosition[_playlist] = 0f;
        CrossfadeTo(LoadMusic(list[next]), 0f);
    }

    private void CrossfadeTo(AudioStream stream, float fromPosition)
    {
        if (stream == null) return;
        var from = _musicCurrent;
        var to = from == _musicA ? _musicB : _musicA;

        _musicTween?.Kill();
        to.Stream = stream;
        to.VolumeDb = SilentDb;
        to.Play(fromPosition);
        _musicCurrent = to;

        _musicTween = CreateTween().SetParallel();
        _musicTween.TweenProperty(to, "volume_db", 0f, MusicFadeTime);
        if (from != null && from.Playing)
        {
            _musicTween.TweenProperty(from, "volume_db", SilentDb, MusicFadeTime);
            _musicTween.Chain().TweenCallback(Callable.From(() => { if (from != _musicCurrent) from.Stop(); }));
        }
    }

    private AudioStream LoadMusic(string file)
    {
        string path = MusicDir + file;
        if (!ResourceLoader.Exists(path)) { GD.PrintErr($"[Audio] нет файла {path}"); return null; }
        var stream = GD.Load<AudioStream>(path);
        // Трек играет один раз — дальше следующий в плейлисте
        if (stream is AudioStreamOggVorbis ogg) ogg.Loop = false;
        if (stream is AudioStreamWav wav) wav.LoopMode = AudioStreamWav.LoopModeEnum.Disabled;
        return stream;
    }

    /// <summary>Приглушить музыку на время (например, пока играет мелодия завершения раскопок).</summary>
    public void DuckMusic(float seconds, float duckDb = -14f)
    {
        int idx = AudioServer.GetBusIndex(MusicBus);
        if (idx < 0) return;
        _duckTween?.Kill();
        _duckTween = CreateTween();
        float baseDb = Mathf.LinearToDb(Mathf.Max(MusicVolume, 0.001f));
        _duckTween.TweenMethod(Callable.From<float>(db => AudioServer.SetBusVolumeDb(idx, db)), baseDb, baseDb + duckDb, 0.3f);
        _duckTween.TweenInterval(seconds);
        _duckTween.TweenMethod(Callable.From<float>(db => AudioServer.SetBusVolumeDb(idx, db)), baseDb + duckDb, baseDb, 1.2f);
    }

    // ===== ЭФФЕКТЫ =====

    /// <summary>Сыграть эффект по ключу. volumeDb — добавка к громкости из таблицы.</summary>
    public AudioStreamPlayer Play(string key, float volumeDb = 0f)
    {
        if (!Sounds.TryGetValue(key, out var sound)) return null;

        double now = Time.GetTicksMsec() / 1000.0;

        // Нажатие кнопки, вызвавшее «покупку»/«монеты» и т. п., звучит только
        // этим звуком, без щелчка. Обработчик кнопки может сработать раньше
        // или позже щелчка, поэтому проверяем в обе стороны.
        if (key == "click" && now - _lastReplaceClick < 0.1) return null;
        if (sound.ReplacesClick)
        {
            _lastReplaceClick = now;
            for (int i = 0; i < _voices.Count; i++)
                if (_voices[i].Key == "click" && _voices[i].Player.Playing
                    && _voices[i].Player.GetPlaybackPosition() < 0.1f)
                    _voices[i].Player.Stop();
        }
        if (_lastPlayed.TryGetValue(key, out double last) && now - last < sound.MinInterval) return null;

        int playing = 0;
        foreach (var v in _voices) if (v.Key == key && v.Player.Playing) playing++;
        if (playing >= sound.MaxVoices) return null;

        var stream = LoadSfx(sound.Files[_rng.Next(sound.Files.Length)]);
        if (stream == null) return null;

        int slot = FreeVoice();
        var player = _voices[slot].Player;
        _voices[slot] = (player, key);

        player.Stream = stream;
        // Чем больше уже звучит таких же, тем тише следующий
        player.VolumeDb = sound.VolumeDb + volumeDb - playing * 3f;
        player.PitchScale = 1f + (float)(_rng.NextDouble() * 2 - 1) * sound.PitchJitter;
        player.Play();
        _lastPlayed[key] = now;
        return player;
    }

    /// <summary>
    /// Эффект в точке мира (лопата, кирка, бульдозер): за краем экрана не
    /// играет, у края — тише.
    /// </summary>
    public void PlayAt(string key, CanvasItem source, float volumeDb = 0f)
    {
        if (source == null || !source.IsInsideTree() || !source.IsVisibleInTree()) return;
        Vector2 screen = source.GetGlobalTransformWithCanvas().Origin;
        Rect2 rect = source.GetViewport().GetVisibleRect();
        if (!rect.Grow(64f).HasPoint(screen)) return;

        // Ослабление к краю экрана: до ~-6 дБ
        Vector2 center = rect.GetCenter();
        float d = Mathf.Clamp(((screen - center) / (rect.Size / 2f)).Length(), 0f, 1.4f);
        Play(key, volumeDb - d * 4.5f);
    }

    /// <summary>Сыграть эффект ограниченное время с затуханием (бульдозер проезжает плитку).</summary>
    public void PlayFor(string key, CanvasItem source, float seconds, float fadeOut = 0.4f)
    {
        var player = source != null ? PlayAtReturn(key, source) : Play(key);
        if (player == null) return;
        var stream = player.Stream;
        var tween = CreateTween();
        tween.TweenInterval(Mathf.Max(0f, seconds - fadeOut));
        tween.TweenProperty(player, "volume_db", SilentDb, fadeOut);
        // Голос мог уже уйти другому звуку — тогда его не трогаем
        tween.TweenCallback(Callable.From(() => { if (player.Stream == stream) player.Stop(); }));
    }

    private AudioStreamPlayer PlayAtReturn(string key, CanvasItem source)
    {
        if (!source.IsInsideTree()) return null;
        Vector2 screen = source.GetGlobalTransformWithCanvas().Origin;
        if (!source.GetViewport().GetVisibleRect().Grow(64f).HasPoint(screen)) return null;
        return Play(key);
    }

    private int FreeVoice()
    {
        for (int i = 0; i < _voices.Count; i++)
            if (!_voices[i].Player.Playing) return i;
        // Все заняты — забираем первый (самый старый по порядку)
        return 0;
    }

    private AudioStream LoadSfx(string file)
    {
        if (_streams.TryGetValue(file, out var s)) return s;
        string path = SfxDir + file;
        if (!ResourceLoader.Exists(path)) { GD.PrintErr($"[Audio] нет файла {path}"); return null; }
        s = GD.Load<AudioStream>(path);
        if (s is AudioStreamWav wav) wav.LoopMode = AudioStreamWav.LoopModeEnum.Disabled;
        _streams[file] = s;
        return s;
    }

    // ===== КНОПКИ =====

    private void OnNodeAdded(Node node)
    {
        if (node is BaseButton button) HookButton(button);
    }

    private void HookButtons(Node root)
    {
        if (root is BaseButton b) HookButton(b);
        foreach (var child in root.GetChildren()) HookButtons(child);
    }

    private void HookButton(BaseButton button)
    {
        if (button.HasMeta("sfx_hooked")) return;
        button.SetMeta("sfx_hooked", true);
        button.Pressed += () =>
        {
            string key = button.HasMeta("sfx") ? button.GetMeta("sfx").AsString() : "click";
            if (key != "none") Play(key);
        };
    }
}
