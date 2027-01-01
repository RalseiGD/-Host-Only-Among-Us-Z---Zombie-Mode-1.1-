// Tormenta eléctrica local: lluvia, relámpagos y truenos. Bajo techo no se dibuja y se oye apagada y con eco.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using AmongUs.Data;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace ZombieInfectionMod
{
    internal static class Storm
    {
        public static bool Forced;   // solo en Freeplay, desde Gráficos

        private const int Polus = 2;   // el único mapa con lluvia
        private const int DropCount = 460;
        private const float RainVolume = 0.65f, ThunderVolume = 0.3f;

        // Lluvia y rayos: súbelos o bájalos aquí
        private const double RainChance = 0.65;      // partidas en las que llueve
        private const float FirstRain = 10f, LastRain = 90f;   // segundo en que puede empezar
        private const double LightningChance = 0.25; // rayo en cada turno de 60 a 90 s

        // Zonas de AllRooms que NO tienen techo
        private static readonly HashSet<string> OpenAir = new()
            { "Outside" };

        // Zonas techadas que el juego no cuenta como sala: cuadrados de 1,4 pintados en el juego
        private static Rect Roof(float x, float y) => new(x, y, 1.4f, 1.4f);

        private static readonly List<Rect> ExtraRoofs = new()
        {
            // Polus: pasillo entre Oficina y Admin
            Roof(16.09f, -20.13f), Roof(16.22f, -19.80f), Roof(16.57f, -19.86f),
            Roof(16.83f, -20.12f), Roof(17.10f, -20.39f), Roof(17.46f, -20.38f),
            Roof(17.72f, -20.11f), Roof(17.99f, -19.86f), Roof(18.30f, -20.05f),
            Roof(18.57f, -20.31f), Roof(18.92f, -20.30f), Roof(19.18f, -20.03f),
            Roof(19.54f, -19.97f), Roof(19.80f, -20.23f), Roof(20.07f, -20.50f),
            Roof(20.39f, -20.29f), Roof(20.66f, -20.02f), Roof(21.01f, -20.06f),
            Roof(21.27f, -20.32f), Roof(21.62f, -20.41f), Roof(21.89f, -20.14f),
            Roof(22.15f, -19.88f), Roof(22.44f, -20.09f), Roof(22.71f, -20.35f),
            Roof(23.06f, -20.23f), Roof(23.39f, -20.09f), Roof(23.65f, -20.35f),
            Roof(24.02f, -20.38f), Roof(24.28f, -20.12f), Roof(24.49f, -20.43f),
            Roof(24.31f, -20.13f), Roof(24.03f, -19.90f), Roof(23.65f, -19.90f),
            Roof(23.28f, -19.90f), Roof(22.95f, -19.75f), Roof(22.57f, -19.75f),
            Roof(22.20f, -19.75f), Roof(21.82f, -19.75f), Roof(21.44f, -19.75f),
            Roof(21.07f, -19.75f), Roof(20.72f, -19.84f), Roof(20.37f, -19.87f),
            Roof(19.99f, -19.87f), Roof(19.62f, -19.87f), Roof(19.24f, -19.87f),
            Roof(18.86f, -19.87f), Roof(18.49f, -19.87f), Roof(18.11f, -19.87f),
            Roof(17.74f, -19.87f), Roof(17.36f, -19.87f), Roof(16.99f, -19.87f),
            Roof(16.61f, -19.87f), Roof(16.23f, -19.87f),
        };

        // Cada rayo tiene su distancia (0 cerca, 2 lejos), tono y lado
        private struct Strike { public float At, Pitch, Power; public int Distance; }

        private class Drop { public SpriteRenderer Renderer; public Vector2 Position; public float Speed, Life, Alpha, Width, Tilt; }

        private static readonly List<Drop> Drops = new();
        private static Sprite streak, white;
        private static SpriteRenderer dark;
        private static Strike current;
        private static string lastRoom;
        private static readonly Dictionary<long, bool> Roofs = new();
        private static float intensity, indoor, indoorTarget, nextRoomCheck;
        private static float thunderIn = -1f;

        // ── Calendario: sale de la semilla de la ronda, así todos ven la misma tormenta ──
        private static System.Random plan;
        private static float roundStart, stormStart, nextSlot, forcedStrike;
        private static readonly Queue<Strike> Strikes = new();

        private static bool Scheduled()
        {
            if (!Hud.InRound || Hud.RoundSeed == 0) { plan = null; return false; }
            int map = Session.MapId;
            if (map != Polus) return false;
            if (plan == null)
            {
                plan = new System.Random(Hud.RoundSeed);
                roundStart = Time.time;
                PlanRain();
            }
            float now = Time.time - roundStart;
            // Los rayos se sortean por turnos mientras dure la lluvia
            while (nextSlot <= now)
            {
                if (plan.NextDouble() < LightningChance) Strikes.Enqueue(NewStrike(plan, nextSlot));
                nextSlot += 60f + (float)plan.NextDouble() * 30f;
            }
            return now >= stormStart;
        }

        // Una vez por partida: si llueve y desde cuándo. Después ya no para
        private static void PlanRain()
        {
            Strikes.Clear();
            bool rains = plan.NextDouble() < RainChance;
            stormStart = rains ? FirstRain + (float)plan.NextDouble() * (LastRain - FirstRain) : float.MaxValue;
            nextSlot = rains ? stormStart + 20f : float.MaxValue;
        }

        private static Strike NewStrike(System.Random random, float at)
        {
            double roll = random.NextDouble();
            int distance = roll < 0.2 ? 0 : roll < 0.6 ? 1 : 2;   // los cercanos son raros
            return new Strike
            {
                At = at,
                Distance = distance,
                Pitch = 0.78f + (float)random.NextDouble() * 0.37f,
                Power = (distance == 0 ? 1f : distance == 1 ? 0.65f : 0.35f) * (0.85f + (float)random.NextDouble() * 0.15f)
            };
        }

        public static void Tick()
        {
            LoadTick();
            if (!Session.IsFreeplay) Forced = false;

            var me = PlayerControl.LocalPlayer;
            var cam = Camera.main;
            var hud = HudManager.Instance;
            if (ShipStatus.Instance == null || me == null || me.Data == null || cam == null || hud == null ||
                hud.FullScreen == null || Session.MapId != Polus || !Plugin.LocalEffects.Value || !Visuals.Storm.Value)
            {
                if (ShipStatus.Instance == null) plan = null;
                Stop();
                return;
            }

            bool scheduled = Scheduled();
            bool raining = Forced || scheduled;
            intensity = Mathf.MoveTowards(intensity, raining ? 1f : 0f, Time.deltaTime / 5f);
            if (intensity <= 0f && !raining) { Stop(); return; }

            // ¿Estás bajo techo? Se revisa unas veces por segundo
            if (Time.time >= nextRoomCheck)
            {
                nextRoomCheck = Time.time + 0.2f;
                indoorTarget = Indoors(me.GetTruePosition()) ? 1f : 0f;
            }
            indoor = Mathf.MoveTowards(indoor, indoorTarget, Time.deltaTime * 2f);

            Preload();
            Lightning(scheduled);
            float height = cam.orthographicSize * 2f, width = height * cam.aspect;
            Vector2 center = cam.transform.position;
            // Bajo techo no se dibuja nada; fuera, además, se recorta gota a gota sobre los edificios
            float visible = intensity * (1f - indoor);
            Rain(visible, center, width + 3f, height + 2f, me.gameObject.layer);

            // Los rayos solo se oyen: la pantalla nunca destella
            Overlay(ref dark, white, hud.FullScreen, cam,
                new Color(0.02f, 0.04f, 0.1f, 0.22f * intensity * (1f - 0.5f * indoor)));

            Sound();
        }

        private static void Lightning(bool scheduled)
        {
            bool strike = false;
            if (scheduled && plan != null)
            {
                float now = Time.time - roundStart;
                // Los rayos ya pasados (tormenta recién activada) se descartan
                while (Strikes.Count > 0 && Strikes.Peek().At <= now)
                {
                    var next = Strikes.Dequeue();
                    if (now - next.At < 1f) { current = next; strike = true; }
                }
            }
            if (Forced && Time.time >= forcedStrike)
            {
                bool first = forcedStrike <= 0f;   // al forzarla, el primer rayo llega a los 2 s
                if (!first) { current = NewStrike(new System.Random(Random.Range(0, int.MaxValue)), 0f); strike = true; }
                forcedStrike = Time.time + (first ? 2f : Random.Range(25f, 60f));
            }
            if (strike)
            {
                // Cuanto más lejos, más tarda el trueno
                thunderIn = current.Distance == 0 ? Random.Range(0.1f, 0.4f)
                    : current.Distance == 1 ? Random.Range(0.8f, 1.6f) : Random.Range(2f, 3.5f);
            }
        }

        // Para lo que la lluvia moja: cuánto llueve (0 a 1) y si un punto queda al descubierto
        public static float RainNow => intensity;
        public static bool Exposed(Vector2 position) => !Roofed(position.x, position.y);

        private static bool Indoors(Vector2 position)
        {
            foreach (var area in ExtraRoofs)
                if (area.Contains(position)) return true;

            var rooms = ShipStatus.Instance.AllRooms;
            for (int i = 0; rooms != null && i < rooms.Length; i++)
            {
                var room = rooms[i];
                if (room == null || room.roomArea == null || !room.roomArea.OverlapPoint(position)) continue;
                string name = room.RoomId.ToString();
                if (OpenAir.Contains(name)) continue;
                // En Freeplay se anota la zona, para ajustar la lista OpenAir
                var me = PlayerControl.LocalPlayer;
                if (Session.IsFreeplay && name != lastRoom && (position - me.GetTruePosition()).sqrMagnitude < 0.01f)
                    Plugin.Logger.LogInfo($"Tormenta: bajo techo en {lastRoom = name}");
                return true;
            }
            return false;
        }

        // Igual, pero guardado en una cuadrícula: hay cientos de consultas por fotograma
        private static bool Roofed(float x, float y)
        {
            const float Cell = 0.2f;
            int cx = Mathf.FloorToInt(x / Cell), cy = Mathf.FloorToInt(y / Cell);
            long key = ((long)cx << 32) | (uint)cy;
            if (!Roofs.TryGetValue(key, out bool roofed))
                Roofs[key] = roofed = Indoors(new Vector2((cx + 0.5f) * Cell, (cy + 0.5f) * Cell));
            return roofed;
        }

        private static void Rain(float strength, Vector2 center, float width, float height, int layer)
        {
            while (Drops.Count < DropCount) Drops.Add(new Drop());
            // Ráfagas: el viento cambia despacio la inclinación de toda la lluvia
            float wind = -0.2f + Mathf.Sin(Time.time * 0.35f) * 0.07f + Mathf.Sin(Time.time * 0.93f) * 0.03f;
            float angle = Mathf.Atan(wind) * Mathf.Rad2Deg;
            float left = center.x - width / 2f, bottom = center.y - height / 2f;
            var water = CameraBloom.Tinted(new Color(0.72f, 0.83f, 1f));
            foreach (var d in Drops)
            {
                if (d.Renderer == null)
                {
                    d.Renderer = Make("ZombieRain", streak, layer);
                    d.Position = new Vector2(left + Random.value * width, bottom + Random.value * height);
                    Shape(d);
                }
                d.Position += new Vector2(wind, -1f) * (d.Speed * Time.deltaTime);
                d.Position.x = left + Mathf.Repeat(d.Position.x - left, width);
                if (d.Position.y < bottom)
                {
                    // Al salir por abajo vuelve como una gota distinta: así no se repite el dibujo
                    d.Position = new Vector2(left + Random.value * width, d.Position.y + height);
                    Shape(d);
                }
                d.Position.y = bottom + Mathf.Repeat(d.Position.y - bottom, height);
                d.Renderer.gameObject.layer = layer;
                d.Renderer.transform.position = new Vector3(d.Position.x, d.Position.y, -2.5f);
                d.Renderer.transform.rotation = Quaternion.Euler(0f, 0f, angle + d.Tilt);
                d.Renderer.transform.localScale = new Vector3(d.Width, d.Life, 1f);
                float half = d.Life / 2f;
                bool covered = Roofed(d.Position.x, d.Position.y) || Roofed(d.Position.x - wind * half, d.Position.y + half) ||
                    Roofed(d.Position.x + wind * half, d.Position.y - half);
                d.Renderer.color = covered ? Color.clear
                    : new Color(water.r, water.g, water.b, Mathf.Min(1f, d.Alpha * 1.25f) * strength);
            }
        }

        // Profundidad: muchas gotas lejanas (finas, cortas, lentas, tenues) y pocas cercanas
        private static void Shape(Drop d)
        {
            float near = Random.value * Random.value;
            d.Width = Mathf.Lerp(0.018f, 0.042f, near);
            d.Life = Mathf.Lerp(0.25f, 0.85f, near) * Random.Range(0.75f, 1.25f);   // largo de la gota
            d.Speed = Mathf.Lerp(8f, 17f, near) * Random.Range(0.9f, 1.1f);
            d.Alpha = Mathf.Lerp(0.28f, 0.75f, near) * Random.Range(0.75f, 1.2f);
            d.Tilt = Random.Range(-2f, 2f);
        }

        private static SpriteRenderer Make(string name, Sprite sprite, int layer)
        {
            var go = new GameObject(name) { layer = layer };
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = Color.clear;
            return renderer;
        }

        private static void Overlay(ref SpriteRenderer layer, Sprite sprite, SpriteRenderer full, Camera cam, Color color)
        {
            if (layer == null)
            {
                layer = Make("ZombieStormOverlay", sprite, full.gameObject.layer);
                layer.transform.SetParent(full.transform.parent, false);
                layer.sortingLayerID = full.sortingLayerID;
                layer.sortingOrder = full.sortingOrder;
            }
            float height = cam.orthographicSize * 2f;
            Vector3 center = cam.transform.position;
            layer.transform.position = new Vector3(center.x, center.y, full.transform.position.z);
            layer.transform.localScale = new Vector3(height * cam.aspect, height, 1f);
            layer.color = color;
        }

        private static void Preload()
        {
            if (streak == null) streak = MakeSprite((x, y) => (1f - Mathf.Abs(x)) * (1f - Mathf.Abs(y)));
            if (white == null) white = MakeSprite((x, y) => 1f);
        }

        // Sprite blanco de 1x1 unidades; "alpha" recibe coordenadas de -1 a 1
        private static Sprite MakeSprite(Func<float, float, float> alpha)
        {
            const int Size = 32;
            var texture = new Texture2D(Size, Size) { hideFlags = HideFlags.HideAndDontSave };
            texture.wrapMode = TextureWrapMode.Clamp;
            for (int x = 0; x < Size; x++)
                for (int y = 0; y < Size; y++)
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha(x / 15.5f - 1f, y / 15.5f - 1f)));
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), Size);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        private static void Stop()
        {
            intensity = 0f;
            thunderIn = -1f;
            Roofs.Clear();
            forcedStrike = 0f;
            foreach (var d in Drops) Destroy(d.Renderer);
            Drops.Clear();
            Destroy(dark);
            if (rain != null && rain.isPlaying) { rain.Stop(); rainInside.Stop(); }
            if (thunder != null && thunderInside != null) { thunder.Stop(); thunderInside.Stop(); }
        }

        private static void Destroy(SpriteRenderer renderer)
        {
            if (renderer != null) Object.Destroy(renderer.gameObject);
        }

        // ── Audio ──
        private class Wave { public float[] Samples; public int Channels, Rate; }
        private class Audio { public Wave Rain, RainInside; public Wave[] Thunder, ThunderInside; }

        private static Task<Audio> loading;
        private static AudioClip rainClip, rainInsideClip;
        private static AudioClip[] thunderClips, thunderInsideClips;
        private static AudioSource rain, rainInside, thunder, thunderInside;
        private static bool failed;

        // Leer y filtrar tarda: se hace en otro hilo (sin tocar Unity) y los clips se crean después
        private static void LoadTick()
        {
            if (failed || rainClip != null) return;
            loading ??= Task.Run(() =>
            {
                var audio = new Audio { Rain = Seamless(Read("rain.wav")) };
                var bolt = Read("thunder.wav");
                // Bajo techo: agudos recortados (el techo) y reverberación (la sala)
                audio.RainInside = Room(audio.Rain, 1100f, 1.6f, 1.1f, 0.9f, true);
                // Cerca (original), media distancia y lejos
                audio.Thunder = new[] { bolt, Room(bolt, 2500f, 0.9f, 0.2f, 0.85f, false), Room(bolt, 650f, 2.2f, 0.6f, 0.75f, false) };
                audio.ThunderInside = new[]
                {
                    Room(bolt, 1400f, 2.2f, 1f, 0.8f, false),
                    Room(bolt, 900f, 2.2f, 1f, 0.7f, false),
                    Room(bolt, 500f, 2.6f, 1f, 0.6f, false)
                };
                return audio;
            });
            if (!loading.IsCompleted) return;
            if (loading.IsFaulted)
            {
                failed = true;
                Plugin.Logger.LogError($"Tormenta: no se pudo cargar el audio. Revisa el .csproj, Rain_Loop.wav y Thunder.wav. {loading.Exception?.GetBaseException().Message}");
                return;
            }
            var done = loading.Result;
            rainInsideClip = Clip("StormRainInside", done.RainInside);
            thunderClips = new AudioClip[3];
            thunderInsideClips = new AudioClip[3];
            for (int i = 0; i < 3; i++)
            {
                thunderClips[i] = Clip("StormThunder" + i, done.Thunder[i]);
                thunderInsideClips[i] = Clip("StormThunderInside" + i, done.ThunderInside[i]);
            }
            rainClip = Clip("StormRain", done.Rain);   // el último: marca que todo está listo
            loading = null;
        }

        // WAV PCM de 16 bits
        private static Wave Read(string resource)
        {
            using var source = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource);
            using var memory = new MemoryStream();
            source.CopyTo(memory);
            byte[] wav = memory.ToArray();

            var wave = new Wave { Channels = 2, Rate = 44100 };
            for (int chunk = 12; chunk + 8 <= wav.Length;)
            {
                int size = BitConverter.ToInt32(wav, chunk + 4);
                if (wav[chunk] == 'f' && wav[chunk + 1] == 'm' && wav[chunk + 2] == 't')
                {
                    wave.Channels = BitConverter.ToInt16(wav, chunk + 10);
                    wave.Rate = BitConverter.ToInt32(wav, chunk + 12);
                    if (BitConverter.ToInt16(wav, chunk + 22) != 16) throw new InvalidDataException($"{resource} no es de 16 bits");
                }
                if (wav[chunk] == 'd' && wav[chunk + 1] == 'a' && wav[chunk + 2] == 't' && wav[chunk + 3] == 'a')
                {
                    wave.Samples = new float[Math.Min(size, wav.Length - chunk - 8) / 2];
                    for (int i = 0; i < wave.Samples.Length; i++)
                        wave.Samples[i] = BitConverter.ToInt16(wav, chunk + 8 + i * 2) / 32768f;
                    return wave;
                }
                chunk += 8 + size + (size & 1);
            }
            throw new InvalidDataException($"{resource} no es un WAV válido");
        }

        // Recorta los bordes (vienen en silencio o fundidos) y mezcla el final con el principio
        private static Wave Seamless(Wave source)
        {
            int channels = source.Channels;
            int edge = source.Rate / 5;          // 0,2 s fuera por cada lado
            int fade = source.Rate * 2;          // 2 s de fundido cruzado
            int usable = source.Samples.Length / channels - 2 * edge;
            if (usable <= 2 * fade) return source;

            int frames = usable - fade;
            var output = new float[frames * channels];
            for (int i = 0; i < frames; i++)
                for (int c = 0; c < channels; c++)
                {
                    float sample = source.Samples[(edge + i) * channels + c];
                    if (i < fade)
                    {
                        // Potencia constante: el volumen no baja en la unión
                        float t = (float)i / fade * MathF.PI / 2f;
                        sample = sample * MathF.Sin(t) + source.Samples[(edge + frames + i) * channels + c] * MathF.Cos(t);
                    }
                    output[i * channels + c] = Math.Clamp(sample * 1.35f, -1f, 1f);   // el original suena flojo
                }
            return new Wave { Samples = output, Channels = channels, Rate = source.Rate };
        }

        // Filtro y reverberación propios (4 ecos en paralelo y 2 difusores), en mono
        private static Wave Room(Wave source, float cutoff, float decay, float wet, float level, bool loop)
        {
            int rate = source.Rate, frames = source.Samples.Length / source.Channels;
            var dry = new float[frames + (loop ? 0 : (int)(rate * decay))];
            double energy = 0;
            for (int i = 0; i < frames; i++)
            {
                for (int c = 0; c < source.Channels; c++)
                    dry[i] += source.Samples[i * source.Channels + c] / source.Channels;
                energy += dry[i] * dry[i];
            }

            float[] times = { 0.0297f, 0.0371f, 0.0411f, 0.0437f, 0.005f, 0.0017f };
            var lines = new float[6][];
            var at = new int[6];
            var gain = new float[4];
            var damp = new float[4];
            for (int k = 0; k < 6; k++) lines[k] = new float[(int)(times[k] * rate)];
            for (int k = 0; k < 4; k++) gain[k] = MathF.Pow(10f, -3f * times[k] / decay);

            var output = new float[dry.Length];
            float smooth = 1f - MathF.Exp(-2f * MathF.PI * cutoff / rate), low = 0f, low2 = 0f;
            // Un bucle se procesa dos veces para que la cola enlace sin cortes
            for (int pass = 0; pass < (loop ? 2 : 1); pass++)
                for (int i = 0; i < dry.Length; i++)
                {
                    low += smooth * (dry[i] - low);
                    low2 += smooth * (low - low2);
                    float echo = 0f;
                    for (int k = 0; k < 4; k++)
                    {
                        float old = lines[k][at[k]];
                        damp[k] = old * 0.7f + damp[k] * 0.3f;
                        lines[k][at[k]] = low2 + damp[k] * gain[k];
                        at[k] = (at[k] + 1) % lines[k].Length;
                        echo += old / 4f;
                    }
                    for (int k = 4; k < 6; k++)
                    {
                        float old = lines[k][at[k]];
                        float input = echo + old * 0.6f;
                        lines[k][at[k]] = input;
                        at[k] = (at[k] + 1) % lines[k].Length;
                        echo = old - input * 0.6f;
                    }
                    output[i] = low2 + echo * wet;
                }

            // Recupera volumen: al quitar agudos, la lluvia casi desaparecía
            double result = 0;
            float peak = 0.0001f;
            for (int i = 0; i < output.Length; i++)
            {
                if (i < frames) result += output[i] * output[i];
                peak = MathF.Max(peak, MathF.Abs(output[i]));
            }
            float boost = MathF.Min((float)Math.Sqrt(energy / Math.Max(result, 1e-9)) * level, 0.98f / peak);
            for (int i = 0; i < output.Length; i++) output[i] *= boost;
            return new Wave { Samples = output, Channels = 1, Rate = rate };
        }

        private static AudioClip Clip(string name, Wave wave)
        {
            var clip = AudioClip.Create(name, wave.Samples.Length / wave.Channels, wave.Channels, wave.Rate, false);
            clip.hideFlags = HideFlags.HideAndDontSave;
            clip.SetData(wave.Samples, 0);
            return clip;
        }

        private static AudioSource Source(GameObject go, AudioClip clip, bool loop)
        {
            var source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = loop;
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            source.volume = 0f;
            return source;
        }

        private static void Sound()
        {
            if (rainClip == null) return;
            if (rain == null || rainInside == null || thunder == null || thunderInside == null)
            {
                var go = new GameObject("ZombieStormAudio");
                rain = Source(go, rainClip, true);
                rainInside = Source(go, rainInsideClip, true);
                thunder = Source(go, thunderClips[0], false);
                thunderInside = Source(go, thunderInsideClips[0], false);
            }

            // Usa la barra "Efectos de sonido" del juego
            float slider = Mathf.Clamp01(ModVolume.Sfx);
            float background = slider * Priority.Background;
            rain.volume = background * RainVolume * intensity * (1f - indoor);
            rainInside.volume = background * RainVolume * intensity * indoor * 0.6f;
            if (!rain.isPlaying) { rain.Play(); rainInside.Play(); }

            float loud = background * ThunderVolume * Mathf.Lerp(0.35f, 1f, current.Power);
            thunder.volume = loud * (1f - indoor);
            thunderInside.volume = loud * indoor * 0.8f;
            if (thunderIn >= 0f && (thunderIn -= Time.deltaTime) < 0f)
            {
                thunder.clip = thunderClips[current.Distance];
                thunderInside.clip = thunderInsideClips[current.Distance];
                thunder.pitch = thunderInside.pitch = current.Pitch;
                thunder.Play();
                thunderInside.Play();
            }
        }
    }
}
