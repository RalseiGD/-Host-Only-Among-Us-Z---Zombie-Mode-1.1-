// Efectos visuales locales: atmósfera, inmersión, auras y ayuda.
using BepInEx.Configuration;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace ZombieInfectionMod
{
    // Ambiente local de las rondas zombie: esporas, oscuridad, desenfoque de cámara y señal del último minuto.
    internal static class Atmosphere
    {
        private const int SporeCount = 45;
        private const float Depth = -2f;   // por delante de personajes y decorado

        private class Mote
        {
            public SpriteRenderer Renderer;
            public Vector2 Position, Speed;
            public float Size, Alpha, Phase;
        }

        private static readonly List<Mote> Spores = new();
        private static Sprite dot, white, vignette;
        private static SpriteRenderer grade, darkness, alarm;
        private static float strength, alarmTime;
        private static bool alarmDone;
        private const float AlarmLength = 3f;   // un solo pulso al entrar en el último minuto

        public static void Preload()
        {
            if (dot == null) dot = MakeSprite(16, (x, y) => Mathf.Clamp01((1f - Mathf.Sqrt(x * x + y * y)) * 1.8f));
            if (white == null) white = MakeSprite(4, (x, y) => 1f);
            if (vignette == null) vignette = MakeSprite(128, (x, y) =>
            {
                float r = Mathf.Pow(x * x * x * x + y * y * y * y, 0.25f);
                float a = Mathf.Clamp01((r - 0.45f) / 0.55f);
                return a * a * (3f - 2f * a);
            });
        }

        // Se llama en cada cuadro; entra poco a poco al empezar la ronda
        public static void Tick()
        {
            var cam = Camera.main;
            var me = PlayerControl.LocalPlayer;
            if (!Hud.InRound) { alarmDone = false; alarmTime = 0f; }
            bool on = Plugin.LocalEffects.Value && Hud.InRound && ShipStatus.Instance != null && cam != null && me != null;
            if (!on)
            {
                strength = 0f;
                Show(Spores, false);
                Hide(grade);
                Hide(darkness);
                Hide(alarm);
                return;
            }

            Preload();
            strength = Mathf.MoveTowards(strength, 1f, Time.deltaTime / 4f);
            float height = cam.orthographicSize * 2f, width = height * cam.aspect;
            Vector2 center = cam.transform.position;

            Drift(Spores, Visuals.Spores.Value, SporeCount, center, width + 1f, height + 1f, me.gameObject.layer);

            // Filtro de color: apaga los blancos y da un tono frío
            Overlay(ref grade, white, Visuals.Grade.Value ? 0.18f * Hud.Fade : 0f, new Color(0.02f, 0.09f, 0.11f));
            Overlay(ref darkness, vignette, Visuals.Darkness.Value ? 0.3f * strength : 0f, Color.black);
            // El desenfoque va en la propia cámara (Desenfoque.cs)
            if (cam.GetComponent<FocusBlur>() == null) cam.gameObject.AddComponent<FocusBlur>();

            if (!alarmDone && Hud.Active && Hud.TimeLeft > 0f && Hud.TimeLeft <= 60f)
            {
                alarmDone = true;
                alarmTime = AlarmLength;
            }
            alarmTime = Mathf.Max(0f, alarmTime - Time.deltaTime);
            // Sube y baja suavemente una vez
            float pulse = Visuals.Alarm.Value ? 0.15f * Mathf.Sin(Mathf.PI * alarmTime / AlarmLength) : 0f;
            Overlay(ref alarm, vignette, pulse, new Color(1f, 0.08f, 0.05f));
        }

        private static void Drift(List<Mote> motes, bool enabled, int count, Vector2 center,
            float width, float height, int layer)
        {
            if (!enabled) { Show(motes, false); return; }
            while (motes.Count < count) motes.Add(new Mote());

            for (int i = 0; i < motes.Count; i++)
            {
                var m = motes[i];
                if (m.Renderer == null)   // primera vez, o se cambió de partida
                {
                    var go = new GameObject("ZombieSpore");
                    m.Renderer = go.AddComponent<SpriteRenderer>();
                    m.Renderer.sprite = dot;
                    m.Position = center + new Vector2(Random.Range(-width, width), Random.Range(-height, height)) / 2f;
                    m.Speed = new Vector2(Random.Range(-0.15f, 0.25f), Random.Range(-0.2f, 0.08f));
                    m.Size = Random.Range(0.025f, 0.07f);
                    m.Alpha = Random.Range(0.35f, 0.75f);
                    m.Phase = Random.Range(0f, 6.3f);
                }

                m.Position += m.Speed * Time.deltaTime;
                // Lo que sale por un lado de la pantalla vuelve por el otro
                m.Position.x = center.x + Mathf.Repeat(m.Position.x - center.x + width / 2f, width) - width / 2f;
                m.Position.y = center.y + Mathf.Repeat(m.Position.y - center.y + height / 2f, height) - height / 2f;

                float sway = Mathf.Sin(Time.time * 1.7f + m.Phase);
                m.Renderer.gameObject.layer = layer;   // las sombras lo tapan como a los personajes
                m.Renderer.transform.position = new Vector3(m.Position.x, m.Position.y + sway * 0.08f, Depth);
                m.Renderer.transform.localScale = new Vector3(m.Size, m.Size, 1f);
                float alpha = m.Alpha * strength * (0.8f + 0.2f * sway);
                m.Renderer.color = new Color(0.75f, 0.85f, 0.6f, alpha);
                m.Renderer.gameObject.SetActive(true);
            }
        }

        private static void Show(List<Mote> motes, bool show)
        {
            foreach (var m in motes)
                if (m.Renderer != null) m.Renderer.gameObject.SetActive(show);
        }

        private static void Hide(SpriteRenderer renderer)
        {
            if (renderer != null) renderer.gameObject.SetActive(false);
        }

        // Capa que cubre la pantalla, debajo de los botones del juego
        private static void Overlay(ref SpriteRenderer layer, Sprite sprite, float alpha, Color color)
        {
            var hud = HudManager.Instance;
            var cam = Camera.main;
            if (alpha <= 0f || hud == null || hud.FullScreen == null || cam == null) { Hide(layer); return; }
            var full = hud.FullScreen;
            if (layer == null)
            {
                var go = new GameObject("ZombieOverlay");
                go.layer = full.gameObject.layer;
                go.transform.SetParent(full.transform.parent, false);
                layer = go.AddComponent<SpriteRenderer>();
                layer.sprite = sprite;
                layer.sortingLayerID = full.sortingLayerID;
                layer.sortingOrder = full.sortingOrder;
            }
            float height = cam.orthographicSize * 2f;
            Vector3 center = cam.transform.position;
            layer.transform.position = new Vector3(center.x, center.y, full.transform.position.z);
            layer.transform.localScale = new Vector3(height * cam.aspect, height, 1f);
            color.a = alpha;
            layer.color = color;
            layer.gameObject.SetActive(true);
        }

        // Sprite blanco de 1x1 unidades; "alpha" recibe coordenadas de -1 a 1
        private static Sprite MakeSprite(int size, System.Func<float, float, float> alpha)
        {
            var texture = new Texture2D(size, size) { hideFlags = HideFlags.HideAndDontSave };
            texture.wrapMode = TextureWrapMode.Clamp;
            float half = (size - 1) / 2f;
            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha((x - half) / half, (y - half) / half)));
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
    }

    // Inmersión local: niebla baja, vaho al respirar y sangre en la lente. Cada uno se apaga en Gráficos.
    internal static class Immersion
    {
        private const int GreenColor = 2;
        private const int FogCount = 18;
        private const float PuffLife = 1.2f, LensLife = 7f, LensRange = 2.5f;

        private class Fog { public SpriteRenderer Renderer; public Vector2 Position; public float Speed, Size, Phase; }
        private class Puff { public SpriteRenderer Renderer; public Vector3 From; public float Side, Age; }
        private class Breather { public float Next, LastX, Side = 1f; }
        private class Blot { public SpriteRenderer Renderer; public Vector2 Spot; public float Size, Age; }

        private static readonly List<Fog> Fogs = new();
        private static readonly List<Puff> Puffs = new();
        private static readonly List<Blot> Blots = new();
        private static readonly Dictionary<byte, Breather> Breathers = new();
        private static readonly Dictionary<byte, int> States = new();   // 0 policía, 1 zombie, 2 muerto
        private static Sprite soft;

        public static void Tick()
        {
            var cam = Camera.main;
            var hud = HudManager.Instance;
            var me = PlayerControl.LocalPlayer;
            if (!Hud.InRound) States.Clear();
            bool on = Plugin.LocalEffects.Value && Hud.InRound && ShipStatus.Instance != null && cam != null &&
                hud != null && hud.FullScreen != null && me != null && me.Data != null;
            if (!on) { Clear(); return; }

            if (soft == null) soft = MakeSoft();
            float height = cam.orthographicSize * 2f, width = height * cam.aspect;
            Vector2 center = cam.transform.position;
            float dt = Time.deltaTime;

            FogTick(dt, center, width, height, me.gameObject.layer);
            Players(dt, me);
            PuffTick(dt);
            LensTick(dt, hud.FullScreen, center, width, height);
        }

        // Bancos de niebla que se arrastran a ras de suelo
        private static void FogTick(float dt, Vector2 center, float width, float height, int layer)
        {
            if (!Visuals.Fog.Value || Session.MapId != 2)   // solo en Polus
            {
                foreach (var f in Fogs) Destroy(f.Renderer);
                Fogs.Clear();
                return;
            }
            while (Fogs.Count < FogCount) Fogs.Add(new Fog());

            float areaW = width + 6f, areaH = height + 3f;
            foreach (var f in Fogs)
            {
                if (f.Renderer == null)
                {
                    f.Renderer = Make("ZombieFog", layer);
                    f.Position = center + new Vector2(Random.Range(-areaW, areaW), Random.Range(-areaH, areaH)) / 2f;
                    f.Speed = Random.Range(0.08f, 0.3f);
                    f.Size = Random.Range(3f, 6f);
                    f.Phase = Random.Range(0f, 6.3f);
                }
                f.Position.x += f.Speed * dt;
                f.Position.x = center.x + Mathf.Repeat(f.Position.x - center.x + areaW / 2f, areaW) - areaW / 2f;
                f.Position.y = center.y + Mathf.Repeat(f.Position.y - center.y + areaH / 2f, areaH) - areaH / 2f;

                float breathe = Mathf.Sin(Time.time * 0.5f + f.Phase);
                f.Renderer.gameObject.layer = layer;
                f.Renderer.transform.position = new Vector3(f.Position.x, f.Position.y, -1.5f);
                f.Renderer.transform.localScale = new Vector3(f.Size * (1f + 0.1f * breathe), f.Size * 0.45f, 1f);
                f.Renderer.color = new Color(0.55f, 0.66f, 0.76f, (0.16f + 0.03f * breathe) * Hud.Fade);
            }
        }

        // Vaho de los vivos (los zombies no respiran) y aviso de sangre cercana para la lente
        private static void Players(float dt, PlayerControl me)
        {
            var all = PlayerControl.AllPlayerControls;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var p = all[i];
                if (p == null || p.Data == null || p.Data.Disconnected) continue;
                bool green = p.Data.DefaultOutfit.ColorId == GreenColor;
                int state = p.Data.IsDead ? 2 : green ? 1 : 0;
                Vector3 position = p.transform.position;

                if (States.TryGetValue(p.PlayerId, out int old) && state > old && Visuals.Lens.Value && !me.Data.IsDead &&
                    (p.PlayerId == me.PlayerId || me.Data.DefaultOutfit.ColorId != GreenColor) &&
                    Vector2.Distance(position, me.transform.position) <= LensRange)
                    SplashLens();
                States[p.PlayerId] = state;

                if (!Visuals.Breath.Value || state != 0 || p.inVent || !p.Visible) continue;
                if (!Breathers.TryGetValue(p.PlayerId, out var b))
                    Breathers[p.PlayerId] = b = new Breather { Next = Random.Range(0f, 8f), LastX = position.x };
                if (Mathf.Abs(position.x - b.LastX) > 0.005f) b.Side = Mathf.Sign(position.x - b.LastX);
                b.LastX = position.x;
                b.Next -= dt;
                if (b.Next > 0f) continue;
                b.Next = Random.Range(6f, 9f);
                var puff = new Puff
                {
                    Renderer = Make("ZombieBreath", p.gameObject.layer),
                    From = new Vector3(position.x + b.Side * 0.28f, position.y + 0.12f, position.y / 1000f - 0.01f),
                    Side = b.Side
                };
                Puffs.Add(puff);
            }
        }

        private static void PuffTick(float dt)
        {
            for (int i = Puffs.Count - 1; i >= 0; i--)
            {
                var puff = Puffs[i];
                puff.Age += dt;
                if (puff.Renderer == null || puff.Age >= PuffLife || !Visuals.Breath.Value)
                {
                    Destroy(puff.Renderer);
                    Puffs.RemoveAt(i);
                    continue;
                }
                float t = puff.Age / PuffLife;
                puff.Renderer.transform.position = puff.From + new Vector3(puff.Side * 0.2f * t, 0.15f * t, 0f);
                float size = Mathf.Lerp(0.15f, 0.5f, t);
                puff.Renderer.transform.localScale = new Vector3(size, size * 0.75f, 1f);
                puff.Renderer.color = new Color(0.75f, 0.82f, 0.9f, 0.32f * Mathf.Sin(Mathf.PI * t));
            }
        }

        // Gotas en los bordes de la imagen, para no tapar el centro
        private static void SplashLens()
        {
            for (int i = Random.Range(3, 6); i > 0 && Blots.Count < 14; i--)
            {
                float x = Random.Range(0.25f, 0.47f) * (Random.value < 0.5f ? -1f : 1f);
                Blots.Add(new Blot { Spot = new Vector2(x, Random.Range(-0.45f, 0.4f)), Size = Random.Range(0.07f, 0.17f) });
            }
        }

        private static void LensTick(float dt, SpriteRenderer full, Vector2 center, float width, float height)
        {
            for (int i = Blots.Count - 1; i >= 0; i--)
            {
                var blot = Blots[i];
                blot.Age += dt;
                if (blot.Age >= LensLife || !Visuals.Lens.Value)
                {
                    Destroy(blot.Renderer);
                    Blots.RemoveAt(i);
                    continue;
                }
                if (blot.Renderer == null)
                {
                    blot.Renderer = Make("ZombieLens", full.gameObject.layer);
                    blot.Renderer.sprite = Effects.RandomSplash();
                    blot.Renderer.transform.SetParent(full.transform.parent, false);
                    blot.Renderer.sortingLayerID = full.sortingLayerID;
                    blot.Renderer.sortingOrder = full.sortingOrder + 40;
                }
                // Resbalan un poco por el cristal mientras se borran
                float slide = height * 0.025f * (blot.Age / LensLife);
                blot.Renderer.transform.position = new Vector3(center.x + blot.Spot.x * width,
                    center.y + blot.Spot.y * height - slide, full.transform.position.z - 40f);
                blot.Renderer.transform.localScale = new Vector3(height * blot.Size, height * blot.Size, 1f);
                blot.Renderer.color = new Color(Effects.BloodShade, Effects.BloodShade, Effects.BloodShade, 0.7f * Mathf.Clamp01((LensLife - blot.Age) / 3f));
            }
        }

        private static SpriteRenderer Make(string name, int layer)
        {
            var go = new GameObject(name) { layer = layer };
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = soft;
            renderer.color = Color.clear;
            return renderer;
        }

        private static void Destroy(SpriteRenderer renderer)
        {
            if (renderer != null) Object.Destroy(renderer.gameObject);
        }

        private static void Clear()
        {
            foreach (var f in Fogs) Destroy(f.Renderer);
            foreach (var p in Puffs) Destroy(p.Renderer);
            foreach (var b in Blots) Destroy(b.Renderer);
            Fogs.Clear();
            Puffs.Clear();
            Blots.Clear();
            Breathers.Clear();
        }

        // Mancha blanca difuminada de 1x1 unidades
        private static Sprite MakeSoft()
        {
            const int Size = 64;
            var texture = new Texture2D(Size, Size) { hideFlags = HideFlags.HideAndDontSave };
            texture.wrapMode = TextureWrapMode.Clamp;
            for (int x = 0; x < Size; x++)
                for (int y = 0; y < Size; y++)
                {
                    float dx = (x - 31.5f) / 31.5f, dy = (y - 31.5f) / 31.5f;
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, a * a * (3f - 2f * a)));
                }
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), Size);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
    }

    // Comodidades visuales locales: aura, destello de infección, brillo de maldición y ayuda con F1.
    internal static class Extras
    {
        private const int GreenColor = 2;
        private static readonly Dictionary<byte, SpriteRenderer> Auras = new();
        private static Sprite glow;
        private static SpriteRenderer screen;
        private static SpriteRenderer edges;   // brillo de la maldición en los bordes
        private static Sprite vignette;
        private static float flash, phase;
        private static bool wasZombie, seen, help;

        private static bool IsGreen(PlayerControl p) =>
            Hud.Active &&   // fuera de una ronda zombie, el verde es un color cualquiera
            p != null && p.Data != null && !p.Data.IsDead && p.Data.DefaultOutfit.ColorId == GreenColor;

        public static void Preload()
        {
            if (glow == null) glow = MakeGlow();
            if (vignette == null) vignette = MakeVignette();
        }

        public static void Tick()
        {
            if (Input.GetKeyDown(KeyCode.F1)) help = !help;

            var me = PlayerControl.LocalPlayer;
            bool active = Plugin.LocalEffects.Value && ShipStatus.Instance != null && me != null && me.Data != null;
            if (!active)
            {
                Hide();
                return;
            }

            bool zombie = IsGreen(me);
            if (zombie && !wasZombie && seen) flash = 1f;
            wasZombie = zombie;
            seen = true;

            bool tint = Visuals.Tint.Value;
            TintScreen(tint && zombie, tint ? CurseClock.Progress : -1f);
            // Los infectados no ven auras: les estorban
            UpdateAuras(Visuals.Aura.Value && me.Data.DefaultOutfit.ColorId != GreenColor);
        }

        private static void Hide()
        {
            seen = false;
            wasZombie = false;
            flash = 0f;
            if (screen != null) screen.gameObject.SetActive(false);
            if (edges != null) edges.gameObject.SetActive(false);
            foreach (var aura in Auras.Values)
                if (aura != null) aura.gameObject.SetActive(false);
        }

        // Rojo suave siendo zombie (con destello al transformarte) y brillo en los bordes si estás maldito
        private static void TintScreen(bool zombie, float curse)
        {
            if (HudManager.Instance == null || HudManager.Instance.FullScreen == null) return;
            if (screen == null)
                screen = Object.Instantiate(HudManager.Instance.FullScreen, HudManager.Instance.FullScreen.transform.parent);

            flash = Mathf.Max(0f, flash - Time.deltaTime);
            float alpha = zombie ? 0.055f + 0.35f * flash : 0f;
            float glowAlpha = 0f;
            if (!zombie && curse >= 0f)
            {
                // Late cada vez más fuerte y más rápido
                phase += Time.deltaTime * Mathf.Lerp(2.5f, 9f, curse);
                float beat = 0.5f - 0.5f * Mathf.Cos(phase);
                glowAlpha = beat * Mathf.Lerp(0.12f, 0.4f, curse);
            }
            else phase = 0f;

            screen.gameObject.SetActive(alpha > 0f);
            screen.enabled = true;
            screen.color = new Color(0.85f, 0.05f, 0.05f, alpha);

            DrawEdges(glowAlpha);
        }

        // Sprite propio estirado a toda la pantalla: transparente al centro y rojo en los bordes
        private static void DrawEdges(float alpha)
        {
            var full = HudManager.Instance.FullScreen;
            var cam = Camera.main;
            if (alpha <= 0f || cam == null)
            {
                if (edges != null) edges.gameObject.SetActive(false);
                return;
            }

            if (edges == null)
            {
                if (vignette == null) vignette = MakeVignette();
                var go = new GameObject("CurseEdges");
                go.layer = full.gameObject.layer;
                go.transform.SetParent(full.transform.parent, false);
                edges = go.AddComponent<SpriteRenderer>();
                edges.sprite = vignette;
                edges.sortingLayerID = full.sortingLayerID;
                edges.sortingOrder = full.sortingOrder;
            }

            // El sprite mide 1x1: se escala a lo que ve la cámara en cada cuadro
            float height = cam.orthographicSize * 2f;
            Vector3 center = cam.transform.position;
            edges.transform.position = new Vector3(center.x, center.y, full.transform.position.z);
            edges.transform.localScale = new Vector3(height * cam.aspect, height, 1f);
            edges.color = new Color(0.9f, 0.03f, 0.03f, alpha);
            edges.gameObject.SetActive(true);
        }

        private static Sprite MakeVignette()
        {
            const int Size = 128;
            const float Inner = 0.65f;   // más alto = franja roja más delgada
            var texture = new Texture2D(Size, Size) { hideFlags = HideFlags.HideAndDontSave };
            texture.wrapMode = TextureWrapMode.Clamp;
            float half = (Size - 1) / 2f;
            for (int x = 0; x < Size; x++)
                for (int y = 0; y < Size; y++)
                {
                    float dx = (x - half) / half, dy = (y - half) / half;
                    // Rectángulo redondeado, para que siga la forma de la pantalla
                    float r = Mathf.Pow(dx * dx * dx * dx + dy * dy * dy * dy, 0.25f);
                    float a = Mathf.Clamp01((r - Inner) / (1f - Inner));
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, a * a * (3f - 2f * a)));
                }
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), Size);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        private static void UpdateAuras(bool viewerIsHealthy)
        {
            // Se apagan todas primero: así no queda el aura de quien se desconectó
            foreach (var old in Auras.Values)
                if (old != null) old.gameObject.SetActive(false);

            var all = PlayerControl.AllPlayerControls;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var p = all[i];
                bool show = viewerIsHealthy && IsGreen(p) && !p.Data.Disconnected && !p.inVent && p.Visible;
                if (!show) continue;
                Auras.TryGetValue(p.PlayerId, out var aura);

                if (aura == null)
                {
                    if (glow == null) glow = MakeGlow();
                    var go = new GameObject("ZombieAura");
                    go.layer = p.gameObject.layer;   // las sombras la tapan igual que al personaje
                    aura = go.AddComponent<SpriteRenderer>();
                    aura.sprite = glow;
                    Auras[p.PlayerId] = aura;
                }

                aura.gameObject.SetActive(true);
                Vector3 pos = p.transform.position;
                aura.transform.position = new Vector3(pos.x, pos.y - 0.2f, pos.y / 1000f + 0.001f);
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 3f);
                aura.color = new Color(1f, 0.12f, 0.12f, 0.12f + 0.12f * pulse);   // rojo tenue
            }
        }

        private static Sprite MakeGlow()
        {
            const int Size = 64;
            var texture = new Texture2D(Size, Size) { hideFlags = HideFlags.HideAndDontSave };
            for (int x = 0; x < Size; x++)
                for (int y = 0; y < Size; y++)
                {
                    float dx = (x - 31.5f) / 31.5f, dy = (y - 31.5f) / 31.5f;
                    float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), Size / 1.2f);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        // Panel de ayuda (F1)
        public static void DrawHelp()
        {
            if (!help) return;
            var me = PlayerControl.LocalPlayer;
            string state = ShipStatus.Instance == null || me == null
                ? L.T("Espera a que el anfitrión inicie la partida.")
                : IsGreen(me) ? L.T("Eres zombie: acércate a un policía para contagiarlo.")
                : L.T("Eres policía: evita a los zombies y cumple el objetivo.");

            var box = new Rect(Screen.width / 2f - 210, 60, 420, 112);
            // Mismo estilo que el menú, con fondo más opaco para leer sobre la nieve
            var oldBackground = GUI.backgroundColor;
            Theme.Apply();
            GUI.backgroundColor = new Color(0.47f, 0.48f, 0.46f);
            GUI.Box(box, "");
            GUI.Box(box, L.T("AYUDA (F1 para cerrar)"));
            GUI.Label(new Rect(box.x + 12, box.y + 30, 396, 40), state);
            GUI.Label(new Rect(box.x + 12, box.y + 72, 396, 36),
                L.T("Verde: zombie. Gris: Capitán. Blanco: Científico."));
            Theme.Restore();
            GUI.backgroundColor = oldBackground;
        }
    }

    // Filtro VHS suave con luz de grabación: solo en tu pantalla, se activa en la pestaña Gráficos.
    internal static class Vhs
    {
        private const int GreenColor = 2;
        public static ConfigEntry<bool> Enabled;

        private static SpriteRenderer lines, grain, band, dot;
        private static Sprite lineSprite, bandSprite, dotSprite;
        private static Sprite[] noise;
        private static int lineRows;

        // Estampa de body-cam: fecha y hora inventadas que avanzan durante la ronda
        private static bool stamped, filming;
        private static DateTime startDate;
        private static float startTime;

        public static void Init(ConfigFile config) =>
            Enabled = config.Bind("Apariencia", "FiltroVHS", true, "Filtro VHS con luz de grabación (solo en tu pantalla)");

        public static void Tick()
        {
            filming = false;
            if (!Hud.InRound) stamped = false;
            else if (!stamped) NewStamp();

            var cam = Camera.main;
            var hud = HudManager.Instance;
            var me = PlayerControl.LocalPlayer;
            bool on = Plugin.LocalEffects.Value && Enabled.Value && Hud.InRound && ShipStatus.Instance != null &&
                cam != null && hud != null && hud.FullScreen != null && me != null && me.Data != null;
            if (!on)
            {
                Hide(lines); Hide(grain); Hide(band); Hide(dot);
                return;
            }

            Preload();
            var full = hud.FullScreen;
            float height = cam.orthographicSize * 2f, width = height * cam.aspect;
            Vector2 center = cam.transform.position;

            // Líneas de barrido: una fila oscura de cada dos, ajustada a la resolución
            int rows = Mathf.Max(64, Screen.height / 2);
            if (lineSprite == null || rows != lineRows)
            {
                if (lineSprite != null) { Object.Destroy(lineSprite.texture); Object.Destroy(lineSprite); }
                lineRows = rows;
                lineSprite = MakeSprite(4, rows, (x, y) => y % 2 == 0 ? 1f : 0f, FilterMode.Point);
            }
            Draw(ref lines, full, lineSprite, center, width, height, new Color(0f, 0f, 0f, 0.08f * Hud.Fade), 0);

            // Grano: tres dibujos de ruido que se van alternando
            var frame = noise[(int)(Time.time * 12f) % noise.Length];
            Draw(ref grain, full, frame, center, width, height, new Color(1f, 1f, 1f, 0.02f * Hud.Fade), 0);

            // Franja de seguimiento que baja despacio
            float travel = Mathf.Repeat(Time.time / 7f, 1f);
            var at = new Vector2(center.x, center.y + height * (0.6f - 1.2f * travel));
            Draw(ref band, full, bandSprite, at, width, height * 0.12f, new Color(0.6f, 0.7f, 0.8f, 0.03f * Hud.Fade), 0);

            // Luz de grabación: solo mientras no seas zombie
            if (me.Data.DefaultOutfit.ColorId == GreenColor) { Hide(dot); return; }
            filming = !me.Data.IsDead;
            float blink = Mathf.Clamp01(0.5f + 1.5f * Mathf.Sin(Time.time * Mathf.PI * 1.2f));
            float size = height * 0.035f;
            var corner = new Vector2(center.x - width / 2f + size * 1.2f, center.y + height / 2f - size * 1.2f);
            Draw(ref dot, full, dotSprite, corner, size, size, new Color(0.79f, 0.38f, 0.35f, 0.9f * blink * Hud.Fade), 50);
        }

        // Cada ronda ocurre una noche distinta
        private static void NewStamp()
        {
            stamped = true;
            startTime = Time.time;
            var rng = new System.Random();
            startDate = new DateTime(2038, 1, 1).AddDays(rng.Next(365)).AddHours(21).AddSeconds(rng.Next(7 * 3600));
        }

        // Texto a la derecha del punto rojo (se llama desde OnGUI)
        public static void DrawStamp()
        {
            if (!filming || Menu.Visible || Evacuation.Covering) return;

            float elapsed = Time.time - startTime;
            var now = startDate.AddSeconds(elapsed);
            string[] days = { "DOM", "LUN", "MAR", "MIÉ", "JUE", "VIE", "SÁB" };
            var rec = TimeSpan.FromSeconds(elapsed);
            string first = $"REC {rec.Minutes:00}:{rec.Seconds:00}   {L.T(days[(int)now.DayOfWeek])} " +
                now.ToString("dd'/'MM'/'yyyy  HH':'mm':'ss", CultureInfo.InvariantCulture);

            float dotSize = Screen.height * 0.035f;
            int font = Mathf.Max(12, Mathf.RoundToInt(Screen.height * 0.02f));
            float left = dotSize * 2f, top = dotSize * 1.2f - font * 0.75f;
            var color = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, Hud.Fade);
            Line(left, top, font, first);
            GUI.color = color;
        }

        private static void Line(float left, float top, int font, string text)
        {
            var old = GUI.contentColor;
            GUI.contentColor = Color.white;
            var area = new Rect(left, top, font * 30f, font * 2f);
            GUI.Label(new Rect(area.x + 1f, area.y + 1f, area.width, area.height),
                $"<size={font}><b><color=#000000>{text}</color></b></size>");
            GUI.Label(area, $"<size={font}><b><color={Palette.Text}>{text}</color></b></size>");
            GUI.contentColor = old;
        }

        private static void Draw(ref SpriteRenderer layer, SpriteRenderer full, Sprite sprite,
            Vector2 position, float width, float height, Color color, int above)
        {
            if (layer == null)
            {
                var go = new GameObject("VhsLayer") { layer = full.gameObject.layer };
                go.transform.SetParent(full.transform.parent, false);
                layer = go.AddComponent<SpriteRenderer>();
                layer.sortingLayerID = full.sortingLayerID;
                layer.sortingOrder = full.sortingOrder + above;
            }
            layer.sprite = sprite;
            // La luz va un poco más cerca de la cámara para que no la tape la lista de tareas
            layer.transform.position = new Vector3(position.x, position.y, full.transform.position.z - above);
            var unit = sprite.bounds.size;
            layer.transform.localScale = new Vector3(width / unit.x, height / unit.y, 1f);
            layer.color = color;
            layer.gameObject.SetActive(true);
        }

        private static void Hide(SpriteRenderer renderer)
        {
            if (renderer != null) renderer.gameObject.SetActive(false);
        }

        private static void Preload()
        {
            if (noise == null || noise[0] == null)
            {
                var rng = new System.Random(7);
                noise = new Sprite[3];
                for (int i = 0; i < noise.Length; i++)
                    noise[i] = MakeSprite(256, 144, (x, y) => (float)rng.NextDouble(), FilterMode.Point);
            }
            if (bandSprite == null)
                bandSprite = MakeSprite(4, 32, (x, y) => Mathf.Sin(Mathf.PI * y / 31f), FilterMode.Bilinear);
            if (dotSprite == null)
                dotSprite = MakeSprite(32, 32, (x, y) =>
                    Mathf.Clamp01(15.5f - Mathf.Sqrt((x - 15.5f) * (x - 15.5f) + (y - 15.5f) * (y - 15.5f))),
                    FilterMode.Bilinear);
        }

        private static Sprite MakeSprite(int width, int height, System.Func<int, int, float> alpha, FilterMode filter)
        {
            var texture = new Texture2D(width, height) { hideFlags = HideFlags.HideAndDontSave };
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = filter;
            for (int x = 0; x < width; x++)
                for (int y = 0; y < height; y++)
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha(x, y)));
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), height);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
    }

    // Cuchillo que aparece sobre quien se convierte en Capitán: solo lo ven los clientes con el mod.
    internal static class KnifePop
    {
        private const int Blue = 1, Gray = 15;
        private const float Duration = 3.5f, AppearTime = 0.45f, FadeTime = 0.7f;
        private const float Height = 0.75f;   // alto del cuchillo (un personaje mide cerca de 1)
        private const float Above = 1.3f;     // a qué altura flota, por encima del nombre

        private class Pop { public SpriteRenderer Renderer; public float Age; }

        private static readonly Dictionary<byte, Pop> Pops = new();
        private static readonly Dictionary<byte, int> Colors = new();
        private static Sprite sprite;
        private static bool failed;

        public static void Tick()
        {
            if (!Plugin.LocalEffects.Value || !Hud.InRound || ShipStatus.Instance == null)
            {
                Clear();
                return;
            }
            Preload();   // al empezar la ronda, para no causar un tirón después
            if (sprite == null) return;

            var all = PlayerControl.AllPlayerControls;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var p = all[i];
                if (p == null || p.Data == null) continue;
                byte id = p.PlayerId;
                int color = p.Data.DefaultOutfit.ColorId;
                // Solo cuenta pasar de policía (azul) a Capitán (gris)
                if (Colors.TryGetValue(id, out int old) && old == Blue && color == Gray && !p.Data.IsDead) Show(p);
                Colors[id] = color;

                if (!Pops.TryGetValue(id, out var pop)) continue;
                pop.Age += Time.deltaTime;
                if (pop.Renderer == null || pop.Age >= Duration || p.Data.IsDead || color != Gray)
                {
                    Remove(id);
                    continue;
                }
                Animate(p, pop);
            }
        }

        private static void Show(PlayerControl p)
        {
            Remove(p.PlayerId);
            var go = new GameObject("ZombieKnife") { layer = p.gameObject.layer };   // las sombras lo ocultan
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = Color.clear;
            go.transform.position = p.transform.position + new Vector3(0f, Above * 0.5f, 0f);
            Pops[p.PlayerId] = new Pop { Renderer = renderer };
        }

        private static void Animate(PlayerControl p, Pop pop)
        {
            // Aparece creciendo con un pequeño rebote y un giro
            float t = Mathf.Clamp01(pop.Age / AppearTime);
            float back = t - 1f;
            float grow = 1f + 2.7f * back * back * back + 1.7f * back * back;
            float fade = Mathf.Clamp01((Duration - pop.Age) / FadeTime);

            var body = pop.Renderer.transform;
            Vector3 feet = p.transform.position;
            float bob = Mathf.Sin(pop.Age * 4f) * 0.05f;
            float rise = (1f - fade) * 0.3f;   // sube un poco mientras se desvanece
            // Sigue al jugador con un leve retraso
            Vector3 goal = new(feet.x, feet.y + Above + bob + rise, -1.2f);
            Vector3 next = Vector3.Lerp(body.position, goal, 1f - Mathf.Exp(-14f * Time.deltaTime));
            next.z = goal.z;
            body.position = next;

            float size = Height * grow;
            body.localScale = new Vector3(size, size, 1f);
            body.localRotation = Quaternion.Euler(0f, 0f, (1f - t) * 120f + Mathf.Sin(pop.Age * 3f) * 6f);

            // Tu cuchillo va por delante de la niebla; el de los demás sigue tapado por las sombras
            var hud = HudManager.Instance;
            var map = MapBehaviour.Instance;
            bool front = p.AmOwner && hud != null && hud.FullScreen != null && p.CanMove &&
                (map == null || !map.IsOpen) && !Menu.Visible && !Evacuation.Covering;
            var renderer = pop.Renderer;
            renderer.gameObject.layer = front ? hud.FullScreen.gameObject.layer : p.gameObject.layer;
            renderer.sortingLayerID = front ? hud.FullScreen.sortingLayerID : 0;
            renderer.sortingOrder = front ? hud.FullScreen.sortingOrder + 1 : 0;
            if (front) body.position = new Vector3(body.position.x, body.position.y, hud.FullScreen.transform.position.z - 1f);

            bool visible = p.Visible && !p.inVent;
            pop.Renderer.color = new Color(1f, 1f, 1f, visible ? Mathf.Min(t * 2f, fade) : 0f);
        }

        // Knife.png va dentro de la DLL
        private static void Preload()
        {
            if (sprite != null || failed) return;
            byte[] png;
            using (var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("knife.png"))
            {
                if (source == null)
                {
                    failed = true;
                    Plugin.Logger.LogError("Cuchillo: la DLL no trae knife.png. Revisa el .csproj y Knife.png.");
                    return;
                }
                using var memory = new MemoryStream();
                source.CopyTo(memory);
                png = memory.ToArray();
            }
            var texture = new Texture2D(2, 2) { hideFlags = HideFlags.HideAndDontSave };
            ImageConversion.LoadImage(texture, png);
            texture.wrapMode = TextureWrapMode.Clamp;
            // Mide 1 unidad de alto; el tamaño final se da con la escala
            sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                new Vector2(0.5f, 0.5f), texture.height);
            sprite.hideFlags = HideFlags.HideAndDontSave;
        }

        private static void Remove(byte id)
        {
            if (Pops.Remove(id, out var pop) && pop.Renderer != null) Object.Destroy(pop.Renderer.gameObject);
        }

        private static void Clear()
        {
            foreach (var pop in Pops.Values)
                if (pop.Renderer != null) Object.Destroy(pop.Renderer.gameObject);
            Pops.Clear();
            Colors.Clear();
        }
    }
}
