// Todo el sonido local: mordida, rugido, música, latido y gruñidos.
using AmongUs.Data;
using BepInEx;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace ZombieInfectionMod
{
    // Barras del juego multiplicadas por el volumen propio del mod (pestaña de ajustes)
    internal static class ModVolume
    {
        private static float Own => Mathf.Clamp01(Plugin.Volume.Value / 100f);
        public static float Sfx => DataManager.Settings.Audio.SfxVolume * Own;
        public static float Music => DataManager.Settings.Audio.MusicVolume * Own;
    }

    // Prioridad: mientras suena un aviso importante, los sonidos de fondo bajan a la mitad
    internal static class Priority
    {
        private const float Low = 0.5f, Down = 0.15f, Up = 0.8f;
        private static float start, until = -10f;

        public static void Duck(float seconds)
        {
            float now = Time.realtimeSinceStartup;
            if (now > until) start = now;
            until = Mathf.Max(until, now + seconds);
        }

        // Multiplicador para el fondo: 1 = normal
        public static float Background
        {
            get
            {
                float now = Time.realtimeSinceStartup;
                return now < until ? Mathf.Lerp(1f, Low, (now - start) / Down)
                    : Mathf.Lerp(Low, 1f, (now - until) / Up);
            }
        }
    }

    // Sonido de mordida, solo local: lo oye quien tenga el mod, con el volumen de la barra de efectos.
    internal static class Sounds
    {
        [DllImport("winmm.dll")]
        private static extern bool PlaySoundW(IntPtr sound, IntPtr module, uint flags);

        private const uint Async = 0x1, NoDefault = 0x2, FromMemory = 0x4;
        private static byte[] original;        // el WAV tal como viene en la DLL
        private static GCHandle playing;       // copia con el volumen aplicado, fija en memoria mientras suena
        private const float Loudness = 0.95f;                  // mordida: 1 = el archivo tal cual
        private const float RoarLoudness = 0.85f;
        private const float MinPitch = 0.88f, MaxPitch = 1.12f;
        private static readonly System.Random Rng = new();
        private static float lastPlayed = -1f;

        // Señal del anfitrión: texto de tamaño cero al final del nombre propio, con un número de mordida
        private const string Start = "<size=0>☣", End = "</size>";
        private static string heard;

        public static string Signal(int number) => Start + number + End;

        // Invitados: suena cada vez que llega un número nuevo (el anfitrión no necesita señal)
        public static void Tick()
        {
            var me = PlayerControl.LocalPlayer;
            if (ShipStatus.Instance == null || me == null || me.Data == null) { heard = null; return; }
            if (Session.IsHost) return;

            string name = me.Data.PlayerName ?? "";
            int at = name.IndexOf(Start, StringComparison.Ordinal);
            if (at < 0) return;
            string mark = name.Substring(at);
            if (mark == heard) return;
            heard = mark;
            Bite();
        }

        // ── Rugido del primer zombie: va por el hilo de audio para poder sonar junto a la mordida ──
        private const string RoarAlias = "zombieroar";
        private static volatile bool roarOpened;

        public static void PreloadRoar()
        {
            if (roarOpened) return;
            using var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("roar.mp3");
            if (source == null)
            {
                Plugin.Logger.LogError("Rugido: la DLL no trae roar.mp3. Revisa el .csproj y Zombie_Roar.mp3.");
                return;
            }
            using var memory = new MemoryStream();
            source.CopyTo(memory);
            byte[] data = memory.ToArray();
            // El archivo puede llamarse .mp3 y ser en realidad un WAV: la copia lleva la extensión de su contenido
            bool wave = data.Length > 12 && data[0] == 'R' && data[1] == 'I' && data[2] == 'F' && data[3] == 'F';
            string path = Path.Combine(BepInEx.Paths.CachePath, wave ? "zombie_roar.wav" : "zombie_roar.mp3");
            int skip = TagLength(data);
            using (var target = File.Create(path))
                target.Write(data, skip, data.Length - skip);
            // Solo se da por cargado si Windows logra abrirlo
            AudioThread.Send($"open \"{path}\" type mpegvideo alias {RoarAlias}", () => roarOpened = true);
        }

        // Tamaño de la etiqueta ID3 inicial (datos, no sonido): se omite en la copia que reproduce Windows
        private static int TagLength(byte[] data)
        {
            if (data.Length < 10 || data[0] != 'I' || data[1] != 'D' || data[2] != '3') return 0;
            int size = (data[6] << 21) | (data[7] << 14) | (data[8] << 7) | data[9];
            return Math.Min(data.Length, size + 10);
        }

        public static void Roar()
        {
            int volume = (int)(Mathf.Clamp01(ModVolume.Sfx) * RoarLoudness * 1000);
            if (volume == 0 || !roarOpened)
            {
                Plugin.Logger.LogWarning($"Rugido omitido: volumen {volume}, cargado {roarOpened}.");
                return;
            }
            AudioThread.Send($"setaudio {RoarAlias} volume to {volume}");
            Priority.Duck(4f);
            AudioThread.Send($"play {RoarAlias} from 0");
        }

        public static void StopRoar()
        {
            if (roarOpened) AudioThread.Send($"stop {RoarAlias}");
        }

        // Lee el audio de la DLL a memoria por adelantado
        public static void Preload()
        {
            if (original != null) return;
            using var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("bite.wav");
            if (source == null)
            {
                Plugin.Logger.LogError("Mordida: la DLL no trae bite.wav. Revisa el .csproj y Zombie_Bite.mp3.");
                return;
            }
            using var memory = new MemoryStream();
            source.CopyTo(memory);
            original = memory.ToArray();
        }

        public static void Bite()
        {
            // Evita que dos transformaciones casi simultáneas corten y repitan el sonido
            if (lastPlayed >= 0f && Time.realtimeSinceStartup - lastPlayed < 0.5f) return;
            lastPlayed = Time.realtimeSinceStartup;

            // La barra "Efectos de sonido" de los ajustes de Among Us (0 a 1)
            float slider = ModVolume.Sfx;
            int volume = (int)(Mathf.Clamp01(slider) * Loudness * 1000);
            if (volume == 0) return;

            try
            {
                Preload();   // por si aún no se había cargado
                if (original == null) return;
                float pitch = MinPitch + (float)Rng.NextDouble() * (MaxPitch - MinPitch);
                Prepare(volume, pitch);
                Priority.Duck(0.9f);
                if (!PlaySoundW(playing.AddrOfPinnedObject(), IntPtr.Zero, Async | NoDefault | FromMemory))
                    Plugin.Logger.LogWarning("Mordida: Windows no pudo reproducirla.");
            }
            catch (Exception ex) { Plugin.Logger.LogError($"No se pudo reproducir la mordida: {ex}"); }
        }

        // PlaySound no tiene control de volumen ni de tono: se ajusta una copia del WAV (16 bits).
        // El tono cambia declarando otra frecuencia de muestreo, así que también varía un poco la duración.
        private static void Prepare(int volume, float pitch)
        {
            var wav = (byte[])original.Clone();
            for (int chunk = 12; chunk + 8 <= wav.Length;)
            {
                int size = BitConverter.ToInt32(wav, chunk + 4);
                if (wav[chunk] == 'f' && wav[chunk + 1] == 'm' && wav[chunk + 2] == 't')
                {
                    int rate = (int)(BitConverter.ToInt32(wav, chunk + 12) * pitch);
                    int blockSize = BitConverter.ToInt16(wav, chunk + 20);
                    BitConverter.GetBytes(rate).CopyTo(wav, chunk + 12);
                    BitConverter.GetBytes(rate * blockSize).CopyTo(wav, chunk + 16);
                }
                if (wav[chunk] == 'd' && wav[chunk + 1] == 'a' && wav[chunk + 2] == 't' && wav[chunk + 3] == 'a')
                {
                    int end = Math.Min(wav.Length, chunk + 8 + size);
                    for (int i = chunk + 8; i + 1 < end; i += 2)
                    {
                        int sample = (short)(wav[i] | (wav[i + 1] << 8)) * volume / 1000;
                        wav[i] = (byte)sample;
                        wav[i + 1] = (byte)(sample >> 8);
                    }
                    break;   // "data" va después de "fmt "
                }
                chunk += 8 + size + (size & 1);
            }

            // Se detiene la copia anterior antes de soltarla
            if (playing.IsAllocated)
            {
                PlaySoundW(IntPtr.Zero, IntPtr.Zero, 0);
                playing.Free();
            }
            playing = GCHandle.Alloc(wav, GCHandleType.Pinned);
        }
    }

    // Aviso por radio cuando quedan unos 30 s para el rescate (solo extracción). Va por el hilo de audio,
    // como el rugido: así suena a la vez que la mordida sin cortarla.
    internal static class Radio
    {
        private const string Alias = "zombieradio";
        private const int Earliest = 30, Latest = 12;   // suena en un momento al azar entre estos segundos restantes
        private const float LateLimit = 5f;    // si se pasó el momento por más de esto, ya no suena
        private const float Loudness = 0.6f;  // 1 = el archivo tal cual
        private static bool loading, played;
        private static volatile bool opened;

        // Extrae y abre el audio por adelantado, para no causar tirones en plena partida
        public static void Preload()
        {
            if (loading) return;
            loading = true;
            using var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("walkie.wav");
            if (source == null)
            {
                Plugin.Logger.LogError("Radio: la DLL no trae walkie.wav. Revisa el .csproj y Walkie-talkie.wav.");
                return;
            }
            string path = Path.Combine(BepInEx.Paths.CachePath, "zombie_walkie.wav");
            using (var target = File.Create(path))
                source.CopyTo(target);
            AudioThread.Send($"open \"{path}\" type mpegvideo alias {Alias}", () => opened = true);
        }

        // Suena una sola vez por ronda
        public static void Tick()
        {
            if (!Session.HelicopterCue) { played = false; return; }
            if (played || !Hud.Active) return;
            float left = Hud.TimeLeft;
            // Sale de la semilla de la ronda: todos los que tienen el mod lo oyen en el mismo momento
            int playAt = new System.Random(Hud.RoundSeed ^ 0x5A1D).Next(Latest, Earliest + 1);
            if (left > playAt || left <= playAt - LateLimit) return;
            played = true;

            int volume = (int)(Mathf.Clamp01(ModVolume.Sfx) * Loudness * 1000);
            if (!Plugin.LocalEffects.Value || volume == 0) return;
            if (!opened)
            {
                Plugin.Logger.LogWarning("Radio omitida: el audio no está cargado.");
                return;
            }
            AudioThread.Send($"setaudio {Alias} volume to {volume}");
            Priority.Duck(2.5f);
            AudioThread.Send($"play {Alias} from 0");
        }

        public static void Stop()
        {
            if (opened) AudioThread.Send($"stop {Alias}");
        }
    }

    // Banda sonora local: se reproduce con el sistema de audio de Windows, en el PC de quien tenga el mod.
    internal static class Music
    {
        private const string Alias = "zombiemusic";
        private static bool wasCued, opening;
        private static float applied = -1f;

        // La barra "Música" de los ajustes de Among Us (0 a 1)
        private const float Loudness = 0.9f;   // 1 = la canción tal cual
        // En pasos de 0.025 para no saturar el hilo de audio al bajar y subir
        private static float Volume => Mathf.Round(Mathf.Clamp01(ModVolume.Music) * Loudness * Priority.Background * 40f) / 40f;

        // Arranca cuando empieza el aviso final y se corta al terminar la ronda
        public static void Tick(bool cue)
        {
            if (cue != wasCued)
            {
                wasCued = cue;
                if (cue) Play();
                else Stop();
            }
            else if (cue && Volume != applied) ApplyVolume();   // si mueven la barra mientras suena
        }

        // Extrae y abre la canción por adelantado: es lo que causaba el tirón en plena partida
        public static void Preload()
        {
            if (opening) return;
            try
            {
                // La canción va dentro de la DLL; Windows necesita leerla desde un archivo
                string path = Path.Combine(Paths.CachePath, "zombie_music.mp3");
                using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("music.mp3"))
                using (var target = File.Create(path))
                    source.CopyTo(target);

                opening = true;
                AudioThread.Send($"open \"{path}\" type mpegvideo alias {Alias}");
            }
            catch (Exception ex) { Plugin.Logger.LogError($"No se pudo cargar la música: {ex}"); }
        }

        private static void Play()
        {
            Preload();   // por si aún no se había cargado
            ApplyVolume();
            AudioThread.Send($"play {Alias} from 0");
        }

        // Se detiene sin cerrar, para que la siguiente vez empiece al instante
        private static void Stop()
        {
            AudioThread.Send($"stop {Alias}");
        }

        private static void ApplyVolume()
        {
            applied = Volume;
            AudioThread.Send($"setaudio {Alias} volume to {(int)(applied * 1000)}");
        }
    }

    // Latido local: suena más fuerte cuanto más cerca hay un zombie, o según avanza tu incubación.
    internal static class Heartbeat
    {
        private const string Alias = "zombieheart";
        private const int GreenColor = 2;
        private const float FarDistance = 6f, NearDistance = 1.2f;   // empieza a oírse / volumen máximo
        private const float Loudness = 0.8f;   // 1 = el archivo tal cual

        private static bool loading, playing;
        private static volatile bool opened;
        private static float level;
        private static int applied = -1;

        // Extrae y abre el audio por adelantado, para no causar tirones en plena partida
        private static void Preload()
        {
            if (loading) return;
            loading = true;
            using var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("heart.wav");
            if (source == null)
            {
                Plugin.Logger.LogError("Latido: la DLL no trae heart.wav. Revisa el .csproj y Heart_Beat_Loop.wav.");
                return;
            }
            string path = Path.Combine(BepInEx.Paths.CachePath, "zombie_heart.wav");
            using (var target = File.Create(path))
                source.CopyTo(target);
            AudioThread.Send($"open \"{path}\" type mpegvideo alias {Alias}", () => opened = true);
        }

        public static void Tick()
        {
            try
            {
                Preload();
                float wanted = Wanted(out bool silence);
                // Sube y baja suave; al ser zombie o salir de la ronda se corta al momento
                level = silence ? 0f : Mathf.MoveTowards(level, wanted, Time.deltaTime * 1.2f);
                Apply();
            }
            catch (Exception ex)
            {
                if (level >= 0f) Plugin.Logger.LogError($"Error en el latido: {ex}");
                level = -1f;   // se anota una sola vez
            }
        }

        // Volumen deseado de 0 a 1
        private static float Wanted(out bool silence)
        {
            silence = true;
            var me = PlayerControl.LocalPlayer;
            if (!Hud.Active || ShipStatus.Instance == null || me == null || me.Data == null || me.Data.IsDead ||
                me.Data.DefaultOutfit.ColorId == GreenColor)
                return 0f;
            silence = false;

            float curse = CurseClock.Progress;
            if (curse >= 0f) return Mathf.Lerp(0.25f, 1f, curse);

            float nearest = float.MaxValue;
            Vector2 position = me.GetTruePosition();
            var all = PlayerControl.AllPlayerControls;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var p = all[i];
                if (p == null || p.Data == null || p.Data.Disconnected || p.Data.IsDead || p.inVent ||
                    p.Data.DefaultOutfit.ColorId != GreenColor) continue;
                nearest = Mathf.Min(nearest, Vector2.Distance(position, p.GetTruePosition()));
            }
            float closeness = Mathf.Clamp01((FarDistance - nearest) / (FarDistance - NearDistance));
            return closeness <= 0f ? 0f : Mathf.Lerp(0.15f, 1f, closeness);
        }

        // Usa la barra "Efectos de sonido" del juego
        private static void Apply()
        {
            if (!opened) return;
            int volume = (int)(Mathf.Clamp01(level) * Mathf.Clamp01(ModVolume.Sfx) * Loudness * 1000);

            if (volume <= 0)
            {
                if (playing) AudioThread.Send($"stop {Alias}");
                playing = false;
                applied = -1;
                return;
            }

            // Solo se envían cambios apreciables, para no saturar el hilo de audio
            if (applied < 0 || Math.Abs(volume - applied) >= 25)
            {
                applied = volume;
                AudioThread.Send($"setaudio {Alias} volume to {volume}");
            }
            if (!playing)
            {
                playing = true;
                AudioThread.Send($"play {Alias} from 0 repeat");
            }
        }
    }

    // Gruñidos en bucle que salen de cada zombie cercano: solo en tu PC, con la barra de efectos.
    // Usa el audio de Unity (no el de Windows) porque permite mezclar varios y moverlos de lado.
    internal static class ZombieVoices
    {
        private const int GreenColor = 2;
        private const float FarDistance = 5f, NearDistance = 1.2f;   // empieza a oírse / volumen máximo
        private const float Loudness = 0.5f;          // 1 = el archivo tal cual
        private const float ZombieListener = 0.35f;   // los zombies se oyen entre sí más bajito
        private const int MaxVoices = 3;              // solo los más cercanos, para no saturar

        private static AudioClip clip, muffled;   // normal y detrás de una pared
        private static bool failed;
        // Cada zombie tiene las dos versiones sonando a la vez y se pasa de una a otra
        private class Voice { public AudioSource Clear, Wall; public float Level, Mix; }
        private static readonly Dictionary<byte, Voice> Voices = new();
        private static readonly Dictionary<byte, (float Volume, float Pan, bool Hidden)> Wanted = new();

        // Lee el WAV (16 bits, mono) de la DLL y lo convierte en un clip por adelantado
        public static void Preload()
        {
            if (clip != null || failed) return;
            using var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("zombies.wav");
            if (source == null)
            {
                failed = true;
                Plugin.Logger.LogError("Gruñidos: la DLL no trae zombies.wav. Revisa el .csproj y Zombie_Sounds.wav.");
                return;
            }
            using var memory = new MemoryStream();
            source.CopyTo(memory);
            byte[] wav = memory.ToArray();

            int rate = 22050;
            for (int chunk = 12; chunk + 8 <= wav.Length;)
            {
                int size = BitConverter.ToInt32(wav, chunk + 4);
                if (wav[chunk] == 'f' && wav[chunk + 1] == 'm' && wav[chunk + 2] == 't')
                    rate = BitConverter.ToInt32(wav, chunk + 12);
                if (wav[chunk] == 'd' && wav[chunk + 1] == 'a' && wav[chunk + 2] == 't' && wav[chunk + 3] == 'a')
                {
                    var samples = new float[Math.Min(size, wav.Length - chunk - 8) / 2];
                    for (int i = 0; i < samples.Length; i++)
                        samples[i] = BitConverter.ToInt16(wav, chunk + 8 + i * 2) / 32768f;
                    clip = MakeClip("ZombieVoices", samples, rate);
                    muffled = MakeClip("ZombieVoicesWall", Muffle.Apply(samples, rate), rate);
                    return;
                }
                chunk += 8 + size + (size & 1);
            }
            failed = true;
            Plugin.Logger.LogError("Gruñidos: zombies.wav no es un WAV válido.");
        }

        public static void Tick()
        {
            Preload();
            if (clip == null) return;
            Find();

            float slider = Mathf.Clamp01(ModVolume.Sfx);
            var all = PlayerControl.AllPlayerControls;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var p = all[i];
                if (p == null) continue;
                bool audible = Wanted.TryGetValue(p.PlayerId, out var target);
                Voices.TryGetValue(p.PlayerId, out var voice);
                if (voice == null || voice.Clear == null || voice.Wall == null)   // nuevo, o cambió la partida
                {
                    if (!audible) continue;
                    var go = new GameObject("ZombieVoice");
                    voice = new Voice { Clear = Source(go, clip), Wall = Source(go, muffled), Mix = target.Hidden ? 1f : 0f };
                    Voices[p.PlayerId] = voice;
                }

                // Sube y baja suave para que no corte de golpe, también al cruzar una pared
                voice.Level = Mathf.MoveTowards(voice.Level, audible ? target.Volume * slider : 0f, Time.deltaTime * 1.5f);
                if (audible) voice.Mix = Mathf.MoveTowards(voice.Mix, target.Hidden ? 1f : 0f, Time.deltaTime * 3f);
                voice.Clear.volume = voice.Level * (1f - voice.Mix) * Priority.Background;
                voice.Wall.volume = voice.Level * voice.Mix * Priority.Background;

                if (audible)
                {
                    voice.Clear.panStereo = target.Pan;
                    voice.Wall.panStereo = target.Pan * 0.5f;   // tras la pared cuesta más saber de qué lado viene
                    if (!voice.Clear.isPlaying && slider > 0f)
                    {
                        voice.Clear.Play();
                        voice.Wall.Play();
                        // Cada zombie empieza en otro punto: así no gruñen todos a la vez
                        float start = UnityEngine.Random.Range(0f, clip.length - 0.5f);
                        voice.Clear.time = start;
                        voice.Wall.time = start;
                    }
                }
                else if (voice.Clear.isPlaying && voice.Level <= 0f)
                {
                    voice.Clear.Stop();
                    voice.Wall.Stop();
                }
            }
        }

        private static AudioClip MakeClip(string name, float[] samples, int rate)
        {
            var made = AudioClip.Create(name, samples.Length, 1, rate, false);
            made.hideFlags = HideFlags.HideAndDontSave;
            made.SetData(samples, 0);
            return made;
        }

        private static AudioSource Source(GameObject go, AudioClip sound)
        {
            var source = go.AddComponent<AudioSource>();
            source.clip = sound;
            source.loop = true;
            source.playOnAwake = false;
            source.spatialBlend = 0f;   // el volumen y el lado se calculan aquí
            source.volume = 0f;
            return source;
        }

        // Anota volumen y lado de los zombies más cercanos
        private static void Find()
        {
            Wanted.Clear();
            var me = PlayerControl.LocalPlayer;
            if (!Hud.Active || ShipStatus.Instance == null || me == null || me.Data == null) return;

            float factor = !me.Data.IsDead && me.Data.DefaultOutfit.ColorId == GreenColor ? ZombieListener : 1f;
            Vector2 here = me.GetTruePosition();
            var near = new List<(byte Id, float Distance, float Side, Vector2 Position)>();
            var all = PlayerControl.AllPlayerControls;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var p = all[i];
                if (p == null || p.PlayerId == me.PlayerId || p.Data == null || p.Data.Disconnected ||
                    p.Data.IsDead || p.inVent || p.Data.DefaultOutfit.ColorId != GreenColor) continue;
                Vector2 offset = p.GetTruePosition() - here;
                if (offset.magnitude < FarDistance) near.Add((p.PlayerId, offset.magnitude, offset.x, here + offset));
            }
            near.Sort((a, b) => a.Distance.CompareTo(b.Distance));

            for (int i = 0; i < near.Count && i < MaxVoices; i++)
            {
                float closeness = Mathf.Clamp01((FarDistance - near[i].Distance) / (FarDistance - NearDistance));
                // Las paredes son las mismas que tapan la vista; mesas y cajas no cuentan
                bool hidden = PhysicsHelpers.AnythingBetween(here, near[i].Position, Constants.ShadowMask, false);
                Wanted[near[i].Id] = (closeness * Loudness * factor, Mathf.Clamp(near[i].Side / 3f, -0.85f, 0.85f), hidden);
            }
        }
    }

    // Versión "detrás de la pared" de un sonido en bucle: sin agudos y con reverberación.
    // Se calcula una sola vez sobre las muestras; no depende de los filtros de Unity.
    internal static class Muffle
    {
        private const float Cutoff = 750f;     // Hz: más bajo = más apagado
        private const float Feedback = 0.74f;  // más alto = eco más largo
        private const float Wet = 0.3f;        // cuánto eco se mezcla

        public static float[] Apply(float[] dry, int rate, float cutoff = Cutoff, float feedback = Feedback,
            float wetMix = Wet, bool loop = true)
        {
            var result = new float[dry.Length];
            float k = 1f - MathF.Exp(-2f * MathF.PI * cutoff / rate);
            float first = 0f, second = 0f;

            float[] delays = { 0.0297f, 0.0371f, 0.0411f, 0.0437f };
            var echoes = new float[delays.Length][];
            var at = new int[delays.Length];
            for (int n = 0; n < delays.Length; n++) echoes[n] = new float[Math.Max(1, (int)(delays[n] * rate))];

            // Dos vueltas al bucle: en la segunda la cola del eco ya enlaza el final con el principio
            for (int pass = 0; pass < (loop ? 2 : 1); pass++)
                for (int i = 0; i < dry.Length; i++)
                {
                    first += k * (dry[i] - first);
                    second += k * (first - second);

                    float wet = 0f;
                    for (int n = 0; n < echoes.Length; n++)
                    {
                        float old = echoes[n][at[n]];
                        echoes[n][at[n]] = second + old * feedback;
                        at[n] = (at[n] + 1) % echoes[n].Length;
                        wet += old;
                    }
                    result[i] = second * 0.7f + wet / echoes.Length * wetMix;
                }

            // Se compensa lo perdido al filtrar, para que se siga oyendo, sin superar el pico original
            float peak = 0f, limit = 0f;
            double energy = 0, wanted = 0;
            for (int i = 0; i < dry.Length; i++)
            {
                peak = Math.Max(peak, Math.Abs(result[i]));
                limit = Math.Max(limit, Math.Abs(dry[i]));
                energy += result[i] * result[i];
                wanted += dry[i] * dry[i];
            }
            if (energy <= 0) return result;
            float gain = Math.Min(limit / peak, 0.7f * (float)Math.Sqrt(wanted / energy));
            for (int i = 0; i < result.Length; i++) result[i] *= gain;
            return result;
        }
    }
}
