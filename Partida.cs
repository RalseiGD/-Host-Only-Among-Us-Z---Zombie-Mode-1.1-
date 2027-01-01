// Campaña, reloj de la maldición y evacuación.
using AmongUs.Data;
using BepInEx.Configuration;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.RegularExpressions;
using System;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace ZombieInfectionMod
{
    // Campaña de tres capítulos: conserva los ajustes del anfitrión y solo cambia cómo se gana.
    internal static class Campaign
    {
        private static ConfigEntry<bool> enabled;
        private static ConfigEntry<int> chapter, police, zombies;

        private static readonly string[] Maps = { "Skeld", "Polus", "MIRA HQ" };

        public static void Init(ConfigFile config)
        {
            enabled = config.Bind("Campaign", "Enabled", false);
            chapter = config.Bind("Campaign", "Chapter", 0);
            police = config.Bind("Campaign", "PoliceWins", 0);
            zombies = config.Bind("Campaign", "ZombieWins", 0);
        }

        public static bool Enabled { get => enabled.Value; set { if (enabled.Value != value) enabled.Value = value; } }
        public static int Chapter => chapter.Value;
        private static bool Finished => chapter.Value >= Maps.Length;

        private static bool RightMap
        {
            get
            {
                int map = Session.MapId;
                return chapter.Value == 0 ? map == 0 || map == 3 : chapter.Value == 1 ? map == 2 : map == 1;
            }
        }

        // Solo cuenta si está activada, sin terminar y en el mapa del capítulo
        public static bool Playing => Enabled && !Finished && chapter.Value >= 0 && RightMap;

        public static void Restart()
        {
            chapter.Value = 0;
            police.Value = 0;
            zombies.Value = 0;
        }

        public static string Status()
        {
            if (!Enabled) return L.T("3 capítulos: Skeld, Polus y MIRA HQ.");
            if (Finished) return L.T("Campaña terminada: policías {0}, zombies {1}.", police.Value, zombies.Value);
            return RightMap
                ? L.T("Capítulo {0}/3: {1}.", chapter.Value + 1, Maps[chapter.Value])
                : L.T("Capítulo {0}/3: cambia el mapa a {1}.", chapter.Value + 1, Maps[chapter.Value]);
        }

        public static IEnumerable<string> Rules()
        {
            if (chapter.Value == 0)
            {
                yield return L.T("CAPÍTULO 1, EL BROTE: el virus escapó en la nave.");
                yield return L.T("Policías: queden al menos uno sano hasta que acabe el tiempo.");
            }
            else if (chapter.Value == 1)
            {
                yield return L.T("CAPÍTULO 2, EVACUACIÓN: el brote llegó a Polus.");
                yield return L.T("Policías: estén en el Dropship cuando acabe el tiempo.");
            }
            else
            {
                yield return L.T("CAPÍTULO 3, LA CURA: la respuesta está en MIRA HQ.");
                foreach (var line in CureRules()) yield return line;
            }
        }

        // Reglas del modo cura, con o sin campaña
        public static IEnumerable<string> CureRules()
        {
            yield return L.T("Quédate {0:0}s en Área Médica para obtener la cura.", Settings.CureWait);
            yield return L.T("Acércate a un zombie para curarlo. La cura recarga {0:0}s.", Settings.CureRecharge);
            yield return L.T("Con la cura lista no te infectan. Recargando, sí.");
            yield return L.T("Policías ganan si no queda ningún zombie.");
        }

        // Guarda el ganador, avanza y devuelve el mensaje para el chat
        public static string Record(bool zombiesWin)
        {
            if (zombiesWin) zombies.Value++; else police.Value++;
            chapter.Value++;
            if (!Finished)
                return L.T("Policías {0}, zombies {1}. Sigue: {2}.", police.Value, zombies.Value, Maps[chapter.Value]);
            return police.Value > zombies.Value
                ? L.T("FIN: la humanidad se salva. Policías {0}, zombies {1}.", police.Value, zombies.Value)
                : L.T("FIN: la infección triunfa. Policías {0}, zombies {1}.", police.Value, zombies.Value);
        }
    }

    // Avance de tu propia maldición, compartido por el brillo de los bordes y el latido.
    internal static class CurseClock
    {
        private const int GreenColor = 2;

        // Se deduce del aviso propio "[Infectado 25s]", en cualquiera de los idiomas
        private static readonly Regex Notice =
            new(@"^\[.*?(?:Infectado|Infected|Infecté|Infetto) (\d+)s", RegexOptions.Compiled);
        private static int mark;
        private static float total, left;

        // De 0 a 1; -1 si no estás maldito
        public static float Progress { get; private set; } = -1f;

        // Una vez por cuadro, para que la cuenta no avance dos veces
        public static void Tick()
        {
            var me = PlayerControl.LocalPlayer;
            Match match = null;
            if (ShipStatus.Instance != null && me != null && me.Data != null && !me.Data.IsDead &&
                me.Data.DefaultOutfit.ColorId != GreenColor)
                match = Notice.Match(me.Data.PlayerName ?? "");

            if (match == null || !match.Success)
            {
                mark = 0;
                Progress = -1f;
                return;
            }

            // El aviso cambia cada 5 s: con cada número nuevo se sincroniza y entre medio se cuenta aquí
            int now = int.Parse(match.Groups[1].Value);
            if (mark == 0) total = now;
            if (now != mark) { mark = now; left = now; }
            else
                left = Mathf.Max(0f, left - Time.deltaTime);
            Progress = Mathf.Clamp01(1f - left / total);
        }
    }

    // Rescate en helicóptero: se oye llegar, sombra, reflector, temblor y corte a negro.
    // Lo ve y lo oye quien tenga el mod.
    internal static class Evacuation
    {
        public const float Length = 6.2f;   // lo que espera el anfitrión antes de cerrar la partida
        private const string Start = "<size=0>✈", End = "</size>";

        // Segundos de cada momento de la secuencia
        private const float ShadowAt = 0.9f, LightAt = 1.4f, WindAt = 2f, CutAt = 3.7f, TextAt = 4.1f;
        private const float Shake = 0.035f;     // temblor de cámara; 0 para quitarlo
        // Reflector: así sigue a quien se evacúa
        private const float Follow = 9f;         // más alto = lo alcanza antes
        private const float Damping = 4.2f;      // más bajo = se pasa y corrige más
        private const float LightWidth = 3.6f;   // ancho del círculo de luz
        private const float RotorVolume = 0.6f;  // volumen máximo del helicóptero
        private const float Approach = 60f;      // segundos antes del final en que empieza a oírse
        private const float ArriveAt = 10f;      // segundos restantes en que ya está sobre el Dropship
        private const float ComesFrom = 25f;     // a qué distancia, a la derecha del Dropship, aparece
        private const float FullRange = 3f, FarRange = 30f;   // volumen completo / volumen mínimo
        private const float FarVolume = 0.2f;    // lo que se oye estando muy lejos; 0 = nada
        private const float PanRange = 8f;       // distancia lateral con la que suena casi solo de un lado
        private const float MaxPan = 0.9f;
        private const float BlinkPeriod = 0.45f;
        private const int Blinks = 3;            // parpadeos del mensaje antes de quedar fijo


        private static Sprite soft, hole, white, pool, cone;
        private static Vector2 spot, spotSpeed, pilot;   // foco, su velocidad y desde dónde alumbra
        private static PlayerControl target;
        private static SpriteRenderer shadow, light, beam, dark, black, lineTop, lineBottom, glow;
        private static Vector2 center, shake;
        private static AudioClip rotorClip;
        private static AudioSource rotor;
        private static bool rotorTried, seen;
        private static float level, reach = 1f, pan;   // fuerza por tiempo, por distancia y lado
        private static float time = -1f;

        // Cuándo se quita la escena. En una partida real se mantiene en negro hasta que llega la pantalla
        // final (ahí desaparece la nave); el margen es solo por si no llegara. En Freeplay se quita sola
        private static float SceneEnd => Session.IsFreeplay ? Length + 0.6f : Length + 8f;

        // Disparos desde el helicóptero
        private const float ShotVolume = 1f;       // Disparo.wav ya viene con el volumen preparado
        private const float TracerFor = 0.11f;     // cuánto se ve la traza
        private class Bullet { public SpriteRenderer Tracer; public float Age; }
        private static readonly List<Bullet> bullets = new();
        private static AudioClip shotClip;
        private static AudioSource gun;
        private static bool shotTried;

        // Mientras la imagen está cortada a negro, el panel y la fecha se ocultan
        public static bool Covering => (time >= CutAt && time < SceneEnd) || Defeat.Covering;

        private static float runningUntil = -1f;
        // La escena está en curso, se vea o no en esta pantalla
        public static bool Running => ShipStatus.Instance != null && Time.time < runningUntil;

        public static string Signal(List<byte> ids) => Start + string.Join(",", ids) + End;

        public static void Play(List<byte> ids)
        {
            Clear();
            seen = true;
            runningUntil = Time.time + Length + 1f;
            var me = PlayerControl.LocalPlayer;
            Hud.Notice(me != null && ids.Contains(me.PlayerId) ? L.T("¡Fuiste evacuado!") : L.T("¡Evacuación completada!"));
            if (!Plugin.LocalEffects.Value || me == null) return;

            // La escena se arma en el centro del grupo evacuado
            Vector2 sum = Vector2.zero;
            int count = 0;
            var all = PlayerControl.AllPlayerControls;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var p = all[i];
                if (p == null || p.Data == null || !ids.Contains(p.PlayerId)) continue;
                sum += p.GetTruePosition();
                count++;
                if (target == null || p.PlayerId == me.PlayerId) target = p;   // tú, si te evacuaron
            }
            center = count > 0 ? sum / count : me.GetTruePosition();

            Preload();
            time = 0f;
            int layer = me.gameObject.layer;
            shadow = Make(soft, layer);
            beam = Make(cone, layer);
            light = Make(pool, layer);
            dark = Make(hole, layer);
            glow = Make(soft, layer);
            spot = pilot = center + new Vector2(-6f, 2.5f);   // entra desde un lado
            spotSpeed = Vector2.zero;
        }

        public static void Tick()
        {
            if (ShipStatus.Instance == null) { Clear(); StopRotor(); seen = false; return; }
            if (!Session.IsHost && !seen) Listen();
            Sound();
            if (time < 0f) return;
            time += Time.deltaTime;

            Ship();
            Bullets();
            ShakeCamera();
            Cut();
            if (time >= SceneEnd) Clear();
        }

        // Un zombie acaba de caer durante la escena: estela desde el helicóptero y estampido
        public static void Shot(PlayerControl zombie)
        {
            if (time < 0f || time >= CutAt || zombie == null || !Plugin.LocalEffects.Value) return;
            Preload();
            Vector2 hit = (Vector2)zombie.transform.position;
            Vector2 origin = new Vector2(pilot.x - 2f, pilot.y + 7f);   // el mismo punto del que sale el reflector
            Vector2 ray = origin - hit;
            Vector2 middle = hit + ray * 0.5f;
            int layer = zombie.gameObject.layer;
            var bullet = new Bullet { Tracer = Make(white, layer) };
            Set(bullet.Tracer, new Vector3(middle.x, middle.y, -6f), new Vector2(0.03f, ray.magnitude), Color.clear);
            bullet.Tracer.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(ray.y, ray.x) * Mathf.Rad2Deg - 90f);
            bullets.Add(bullet);
            Bang();
        }

        private static void Bullets()
        {
            for (int i = bullets.Count - 1; i >= 0; i--)
            {
                var bullet = bullets[i];
                // Se pinta antes de sumar el tiempo: se ve al menos un cuadro aunque haya un tirón
                float trace = Mathf.Clamp01(1f - bullet.Age / TracerFor);
                if (bullet.Tracer != null) bullet.Tracer.color = new Color(1f, 0.93f, 0.65f, trace);
                if (trace <= 0f)
                {
                    Destroy(bullet.Tracer);
                    bullets.RemoveAt(i);
                    continue;
                }
                bullet.Age += Time.deltaTime;
            }
        }

        private static void Bang()
        {
            if (!shotTried) { shotTried = true; shotClip = Chasquido.Load("shot.wav", "ZombieShot", "Disparo.wav"); }
            if (shotClip == null) return;
            if (gun == null)
            {
                gun = new GameObject("ZombieGun").AddComponent<AudioSource>();
                gun.spatialBlend = 0f;
            }
            Priority.Duck(0.6f);   // el resto baja para que el disparo destaque
            gun.pitch = Random.Range(0.95f, 1.05f);   // que no suenen calcados
            gun.PlayOneShot(shotClip, Mathf.Clamp01(ModVolume.Sfx) * ShotVolume);
        }

        // No se ve la nave: se intuye por su sombra y su reflector
        private static void Ship()
        {
            float pass = Mathf.Clamp01((time - ShadowAt) / 1.7f);
            Set(shadow, new Vector3(center.x + Mathf.Lerp(-11f, 2f, pass), center.y + Mathf.Lerp(5f, 0f, pass), -2.8f),
                new Vector2(9f, 5f), new Color(0f, 0f, 0f, 0.6f * Mathf.Sin(Mathf.PI * pass)));

            Spotlight();
        }

        // El foco persigue con inercia, como lo movería una persona: llega tarde, se pasa y corrige
        private static void Spotlight()
        {
            float on = Mathf.Clamp01((time - LightAt) / 0.5f);
            if (on <= 0f) return;

            Vector2 goal = center;
            if (target != null) goal = target.transform.position;
            goal += new Vector2(Mathf.PerlinNoise(time * 1.4f, 7f) - 0.5f, Mathf.PerlinNoise(9f, time * 1.4f) - 0.5f) * 0.5f;
            float dt = Mathf.Min(Time.deltaTime, 0.05f);   // un tirón del juego no lo dispara lejos
            spotSpeed += (goal - spot) * (Follow * dt) - spotSpeed * (Damping * dt);
            spot += spotSpeed * dt;
            // El helicóptero se mueve más lento que el foco, así el haz se inclina al seguirte
            pilot = Vector2.Lerp(pilot, spot, 1f - Mathf.Exp(-1.2f * dt));

            float unsteady = 0.94f + 0.06f * Mathf.PerlinNoise(time * 5f, 4f);
            var size = new Vector2(LightWidth, LightWidth * 0.8f);
            Set(dark, new Vector3(spot.x, spot.y, -3.1f), size * (40f / 3.6f), new Color(0f, 0.01f, 0.03f, 0.7f * on));
            // La mancha de luz va en el suelo, DETRÁS de los personajes: los rodea sin taparlos
            Set(light, new Vector3(spot.x, spot.y, spot.y / 1000f + 0.004f), size,
                new Color(0.93f, 0.97f, 1f, 0.3f * on * unsteady));

            // La misma luz, suave, POR ENCIMA de los personajes: así los baña en vez de recortarlos
            Set(glow, new Vector3(spot.x, spot.y + 0.15f, -3.04f), size * 0.95f,
                new Color(0.92f, 0.96f, 1f, 0.14f * on * unsteady));

            var origin = new Vector2(pilot.x - 2f, pilot.y + 7f);
            Vector2 ray = origin - spot;
            Vector2 middle = spot + ray * 0.5f;
            Set(beam, new Vector3(middle.x, middle.y, -3.05f), new Vector2(LightWidth * 0.85f, ray.magnitude),
                new Color(0.92f, 0.96f, 1f, 0.06f * on * unsteady));
            if (beam != null) beam.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(ray.y, ray.x) * Mathf.Rad2Deg - 90f);
        }

        private static void ShakeCamera()
        {
            var cam = Camera.main;
            if (cam == null) return;
            float power = Mathf.Clamp01((time - WindAt) / 0.8f) * (time < CutAt ? 1f : 0f) * Shake;
            var next = new Vector2(Mathf.PerlinNoise(time * 22f, 1f) - 0.5f, Mathf.PerlinNoise(2f, time * 22f) - 0.5f) * (power * 2f);
            Vector3 position = cam.transform.position;
            position.x += next.x - shake.x;
            position.y += next.y - shake.y;
            cam.transform.position = position;
            shake = next;
        }

        // Fundido a negro, por encima del panel y de la luz de grabación
        private static void Cut()
        {
            var hud = HudManager.Instance;
            var cam = Camera.main;
            if (hud == null || hud.FullScreen == null || cam == null) return;
            var full = hud.FullScreen;
            if (black == null)
            {
                black = Make(white, full.gameObject.layer);
                black.transform.SetParent(full.transform.parent, false);
                black.sortingLayerID = full.sortingLayerID;
                black.sortingOrder = full.sortingOrder + 60;
            }
            float alpha = Mathf.Clamp01((time - CutAt) / 0.45f) * (1f - Mathf.Clamp01((time - (SceneEnd - 0.6f)) / 0.6f));
            float height = cam.orthographicSize * 2f;
            Vector3 middle = cam.transform.position;
            Set(black, new Vector3(middle.x, middle.y, full.transform.position.z - 60f),
                new Vector2(height * cam.aspect * 1.1f, height * 1.1f), new Color(0f, 0f, 0f, alpha));
            Lines(cam, full);
        }

        // Mensaje completo en el centro de la pantalla; parpadea y queda fijo (se llama desde OnGUI)
        public static void Draw()
        {
            if (time < TextAt || time >= SceneEnd || Menu.Visible) return;
            float t = time - TextAt;
            if (t < Blinks * BlinkPeriod && Mathf.Repeat(t, BlinkPeriod) > BlinkPeriod * 0.65f) return;

            string text = string.Join(" ", L.T("EVACUACIÓN CONFIRMADA").ToCharArray());   // letras espaciadas
            int font = FontSize;
            var oldBackground = GUI.backgroundColor;
            var oldContent = GUI.contentColor;
            var oldColor = GUI.color;
            GUI.backgroundColor = new Color(0f, 0f, 0f, 0f);   // caja invisible: solo centra el texto
            GUI.contentColor = Color.white;
            GUI.color = new Color(1f, 1f, 1f, 1f - Mathf.Clamp01((time - (SceneEnd - 0.3f)) / 0.3f));
            // La caja escribe desde arriba: se sube media línea para que el texto quede en el centro exacto
            GUI.Box(new Rect(0f, Screen.height / 2f - font * 0.6f - 3f, Screen.width, font * 2f),
                $"<size={font}><b><color={Palette.Text}>{text}</color></b></size>");
            GUI.backgroundColor = oldBackground;
            GUI.contentColor = oldContent;
            GUI.color = oldColor;
        }

        private static int FontSize => Mathf.Max(15, Screen.height / 36);

        // Dos líneas finas que enmarcan el mensaje
        private static void Lines(Camera cam, SpriteRenderer full)
        {
            if (lineTop == null) lineTop = Line(full);
            if (lineBottom == null) lineBottom = Line(full);
            float alpha = time >= TextAt ? 0.6f * (1f - Mathf.Clamp01((time - (SceneEnd - 0.3f)) / 0.3f)) : 0f;
            float unit = cam.orthographicSize * 2f / Screen.height;
            var size = new Vector2(FontSize * 22f * unit, 2f * unit);
            var color = new Color(0.79f, 0.38f, 0.35f, alpha);
            PlaceLine(lineTop, cam, FontSize * 1.4f * unit, size, color);
            PlaceLine(lineBottom, cam, -FontSize * 1.4f * unit, size, color);
        }

        private static void PlaceLine(SpriteRenderer line, Camera cam, float offset, Vector2 size, Color color)
        {
            if (line.transform.parent != cam.transform) line.transform.SetParent(cam.transform, false);
            line.transform.localPosition = new Vector3(0f, offset, cam.nearClipPlane + 0.5f);
            line.transform.localScale = new Vector3(size.x, size.y, 1f);
            line.color = color;
        }

        private static SpriteRenderer Line(SpriteRenderer full)
        {
            var line = Make(white, full.gameObject.layer);
            line.sortingLayerID = full.sortingLayerID;
            line.sortingOrder = full.sortingOrder + 61;
            return line;
        }

        // El helicóptero: se acerca según se agota el tiempo, llega a tope en el rescate y se aleja
        private static void Sound()
        {
            float target = 0f;
            if (Plugin.LocalEffects.Value)
            {
                if (time >= 0f) target = time < TextAt ? 1f : 0f;
                else if (Session.HelicopterCue && Hud.Active)
                {
                    float near = Mathf.Clamp01(1f - Hud.TimeLeft / Approach);
                    target = Mathf.Lerp(0.04f, 0.8f, near * near);
                }
            }
            level = Mathf.MoveTowards(level, target, Time.deltaTime * (target > level ? 0.8f : 0.7f));
            if (level <= 0f) { StopRotor(); return; }
            Locate(out float wantedReach, out float wantedPan);

            PreloadSound();
            if (rotorClip == null) return;
            if (rotor == null)
            {
                reach = wantedReach;   // al empezar, directo a su sitio
                pan = wantedPan;
                var go = new GameObject("ZombieRotor");
                rotor = go.AddComponent<AudioSource>();
                rotor.clip = rotorClip;
                rotor.loop = true;
                rotor.spatialBlend = 0f;
                rotor.volume = 0f;
                rotor.Play();
            }
            // Suavizado: que no salte si te teletransportas (conductos) o cambia la escena
            reach = Mathf.MoveTowards(reach, wantedReach, Time.deltaTime * 1.5f);
            pan = Mathf.MoveTowards(pan, wantedPan, Time.deltaTime * 2f);
            rotor.panStereo = pan;
            rotor.volume = Mathf.Clamp01(ModVolume.Sfx) * RotorVolume * level * reach * Priority.Background;
        }

        // Dónde está el helicóptero respecto a ti: llega desde la derecha y se posa sobre el Dropship
        private static void Locate(out float volume, out float side)
        {
            volume = reach;   // sin datos, se queda como estaba
            side = pan;
            var me = PlayerControl.LocalPlayer;
            var ship = ShipStatus.Instance;
            if (me == null || ship == null) return;

            Vector2 source = center;   // durante la escena: donde está el grupo evacuado
            if (time < 0f)
            {
                if (!Session.HelicopterCue || !Hud.Active) return;
                float flown = Mathf.InverseLerp(Approach, ArriveAt, Hud.TimeLeft);
                // El Dropship es el punto de aparición inicial de Polus
                source = ship.InitialSpawnCenter + Vector2.right * (ComesFrom * (1f - flown));
            }

            Vector2 offset = source - me.GetTruePosition();
            float far = Mathf.InverseLerp(FullRange, FarRange, offset.magnitude);
            volume = Mathf.Lerp(1f, FarVolume, Mathf.Sqrt(far));   // cae más rápido al principio
            side = Mathf.Clamp(offset.x / PanRange, -MaxPan, MaxPan);
        }

        private static void StopRotor()
        {
            if (rotor != null) Object.Destroy(rotor.gameObject);
            rotor = null;
            level = 0f;
        }

        // Invitado: lee la señal en el nombre del anfitrión
        private static void Listen()
        {
            var all = PlayerControl.AllPlayerControls;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var p = all[i];
                if (p == null || p.Data == null || p.OwnerId != AmongUsClient.Instance.HostId) continue;
                string name = p.Data.PlayerName ?? "";
                int at = name.IndexOf(Start, StringComparison.Ordinal);
                if (at < 0) return;
                int from = at + Start.Length, to = name.IndexOf(End, from, StringComparison.Ordinal);
                if (to < 0) return;
                var ids = new List<byte>();
                foreach (var part in name.Substring(from, to - from).Split(','))
                    if (byte.TryParse(part, out byte id)) ids.Add(id);
                Play(ids);
                return;
            }
        }

        private static void Set(SpriteRenderer r, Vector3 position, Vector2 size, Color color)
        {
            if (r == null) return;
            r.transform.position = position;
            r.transform.localScale = new Vector3(size.x, size.y, 1f);
            r.color = color;
        }

        private static SpriteRenderer Make(Sprite sprite, int layer)
        {
            var go = new GameObject("ZombieEvac") { layer = layer };
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = Color.clear;
            return renderer;
        }

        private static void Destroy(SpriteRenderer r)
        {
            if (r != null) Object.Destroy(r.gameObject);
        }

        public static void Clear()
        {
            Destroy(shadow);
            Destroy(light);
            Destroy(beam);
            target = null;
            Destroy(dark);
            Destroy(glow);
            Destroy(black);
            Destroy(lineTop);
            Destroy(lineBottom);
            foreach (var bullet in bullets) Destroy(bullet.Tracer);
            bullets.Clear();
            shake = Vector2.zero;
            time = -1f;
        }

        private static void Preload()
        {
            if (soft == null) soft = MakeSprite(64, r => Mathf.Clamp01(1f - r) * Mathf.Clamp01(1f - r) * (3f - 2f * Mathf.Clamp01(1f - r)));
            // Transparente solo en un círculo pequeño del centro: es el hueco de luz
            if (hole == null) hole = MakeSprite(256, r => Mathf.SmoothStep(0f, 1f, (r - 0.06f) / 0.075f));
            // Círculo de luz: centro más intenso, un aro tenue como el de una lente y borde suave
            if (pool == null) pool = MakeSprite(128, r => (1f - Mathf.SmoothStep(0f, 1f, (r - 0.45f) / 0.55f)) *
                (0.5f + 0.5f * Mathf.Clamp01(1f - r * r * 1.6f) + 0.08f * Mathf.Exp(-(r - 0.72f) * (r - 0.72f) / 0.004f)));
            // Haz: angosto arriba, ancho abajo y difuminado donde toca el suelo
            if (cone == null) cone = MakeSprite(128, (x, y) =>
            {
                float down = (y + 1f) / 2f;   // 0 abajo, 1 arriba
                float across = Mathf.Abs(x) / Mathf.Lerp(1f, 0.12f, down);
                return (1f - Mathf.SmoothStep(0f, 1f, (across - 0.35f) / 0.65f)) * Mathf.SmoothStep(0f, 1f, down / 0.6f);
            });
            if (white == null) white = MakeSprite(4, r => 1f);
        }

        // Rotor.wav (16 bits, ya cortado en bucle) dentro de la DLL; si no está, va sin ese sonido
        public static void PreloadSound()
        {
            if (rotorTried) return;
            rotorTried = true;
            using var source = Assembly.GetExecutingAssembly().GetManifestResourceStream("rotor.wav");
            if (source == null) return;
            using var memory = new MemoryStream();
            source.CopyTo(memory);
            byte[] wav = memory.ToArray();

            int channels = 1, rate = 44100;
            for (int chunk = 12; chunk + 8 <= wav.Length;)
            {
                int size = BitConverter.ToInt32(wav, chunk + 4);
                if (wav[chunk] == 'f' && wav[chunk + 1] == 'm' && wav[chunk + 2] == 't')
                {
                    channels = BitConverter.ToInt16(wav, chunk + 10);
                    rate = BitConverter.ToInt32(wav, chunk + 12);
                    if (BitConverter.ToInt16(wav, chunk + 22) != 16) break;
                }
                if (wav[chunk] == 'd' && wav[chunk + 1] == 'a' && wav[chunk + 2] == 't' && wav[chunk + 3] == 'a')
                {
                    var samples = new float[Math.Min(size, wav.Length - chunk - 8) / 2];
                    for (int i = 0; i < samples.Length; i++)
                        samples[i] = BitConverter.ToInt16(wav, chunk + 8 + i * 2) / 32768f;
                    rotorClip = AudioClip.Create("ZombieRotor", samples.Length / channels, channels, rate, false);
                    rotorClip.hideFlags = HideFlags.HideAndDontSave;
                    rotorClip.SetData(samples, 0);
                    return;
                }
                chunk += 8 + size + (size & 1);
            }
            Plugin.Logger.LogError("Evacuación: Rotor.wav debe ser un WAV de 16 bits.");
        }

        // Igual, pero "alpha" recibe solo la distancia al centro (1 = borde)
        private static Sprite MakeSprite(int size, Func<float, float> alpha) =>
            MakeSprite(size, (x, y) => alpha(Mathf.Sqrt(x * x + y * y)));

        // Sprite blanco de 1x1 unidades; "alpha" recibe coordenadas de -1 a 1
        private static Sprite MakeSprite(int size, Func<float, float, float> alpha)
        {
            var texture = new Texture2D(size, size) { hideFlags = HideFlags.HideAndDontSave };
            texture.wrapMode = TextureWrapMode.Clamp;
            float half = (size - 1) / 2f;
            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                {
                    float dx = (x - half) / half, dy = (y - half) / half;
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha(dx, dy)));
                }
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
    }
}
