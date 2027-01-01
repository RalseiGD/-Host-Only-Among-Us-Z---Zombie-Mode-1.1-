// HUD, paleta, etiquetas, opciones gráficas y logo.
using BepInEx.Configuration;
using HarmonyLib;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace ZombieInfectionMod
{
    // Colores compartidos por el HUD y las etiquetas: cámbialos aquí y cambian en los dos.
    internal static class Palette
    {
        public const string Text = "#E6E2D8";      // blanco hueso
        public const string Zombie = "#8DAE6A";    // verde enfermizo
        public const string Police = "#7E9BBD";    // azul acero
        public const string Captain = "#AEB4B8";   // gris metal
        public const string Cure = "#A9CBD0";      // celeste pálido
        public const string Recharge = "#718E95";  // celeste apagado
        public const string Curse = "#A48AB8";     // malva
        public const string Danger = "#C9605A";    // rojo sangre seca
        public const string Warning = "#CF955C";   // óxido
        public const string Escape = "#CDB77A";    // ocre
        public const string Ghost = "#9C9C9C";     // gris ceniza
    }

    // Panel y avisos en pantalla (solo clientes con el mod) y el rugido del primer zombie.
    internal static class Hud
    {
        private enum Role { Police, Zombie, Captain, Scientist, Ghost }

        // Señal del anfitrión: texto de tamaño cero en su nombre, "marca;segundos;primeros zombies"
        private const string Start = "<size=0>☠", End = "</size>";
        private static string heard;

        private static bool active, awaitingColor;
        private static float endTime, bannerUntil, timeLeft;
        private static string banner;
        private static Role role;
        private static int police, zombies;
        private static bool warnedLast, warnedMinute;
        private static bool zombieRound, hadShip;   // para saber en la pantalla final si fue una ronda zombie

        public static bool ZombieRound => zombieRound;
        private static EndGameManager endScreen;
        private static string endTitle;

        // El juego puede reescribir el título después de prepararlo: se repone mientras dure la pantalla
        public static void SetEndTitle(EndGameManager screen, string title)
        {
            endScreen = screen;
            endTitle = title;
            KeepEndTitle();
        }

        private static void KeepEndTitle()
        {
            if (endScreen != null && endScreen.WinText != null && endScreen.WinText.text != endTitle)
                endScreen.WinText.text = endTitle;
        }
        public static bool Active => active;

        // La ronda ya empezó, aunque aún no haya zombie: desde aquí se ve el ambiente
        public const string RoundMark = "<size=0>☾";   // le siguen la semilla y el cierre
        public static bool InRound { get; private set; }
        public static float Fade { get; private set; }   // entrada suave del ambiente, de 0 a 1
        public static int RoundSeed;   // la manda el anfitrión: con ella se sortea la tormenta

        private static void ReadSeed()
        {
            var all = PlayerControl.AllPlayerControls;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var p = all[i];
                if (p == null || p.Data == null || p.OwnerId != AmongUsClient.Instance.HostId) continue;
                string name = p.Data.PlayerName ?? "";
                int at = name.IndexOf(RoundMark, StringComparison.Ordinal);
                if (at < 0) return;
                int from = at + RoundMark.Length, to = name.IndexOf(End, from, StringComparison.Ordinal);
                if (to > from && int.TryParse(name.Substring(from, to - from), out int seed)) RoundSeed = seed;
                return;
            }
        }
        public static float TimeLeft => timeLeft;

        public static string Signal(float seconds, List<byte> first) =>
            $"{Start}{Environment.TickCount};{(int)seconds};{string.Join(",", first)}{End}";

        // Aparece el primer zombie: rugen todos los clientes con el mod menos él
        public static void Announce(List<byte> first, float seconds)
        {
            var me = PlayerControl.LocalPlayer;
            if (me == null || me.Data == null) return;
            bool isFirst = first.Contains(me.PlayerId);
            active = true;
            zombieRound = true;
            awaitingColor = isFirst;   // el color verde puede tardar un momento en llegar
            endTime = Time.time + seconds;
            timeLeft = seconds;
            role = isFirst ? Role.Zombie : Role.Police;
            warnedLast = false;
            warnedMinute = seconds <= 60f;
            if (!isFirst) Sounds.Roar();
            Show(isFirst ? L.T("Eres el primer zombie") : L.T("¡Apareció el primer zombie!"));
        }

        public static void Reset()
        {
            if (active) { Sounds.StopRoar(); Radio.Stop(); }
            active = false;
            banner = null;
            penalty = 0f;
        }

        // El botón de reportar no sirve en el modo zombie: se oculta en tu pantalla durante la ronda
        private static bool reportHidden;

        public static void ReportButtonTick()
        {
            var hud = HudManager.Instance;
            if (ShipStatus.Instance == null || hud == null || hud.ReportButton == null) { reportHidden = false; return; }
            var button = hud.ReportButton.gameObject;
            if (active || (Session.IsHost && Session.Active))
            {
                if (button.activeSelf) button.SetActive(false);   // el juego lo vuelve a mostrar a veces
                reportHidden = true;
            }
            else if (reportHidden)
            {
                button.SetActive(true);
                reportHidden = false;
            }
        }

        public static void Notice(string text) => Show(text);

        // Suma tiempo al reloj de un invitado sin repetir el anuncio de la ronda
        public static void AddTime(float seconds)
        {
            if (active) endTime += seconds;
        }

        // Tiempo de penalización: "+1:00" sube desde debajo del reloj y al tocarlo se suma
        private const float Waiting = 0.9f, Sliding = 0.7f, Flash = 0.8f;
        private static float penalty, penaltyStart;

        public static void AnimatePenalty(float seconds)
        {
            penalty = seconds;
            penaltyStart = Time.time;
        }

        private static void Show(string text)
        {
            banner = text;
            bannerUntil = Time.time + 3f;
        }

        public static void Tick()
        {
            if (Input.GetKeyDown(KeyCode.F3)) Plugin.ShowHud.Value = !Plugin.ShowHud.Value;

            KeepEndTitle();

            // Se borra al empezar otra partida, no al salir de la nave: la pantalla final aún lo necesita
            bool ship = ShipStatus.Instance != null;
            if (ship && !hadShip) zombieRound = false;
            hadShip = ship;

            var me = PlayerControl.LocalPlayer;
            if (ShipStatus.Instance == null || me == null || me.Data == null)
            {
                InRound = false;
                RoundSeed = 0;
                Fade = 0f;
                Reset();
                return;
            }
            InRound = Session.IsHost ? Session.Active : InRound || active || HostShows(RoundMark);
            if (InRound && !Session.IsHost && RoundSeed == 0) ReadSeed();
            Fade = InRound ? Mathf.MoveTowards(Fade, 1f, Time.deltaTime / 3f) : 0f;
            if (!Session.IsHost) Listen();
            else if (!Session.Active) Reset();
            if (!active) return;

            timeLeft = Mathf.Max(0f, Session.IsHost ? Session.TimeLeft : endTime - Time.time);
            Count();
            UpdateRole(me);

            if (!warnedLast && police == 1 && zombies > 0 && role != Role.Zombie && role != Role.Ghost)
            {
                warnedLast = true;
                Show(L.T("¡Eres el último policía!"));
            }
            if (!warnedMinute && timeLeft <= 60f)
            {
                warnedMinute = true;
                Show(L.T("¡Último minuto!"));
            }
        }

        private static bool HostShows(string mark)
        {
            var all = PlayerControl.AllPlayerControls;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var p = all[i];
                if (p != null && p.Data != null && p.OwnerId == AmongUsClient.Instance.HostId)
                    return (p.Data.PlayerName ?? "").Contains(mark);
            }
            return false;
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
                string body = name.Substring(from, to - from);
                if (body == heard) return;
                heard = body;

                var parts = body.Split(';');
                if (parts.Length != 3 || !int.TryParse(parts[1], out int seconds)) return;
                var first = new List<byte>();
                foreach (var id in parts[2].Split(','))
                    if (byte.TryParse(id, out byte value)) first.Add(value);
                Announce(first, seconds);
                return;
            }
        }

        private static void Count()
        {
            police = 0;
            zombies = 0;
            var all = PlayerControl.AllPlayerControls;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var p = all[i];
                if (p == null || p.Data == null || p.Data.Disconnected || p.Data.IsDead) continue;
                if (p.Data.DefaultOutfit.ColorId == 2) zombies++; else police++;
            }
        }

        // El rol se deduce del color, que el mod cambia en cada transformación
        private static void UpdateRole(PlayerControl me)
        {
            int color = me.Data.DefaultOutfit.ColorId;
            Role now = me.Data.IsDead ? Role.Ghost : color == 2 ? Role.Zombie : color == 15 ? Role.Captain
                : color == 7 ? Role.Scientist : Role.Police;
            if (awaitingColor)
            {
                if (now != Role.Zombie && now != Role.Ghost) return;
                awaitingColor = false;
            }
            if (now == role) return;

            if (now == Role.Zombie) Show(L.T("¡Ahora eres zombie!"));
            else if (now == Role.Captain) Show(L.T("¡Conseguiste un cuchillo!"));
            else if (now == Role.Scientist) Show(L.T("¡Tienes la cura!"));
            else if (now == Role.Police && role == Role.Zombie) Show(L.T("¡Volviste a ser policía!"));
            role = now;
        }

        // Texto grande en negrita con contorno negro y sin fondo.
        // Se usa una caja transparente porque ya centra el texto.
        private static void Outlined(Rect area, string text)
        {
            const float Edge = 2.2f;   // grosor del contorno
            const int Steps = 16;      // copias alrededor: suficientes para que no queden picos
            var oldBackground = GUI.backgroundColor;
            var oldContent = GUI.contentColor;
            var oldColor = GUI.color;
            GUI.backgroundColor = new Color(0f, 0f, 0f, 0f);
            GUI.contentColor = Color.white;

            // Entra con un golpe (grande y se asienta) y se desvanece al final
            float left = bannerUntil - Time.time;
            int size = 32 + Mathf.RoundToInt(14f * Mathf.Clamp01((left - 2.75f) / 0.25f));
            GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(left / 0.6f));

            // Contorno: el mismo texto en negro, repartido en círculo
            string black = $"<size={size}><b><color=#000000>{text}</color></b></size>";
            for (int i = 0; i < Steps; i++)
            {
                float angle = i * Mathf.PI * 2f / Steps;
                GUI.Box(new Rect(area.x + Mathf.Cos(angle) * Edge, area.y + Mathf.Sin(angle) * Edge,
                    area.width, area.height), black);
            }

            // Encima, en blanco y una sola vez, para que las letras queden nítidas
            GUI.Box(area, $"<size={size}><b><color={Palette.Text}>{text}</color></b></size>");

            GUI.backgroundColor = oldBackground;
            GUI.contentColor = oldContent;
            GUI.color = oldColor;
        }

        private const int Width = 360, Height = 58;
        private static SpriteRenderer frame;

        // Marco blanco fino de esquinas redondeadas, con el centro transparente
        private static Sprite MakeFrame()
        {
            const float Radius = 18f, Thickness = 2.5f;
            var texture = new Texture2D(Width, Height) { hideFlags = HideFlags.HideAndDontSave };
            texture.wrapMode = TextureWrapMode.Clamp;
            for (int x = 0; x < Width; x++)
                for (int y = 0; y < Height; y++)
                {
                    // Distancia al borde redondeado (negativa por dentro)
                    float qx = Mathf.Abs(x + 0.5f - Width / 2f) - (Width / 2f - Radius);
                    float qy = Mathf.Abs(y + 0.5f - Height / 2f) - (Height / 2f - Radius);
                    float ox = Mathf.Max(qx, 0f), oy = Mathf.Max(qy, 0f);
                    float distance = Mathf.Sqrt(ox * ox + oy * oy) + Mathf.Min(Mathf.Max(qx, qy), 0f) - Radius;
                    float alpha = Mathf.Clamp01(0.5f - distance) * Mathf.Clamp01(distance + Thickness + 0.5f);
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            texture.Apply();
            // Una unidad por píxel: la escala lo ajusta a la pantalla
            var sprite = Sprite.Create(texture, new Rect(0, 0, Width, Height), new Vector2(0.5f, 0.5f), 1f);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        // El marco es un sprite del juego, como el punto rojo: queda debajo del texto
        public static void FrameTick()
        {
            var hud = HudManager.Instance;
            var cam = Camera.main;
            if (!active || !Plugin.ShowHud.Value || Menu.Visible || hud == null || hud.FullScreen == null || cam == null)
            {
                if (frame != null) frame.gameObject.SetActive(false);
                return;
            }
            var full = hud.FullScreen;
            if (frame == null)
            {
                var go = new GameObject("ZombieHudFrame") { layer = full.gameObject.layer };
                go.transform.SetParent(full.transform.parent, false);
                frame = go.AddComponent<SpriteRenderer>();
                frame.sprite = MakeFrame();
                frame.sortingLayerID = full.sortingLayerID;
                frame.sortingOrder = full.sortingOrder + 50;
            }
            // De píxeles de pantalla a unidades de la cámara
            float unit = cam.orthographicSize * 2f / Screen.height;
            float centerX = Mathf.Round(Screen.width / 2f - Width / 2f) + Width / 2f;
            float centerY = 6f + Height / 2f;
            Vector3 middle = cam.transform.position;
            frame.transform.position = new Vector3(middle.x + (centerX - Screen.width / 2f) * unit,
                middle.y + (Screen.height / 2f - centerY) * unit, full.transform.position.z - 50f);
            frame.transform.localScale = new Vector3(unit, unit, 1f);
            frame.color = new Color(0.90f, 0.89f, 0.85f, 0.55f);
            frame.gameObject.SetActive(true);
        }


        // Un título pequeño y debajo el dato en grande
        private static void Column(float left, float width, string title, string value, string hex)
        {
            // Sin fondo, cada texto lleva una sombra negra para que se lea sobre el mapa
            Shadowed(new Rect(left, 11, width, 22), 12, hex, title);
            Shadowed(new Rect(left, 28, width, 32), 21, Palette.Text, value);
        }

        private static void Shadowed(Rect area, int size, string hex, string text)
        {
            string plain = text.StartsWith("<color=", StringComparison.Ordinal)
                ? text.Substring(text.IndexOf('>') + 1).Replace("</color>", "") : text;
            var shadow = new Rect(area.x + 1.5f, area.y + 1.5f, area.width, area.height);
            GUI.Box(shadow, $"<size={size}><b><color=#000000>{plain}</color></b></size>");
            GUI.Box(area, $"<size={size}><b><color={hex}>{text}</color></b></size>");
        }

        public static void Draw()
        {
            if (!active || !Plugin.ShowHud.Value || Menu.Visible || Evacuation.Covering) return;

            string name = role == Role.Zombie ? L.T("ZOMBIE") : role == Role.Captain ? L.T("CAPITÁN")
                : role == Role.Scientist ? L.T("CIENTÍFICO") : role == Role.Ghost ? L.T("FANTASMA") : L.T("POLICÍA");
            string hex = role == Role.Zombie ? Palette.Zombie : role == Role.Captain ? Palette.Captain
                : role == Role.Scientist ? Palette.Cure : role == Role.Ghost ? Palette.Ghost : Palette.Police;
            // Mientras el "+1:00" no llegue, el reloj sigue mostrando el tiempo sin la penalización
            float since = Time.time - penaltyStart;
            bool coming = penalty > 0f && since < Waiting + Sliding;
            bool landed = penalty > 0f && !coming && since < Waiting + Sliding + Flash;
            int seconds = Mathf.CeilToInt(coming ? Mathf.Max(0f, timeLeft - penalty) : timeLeft);
            string clock = $"{seconds / 60}:{seconds % 60:00}";
            if (landed || seconds <= 60) clock = $"<color={Palette.Danger}>{clock}</color>";

            var panel = new Rect(Mathf.Round(Screen.width / 2f - Width / 2f), 6, Width, Height);

            var oldBackground = GUI.backgroundColor;
            var oldContent = GUI.contentColor;
            GUI.backgroundColor = new Color(0f, 0f, 0f, 0f);   // cajas invisibles: solo centran el texto
            GUI.contentColor = Color.white;

            // Policías a la izquierda, tu rol y el reloj al centro, zombies a la derecha
            Column(panel.x + 4, 96, L.T("POLICÍAS"), police.ToString(), Palette.Police);
            Column(panel.x + 100, Width - 200, name, clock, hex);
            Column(panel.x + Width - 100, 96, L.T("ZOMBIES"), zombies.ToString(), Palette.Zombie);

            if (coming)
            {
                float slide = Mathf.Clamp01((since - Waiting) / Sliding);
                slide *= slide;   // arranca despacio y llega con golpe
                int extra = Mathf.RoundToInt(penalty);
                var color = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(since / 0.25f));
                // Corrido medio "+" a la izquierda: así los números quedan justo bajo los del reloj, con su mismo tamaño
                Shadowed(new Rect(panel.x + 100 - 6f, Mathf.Lerp(82f, 28f, slide), Width - 200, 32), 21,
                    Palette.Danger, $"+{extra / 60}:{extra % 60:00}");
                GUI.color = color;
            }

            GUI.backgroundColor = oldBackground;
            GUI.contentColor = oldContent;

            if (banner != null && Time.time < bannerUntil)
                Outlined(new Rect(Screen.width / 2f - 350, Screen.height * 0.22f, 700, 60), banner);
        }
    }

    // Pantalla final: cambia "Victoria"/"Derrota" por el bando ganador, con la misma fuente y color
    [HarmonyPatch(typeof(EndGameManager), nameof(EndGameManager.SetEverythingUp))]
    internal static class EndTitlePatch
    {
        public static void Prefix()
        {
            Evacuation.Clear();   // que no quede el filtro en la pantalla final
            Defeat.Clear();
        }

        public static void Postfix(EndGameManager __instance)
        {
            if (!Hud.ZombieRound || __instance.WinText == null) return;
            // El anfitrión cierra con "ImpostorsByKill" o "CrewmatesByTask"; otros finales no se tocan
            var reason = EndGameResult.CachedGameOverReason;
            if (reason != GameOverReason.ImpostorsByKill && reason != GameOverReason.CrewmatesByTask) return;
            __instance.WinText.enableWordWrapping = false;
            Hud.SetEndTitle(__instance, reason == GameOverReason.ImpostorsByKill
                ? L.T("Victoria Zombie") : L.T("Victoria Policía"));
        }
    }

    // Al terminar la partida, mientras la lista de jugadores sigue disponible: ganan solo los de un bando
    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnGameEnd))]
    internal static class WinnersPatch
    {
        static void Postfix()
        {
            if (!Hud.ZombieRound) return;
            var reason = EndGameResult.CachedGameOverReason;
            if (reason != GameOverReason.ImpostorsByKill && reason != GameOverReason.CrewmatesByTask) return;
            bool zombiesWin = reason == GameOverReason.ImpostorsByKill;

            var team = new List<NetworkedPlayerInfo>();
            var all = GameData.Instance == null ? null : GameData.Instance.AllPlayers;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var data = all[i];
                if (data != null && !data.Disconnected && (data.DefaultOutfit.ColorId == 2) == zombiesWin)
                    team.Add(data);
            }
            Plugin.Logger.LogInfo($"Pantalla final: {team.Count} ganadores de {(all == null ? 0 : all.Count)} jugadores.");
            if (team.Count == 0) return;   // ante la duda, se deja la lista del juego

            EndGameResult.CachedWinners.Clear();
            foreach (var data in team) EndGameResult.CachedWinners.Add(new CachedPlayerData(data));
        }
    }

    // Colores de las etiquetas sobre los personajes: solo en tu pantalla.
    internal static class TagColors
    {
        internal static readonly (string Key, string Hex)[] Notices =
        {
            ("[Policía] ", Palette.Police), ("[Capitán] ", Palette.Captain), ("Cuchillo", Palette.Captain),
            ("[Científico] ", Palette.Cure), ("Tienes la cura", Palette.Cure), ("Cura en {0}s", Palette.Cure),
            ("Recargando cura", Palette.Recharge),
            ("Infectado {0}s", Palette.Curse), ("Portador {0}s", Palette.Curse), ("Infectando...", Palette.Curse),
            ("[Infectando... ]", Palette.Curse), ("[Infecta a un policía]", Palette.Curse), ("[Maldición usada]", Palette.Curse),
            ("[Infecta y revive]", Palette.Curse), ("[¡Frenesí!]", Palette.Curse),
            ("Contagias en {0}s", Palette.Zombie),
            ("[A tu asesino no]", Palette.Danger),
            ("[Zombie en {0}s]", Palette.Warning), ("¡Último!", Palette.Warning),
            ("Nave {0}s", Palette.Escape), ("[Comms]", Palette.Escape), ("[¡Rescate pedido!]", Palette.Escape)
        };

        private static List<(Regex Pattern, string Hex)> patterns;

        // Pinta cada parte de "[A · B]" con su color; null si no reconoce ninguna
        public static string Paint(string tag)
        {
            if (patterns == null) Build();
            var parts = tag.Substring(1, tag.Length - 2).Split(new[] { " · " }, StringSplitOptions.None);
            var colors = parts.Select(Find).ToArray();
            string frame = colors.FirstOrDefault(c => c != null);
            if (frame == null) return null;

            var painted = parts.Select((part, i) => colors[i] == null ? part : $"<color={colors[i]}>{part}</color>");
            return $"<color={frame}>[</color>{string.Join(" · ", painted)}<color={frame}>]</color>";
        }

        private static string Find(string part)
        {
            foreach (var (pattern, hex) in patterns)
                if (pattern.IsMatch(part)) return hex;
            return null;
        }

        // Solo para las etiquetas: el panel conserva los colores de Palette
        private const float Gray = -0.1f;    // 0 = color original, 1 = gris, negativo = más intenso
        private const float Light = 0.72f;   // 1 = brillo original; más bajo = más oscuro

        private static string Mute(string hex)
        {
            int rgb = Convert.ToInt32(hex.Substring(1), 16);
            int r = (rgb >> 16) & 255, g = (rgb >> 8) & 255, b = rgb & 255;
            float gray = 0.299f * r + 0.587f * g + 0.114f * b;
            int Channel(int c) => Math.Clamp((int)((c + (gray - c) * Gray) * Light), 0, 255);
            return $"#{Channel(r):X2}{Channel(g):X2}{Channel(b):X2}";
        }

        private static void Build()
        {
            patterns = new() { (new Regex("^Zombie$"), Mute(Palette.Zombie)) };   // la etiqueta fija "[Zombie] "
            foreach (var (key, hex) in Notices)
                foreach (var text in L.Variants(key))
                {
                    var pieces = text.Trim().Trim('[', ']').Split(new[] { "{0}" }, StringSplitOptions.None);
                    patterns.Add((new Regex("^" + string.Join(@"\d+", pieces.Select(Regex.Escape)) + "$"), Mute(hex)));
                }
        }
    }

    // Interruptores de la pestaña Gráficos: cada uno cambia solo tu pantalla.
    internal static class Visuals
    {
        public static ConfigEntry<bool> Tags, Blood, Trails, Visor, Aura, Tint, Spores, Darkness, Flicker, Alarm, Fog, Breath, Lens, Grade, Storm, Lightning, Hearing, Snap, Bloom, LensRain;

        public static void Init(ConfigFile config)
        {
            ConfigEntry<bool> Bind(string key) => config.Bind("Graficos", key, true);
            Tags = Bind("Etiquetas");
            Blood = Bind("Sangre");
            Trails = Bind("Pisadas");
            Visor = Bind("SangreEnVisor");
            Aura = Bind("Aura");
            Tint = Bind("TinteRojo");
            Spores = Bind("Particulas");
            Darkness = Bind("Oscuridad");
            Flicker = Bind("Parpadeo");
            Alarm = Bind("Alarma");
            Fog = Bind("Niebla");
            Breath = Bind("Vaho");
            Lens = Bind("SangreEnCamara");
            Grade = Bind("FiltroDeColor");
            Storm = Bind("Tormentas");
            Lightning = Bind("Relampagos");
            Hearing = Bind("OidoFino");
            Snap = Bind("Chasquido");
            Bloom = Bind("Resplandor");
            LensRain = Bind("GotasEnCamara");
        }
    }

    // Logo del mod (LogoPX.png, dentro de la DLL): sobre el menú desplegable y en la revelación de roles.
    // Se dibuja como sprite, igual que la lluvia (las funciones de imagen de IMGUI no mostraban nada).
    internal static class Logo
    {
        private const float IntroSeconds = 2.5f, Fade = 0.5f;
        private static Sprite sprite;
        private static bool failed;
        private static SpriteRenderer menu, intro;
        private static float introAt;

        private static bool Ready()
        {
            if (sprite != null) return true;
            if (failed) return false;
            try
            {
                byte[] png;
                using (var source = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png"))
                {
                    if (source == null) throw new Exception("la DLL no incluye logo.png (revisa el .csproj)");
                    using var memory = new System.IO.MemoryStream();
                    source.CopyTo(memory);
                    png = memory.ToArray();
                }
                var texture = new Texture2D(2, 2) { hideFlags = HideFlags.HideAndDontSave };
                ImageConversion.LoadImage(texture, png);
                texture.wrapMode = TextureWrapMode.Clamp;
                // Con estos píxeles por unidad, el ancho del sprite es 1: la escala es el ancho
                sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
                    new Vector2(0.5f, 0.5f), texture.width);
                sprite.hideFlags = HideFlags.HideAndDontSave;
                Plugin.Logger.LogInfo($"Logo: cargado ({texture.width}x{texture.height})");
                return true;
            }
            catch (Exception ex)
            {
                failed = true;
                Plugin.Logger.LogError($"Logo: no se pudo cargar: {ex.Message}");
                return false;
            }
        }

        private static SpriteRenderer Make(int layer)
        {
            var go = new GameObject("ZombieLogo") { layer = layer };
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingOrder = 1000;
            return renderer;
        }

        // Se cuelga de la propia escena de roles, así usa su cámara y desaparece con ella
        public static void StartIntro(IntroCutscene cutscene)
        {
            if (!Ready()) return;
            intro = Make(cutscene.gameObject.layer);
            intro.transform.SetParent(cutscene.transform, false);
            intro.transform.localPosition = new Vector3(0f, 2.62f, -5f);   // franja libre sobre el nombre del rol
            intro.transform.localScale = new Vector3(2f, 2f, 1f);
            intro.color = Color.clear;
            introAt = Time.time;
            Plugin.Logger.LogInfo("Logo: mostrado al revelar los roles");
        }

        public static void Tick()
        {
            SurvivorIntro.Tick();
            if (intro != null)
            {
                float age = Time.time - introAt;
                if (age >= IntroSeconds) Object.Destroy(intro.gameObject);
                else intro.color = new Color(1f, 1f, 1f, Mathf.Clamp01(Mathf.Min(age, IntroSeconds - age) / Fade));
            }

        }

        // Adorno sobre el menú (centro y ancho en píxeles, desde arriba). Cuelga de la cámara
        // para no quedarse atrás cuando esta se mueve.
        public static void Panel(bool show, float centerX, float centerY, float pixels)
        {
            var cam = Camera.main;
            if (!show || cam == null || !Ready())
            {
                if (menu != null) menu.enabled = false;
                return;
            }
            if (menu == null) menu = Make(5);
            if (menu.transform.parent != cam.transform) menu.transform.SetParent(cam.transform, false);
            menu.enabled = true;
            var hud = HudManager.Instance;
            menu.gameObject.layer = hud != null && hud.FullScreen != null ? hud.FullScreen.gameObject.layer : 5;
            float height = cam.orthographicSize * 2f, width = height * cam.aspect;
            menu.transform.localPosition = new Vector3((centerX / Screen.width - 0.5f) * width,
                (0.5f - centerY / Screen.height) * height, cam.nearClipPlane + 0.5f);
            float size = pixels / Screen.width * width;
            menu.transform.localScale = new Vector3(size, size, 1f);
        }
    }

    [HarmonyPatch(typeof(IntroCutscene), nameof(IntroCutscene.CoBegin))]
    internal static class LogoIntroPatch
    {
        static void Prefix(IntroCutscene __instance)
        {
            Logo.StartIntro(__instance);
            SurvivorIntro.Watch(__instance);
        }
    }

    [HarmonyPatch(typeof(IntroCutscene), nameof(IntroCutscene.BeginCrewmate))]
    internal static class SoloIntroPatch
    {
        static void Postfix(IntroCutscene __instance) => SurvivorIntro.CollectOthers(__instance);
    }

    // Presentación de la ronda zombie: equipo "Superviviente" y rol "Policía" (también para ingenieros),
    // solo tu personaje y colores apagados. El juego reescribe textos y colores durante la animación,
    // así que se reponen en cada cuadro
    internal static class SurvivorIntro
    {
        private static IntroCutscene intro;
        private static bool zombie;
        private static readonly List<PoolablePlayer> others = new();   // los demás personajes de la presentación

        // Colores de la revelación: cámbialos aquí
        private static readonly Color TeamColor = new(0.52f, 0.57f, 0.62f);   // "Superviviente"
        private static readonly Color RoleColor = new(0.37f, 0.48f, 0.61f);   // "Policía"
        private static readonly Color BarColor = new(0.11f, 0.15f, 0.21f);    // franja de fondo

        public static void Watch(IntroCutscene cutscene)
        {
            intro = cutscene;
            zombie = false;
            others.Clear();
        }

        // Se anotan cuando el juego termina de crearlos; se ocultan al confirmar que es una ronda zombie
        public static void CollectOthers(IntroCutscene cutscene)
        {
            others.Clear();
            var mine = cutscene.ourCrewmate;
            if (mine == null) return;
            foreach (var player in cutscene.GetComponentsInChildren<PoolablePlayer>(true))
                if (player != mine) others.Add(player);
        }

        public static void Tick()
        {
            var me = PlayerControl.LocalPlayer;
            if (intro == null || me == null || me.Data == null || !Plugin.LocalEffects.Value) return;
            if (me.Data.Role != null && me.Data.Role.IsImpostor) return;
            zombie = zombie || (Session.IsHost ? Settings.Enabled : HostMarked());
            if (!zombie) return;

            if (intro.TeamTitle != null) intro.TeamTitle.text = L.T("Superviviente");
            if (intro.RoleText != null) intro.RoleText.text = L.T("Policía");
            if (intro.ImpostorText != null) intro.ImpostorText.text = "";

            foreach (var player in others)
                if (player != null) player.gameObject.SetActive(false);
            Recolor();
        }

        // Solo cambia el tono: se respeta la transparencia para no romper los fundidos del juego
        private static void Recolor()
        {
            if (intro.TeamTitle != null) intro.TeamTitle.color = Keep(TeamColor, intro.TeamTitle.color.a);
            if (intro.RoleText != null) intro.RoleText.color = Keep(RoleColor, intro.RoleText.color.a);
            if (intro.YouAreText != null) intro.YouAreText.color = Keep(RoleColor, intro.YouAreText.color.a);
            if (intro.RoleBlurbText != null) intro.RoleBlurbText.color = Keep(RoleColor, intro.RoleBlurbText.color.a);
            if (intro.BackgroundBar != null)
            {
                var bar = intro.BackgroundBar.material;
                bar.SetColor("_Color", Keep(BarColor, bar.GetColor("_Color").a));
            }
        }

        private static Color Keep(Color color, float alpha)
        {
            color.a = alpha;
            return color;
        }

        private static bool HostMarked()
        {
            var all = PlayerControl.AllPlayerControls;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var p = all[i];
                if (p != null && p.Data != null && p.OwnerId == AmongUsClient.Instance.HostId)
                    return (p.Data.PlayerName ?? "").Contains(Session.IntroMark);
            }
            return false;
        }
    }
}
