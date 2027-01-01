// Zombie Infection: modo de juego host-only para partidas privadas.
// This mod is not affiliated with Among Us or Innersloth LLC, and the content contained
// therein is not endorsed or otherwise sponsored by Innersloth LLC. © Innersloth LLC.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using AmongUs.GameOptions;
using Hazel;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using InnerNet;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace ZombieInfectionMod
{
    [BepInPlugin(Id, "Zombie Infection", "1.1.0")]
    [BepInProcess("Among Us.exe")]
    public class Plugin : BasePlugin
    {
        public const string Id = "local.zombieinfection";
        internal static ManualLogSource Logger;
        internal static ConfigEntry<string> PoliceSkin;
        internal static ConfigEntry<int> ChatLimit;
        internal static ConfigEntry<int> MenuOpacity;
        internal static ConfigEntry<int> Volume;
        internal static ConfigEntry<bool> HideNames;
        internal static ConfigEntry<bool> LocalEffects;
        internal static ConfigEntry<bool> ShowHud;

        // true = sin parches y el modo solo funciona en Freeplay (diagnóstico)
        internal static readonly bool SinParches = false;

        public override void Load()
        {
            Logger = Log;
            PoliceSkin = Config.Bind("Apariencia", "SkinPolicia", "skin_Police", "Skin de los supervivientes");
            ChatLimit = Config.Bind("Chat", "LargoMensaje", 120, "Caracteres por mensaje de reglas (100 a 120)");
            MenuOpacity = Config.Bind("Apariencia", "OpacidadMenu", 5, "Opacidad del fondo del menú (2 a 8)");
            Volume = Config.Bind("Sonido", "VolumenMod", 100, "Volumen de los sonidos del mod (0 a 100)");
            HideNames = Config.Bind("Apariencia", "OcultarNombres", true, "Sin nombres hasta que termine la partida");
            LocalEffects = Config.Bind("Apariencia", "EfectosLocales", true, "Sangre y etiquetas de color (solo en tu pantalla)");
            ShowHud = Config.Bind("Apariencia", "PanelEnPantalla", true, "Rol, tiempo y avisos (F3 lo oculta)");
            L.Init(Config);
            Visuals.Init(Config);
            Vhs.Init(Config);
            Campaign.Init(Config);
            Profiles.Init(Config);
            ClassInjector.RegisterTypeInIl2Cpp<ZombieBehaviour>();
            AddComponent<ZombieBehaviour>();
            ClassInjector.RegisterTypeInIl2Cpp<FocusBlur>();
            ClassInjector.RegisterTypeInIl2Cpp<CameraBloom>();
            if (!SinParches) ApplyPatches();
            Log.LogInfo($"Sin parches: {SinParches}");
            Log.LogInfo("Zombie Infection cargado.");
        }

        private void ApplyPatches()
        {
            var harmony = new Harmony(Id);
            foreach (var type in typeof(Plugin).Assembly.GetTypes())
            {
                if (type.GetCustomAttributes(typeof(HarmonyPatch), false).Length == 0) continue;
                try
                {
                    harmony.CreateClassProcessor(type).Patch();
                    Log.LogInfo($"Parche aplicado: {type.Name}");
                }
                catch (Exception ex) { Log.LogError($"Parche fallido: {type.Name}: {ex}"); }
            }
        }
    }

    // Solo callbacks de Unity; la lógica vive en clases administradas normales.
    public class ZombieBehaviour : MonoBehaviour
    {
        public ZombieBehaviour(IntPtr ptr) : base(ptr) { }

        private bool preloaded;

        // Se hace una sola vez, al abrir el juego, para no cargar nada en plena partida
        private void Preload()
        {
            preloaded = true;
            try
            {
                Music.Preload();
                Sounds.Preload();
                Sounds.PreloadRoar();
                Radio.Preload();
                ZombieVoices.Preload();
                Effects.Preload();
                Extras.Preload();
                Atmosphere.Preload();
                Evacuation.PreloadSound();
            }
            catch (Exception ex) { Plugin.Logger.LogError($"Error al precargar: {ex}"); }
        }

        public void Update()
        {
            if (!preloaded) Preload();
            // F8 como alternativa para teclados sin Insert
            if (Input.GetKeyDown(KeyCode.Insert) || Input.GetKeyDown(KeyCode.F8))
            {
                Menu.Visible = !Menu.Visible;
                Plugin.Logger.LogInfo($"Menú visible: {Menu.Visible}");
            }
            // Sello de juego modificado que exige la política de mods de Innersloth
            stampTimer -= Time.deltaTime;
            if (stampTimer <= 0f && ModManager.Instance != null)
            {
                stampTimer = 1f;
                Profiles.Autosave();
                ModManager.Instance.ShowModStamp();
                if (!stampLogged) { stampLogged = true; Plugin.Logger.LogInfo("Sello de mod solicitado."); }
            }
            if (Settings.RoleMode != 0) RolesPatch.Apply();
            Session.Housekeeping(Time.deltaTime);
            bool music = Session.MusicWanted();
            Music.Tick(music);
            Sounds.Tick();
            Hud.Tick();
        }

        public void FixedUpdate() => Session.Tick(Time.fixedDeltaTime);

        private bool guiErrorLogged;
        private bool stampLogged;
        private float stampTimer;

        private bool logoErrorLogged;

        public void LateUpdate()
        {
            // Antes de dibujar el cuadro: el menú y su logo se mueven a la vez
            try { Menu.LateTick(); Logo.Tick(); }
            catch (Exception ex) { if (!logoErrorLogged) { logoErrorLogged = true; Plugin.Logger.LogError($"Error en el logo: {ex}"); } }

            // Antes que Effects: así el resplandor queda debajo del desenfoque
            try { CameraBloom.Attach(); }
            catch (Exception ex) { if (!bloomErrorLogged) { bloomErrorLogged = true; Plugin.Logger.LogError($"Error en el bloom: {ex}"); } }

            try { Effects.Tick(); }
            catch (Exception ex) { if (!effectsErrorLogged) { effectsErrorLogged = true; Plugin.Logger.LogError($"Error en los efectos: {ex}"); } }
        }

        private bool bloomErrorLogged, effectsErrorLogged, hudErrorLogged, stampErrorLogged;

        public void OnGUI()
        {
            try { Hud.Draw(); }
            catch (Exception ex) { if (!hudErrorLogged) { hudErrorLogged = true; Plugin.Logger.LogError($"Error en el panel: {ex}"); } }

            try { Vhs.DrawStamp(); }
            catch (Exception ex) { if (!stampErrorLogged) { stampErrorLogged = true; Plugin.Logger.LogError($"Error en la fecha: {ex}"); } }

            try { Evacuation.Draw(); }
            catch (Exception ex) { Plugin.Logger.LogError($"Error en la evacuación: {ex}"); }

            try { Defeat.Draw(); }
            catch (Exception ex) { Plugin.Logger.LogError($"Error en la victoria zombie: {ex}"); }

            try { Extras.DrawHelp(); }
            catch (Exception ex) { Plugin.Logger.LogError($"Error en la ayuda: {ex}"); }

            try { Menu.Draw(); }
            catch (Exception ex)
            {
                if (guiErrorLogged) return;
                guiErrorLogged = true;
                Plugin.Logger.LogError($"Error al dibujar el menú: {ex}");
            }
        }
    }

    internal static class Settings
    {
        public static bool Enabled = false;
        public static int ZombieCount = 1;
        public static float Distance = 1.0f;
        public static float ContactTime = 1.0f;
        public static float Duration = 300f;
        public static float HeadStart = 10f;
        public static bool Extraction = false;
        public static bool RescueCall = false;     // pedir el rescate en Comunicaciones (solo extracción)
        public static float RescueWindow = 30f;    // plazo para cumplirlo (15 a 30 s)
        public static bool WinByTasks = true;
        public static bool WinByTime = true;
        public static float ExtractionRadius = 4f;
        public static bool LowVision = false;      // visión reducida para zombies
        public static float ZombieSpeed = 1f;       // 1 = velocidad normal
        public static bool Revive = false;          // segunda oportunidad del primer contagiado
        public static bool Doors = false;           // puertas aleatorias en Skeld
        public static float DoorInterval = 30f;
        public static int DoorCount = 2;
        public static float RpcDelay = 0.15f;      // segundos entre envíos
        public static bool Knife = false;          // cuchillo para el primero en terminar tareas
        public static bool CureMode = false;       // modo cura fuera de la campaña (solo MIRA HQ)
        public static bool BatchNames = false;     // avisos privados en un solo paquete
        public static float CurseContact = 1f;    // segundos que el fantasma debe seguir cerca
        public static int KnifeCount = 1;          // cuchillos repartidos por partida
        public static int CursesPerGhost = 1;
        public static float ImmuneTime = 5f;       // inmunidad al volver a ser policía
        public static float CureWait = 15f;        // segundos en Área Médica
        public static float CureRecharge = 10f;
        public static float FrenzyTime = 60f;      // duración del frenesí final
        public static bool KillerImmune = true;    // el fantasma no puede maldecir a quien lo mató
        public static bool Curse = false;          // los zombies muertos pueden maldecir una vez
        public static float GhostRange = 2f;       // alcance en metros de la maldición del fantasma
        public static bool Hidden = false;         // infección oculta: el primer zombie es un portador secreto
        public static float CarrierTime = 60f;     // segundos totales como portador
        public static float CarrierWait = 10f;     // al principio, segundos sin poder contagiar
        public static float HiddenIncubation = 30f; // incubación de los contagiados por el portador
        public static float HiddenContact = 1f;     // segundos que el portador debe seguir cerca
        public static float Incubation = 30f;      // segundos hasta transformarse
        public static bool AlphaByTurns = false;   // false = aleatorio
        public static int RoleMode = 1;             // 0 normal, 1 tripulantes, 2 ingenieros, 3 mitad y mitad     // todos empiezan como tripulantes
        public static float ZombieVision = 0.5f;   // 1 = visión normal
    }

    // Tres perfiles guardados en BepInEx\config\local.zombieinfection.cfg
    internal static class Profiles
    {
        private static readonly ConfigEntry<string>[] Slots = new ConfigEntry<string>[3];
        private static ConfigEntry<int> last;
        private static ConfigEntry<string> auto;   // ajustes actuales
        public static int Current => last.Value;
        public static bool Exists(int i) => Slots[i].Value.Length > 0;

        public static void Init(ConfigFile config)
        {
            for (int i = 0; i < Slots.Length; i++)
                Slots[i] = config.Bind("Perfiles", $"Perfil{i + 1}", "", "Ajustes guardados");
            last = config.Bind("Perfiles", "Ultimo", -1, "Perfil que se carga al abrir el juego");
            auto = config.Bind("Perfiles", "Actual", "", "Se guarda solo");
            if (!Apply(auto.Value) && last.Value >= 0 && last.Value < Slots.Length) Load(last.Value);
        }

        public static void Save(int i)
        {
            Slots[i].Value = Serialize();
            last.Value = i;
        }

        public static void Autosave()
        {
            string now = Serialize();
            if (auto.Value != now) auto.Value = now;
        }

        private static string Serialize()
        {
            return string.Join(";", new[]
            {
                (float)Settings.ZombieCount, Settings.Distance, Settings.ContactTime, Settings.Duration,
                Settings.HeadStart, Settings.Extraction ? 1f : 0f, Settings.ExtractionRadius,
                Settings.LowVision ? 1f : 0f, Settings.ZombieVision,
                Settings.WinByTasks ? 1f : 0f, Settings.WinByTime ? 1f : 0f,
                Settings.ZombieSpeed, (float)Settings.RoleMode,
                Settings.Revive ? 1f : 0f, Settings.Doors ? 1f : 0f, Settings.DoorInterval, (float)Settings.DoorCount, Settings.RpcDelay, Settings.AlphaByTurns ? 1f : 0f, Settings.Knife ? 1f : 0f, Settings.Curse ? 1f : 0f, Settings.Incubation, Settings.BatchNames ? 1f : 0f, Settings.CurseContact, Settings.CureMode ? 1f : 0f,
                (float)Settings.KnifeCount, (float)Settings.CursesPerGhost, Settings.ImmuneTime,
                Settings.CureWait, Settings.CureRecharge, Settings.FrenzyTime,
                Settings.KillerImmune ? 1f : 0f, Settings.Hidden ? 1f : 0f,
                Settings.CarrierTime, Settings.CarrierWait, Settings.HiddenIncubation, Settings.HiddenContact, Settings.GhostRange,
                Settings.RescueCall ? 1f : 0f, Settings.RescueWindow
            }.Select(v => v.ToString(CultureInfo.InvariantCulture)));
        }

        public static void Load(int i)
        {
            if (Apply(Slots[i].Value)) last.Value = i;
        }

        private static bool Apply(string data)
        {
            var parts = data.Split(';');
            if (parts.Length < 9) return false;
            var v = new float[9];
            for (int k = 0; k < 9; k++)
                if (!float.TryParse(parts[k], NumberStyles.Float, CultureInfo.InvariantCulture, out v[k])) return false;

            Settings.ZombieCount = Mathf.Clamp((int)v[0], 1, 14);
            Settings.Distance = v[1];
            Settings.ContactTime = v[2];
            Settings.Duration = v[3];
            Settings.HeadStart = v[4];
            Settings.Extraction = v[5] > 0.5f;
            Settings.ExtractionRadius = v[6];
            Settings.LowVision = v[7] > 0.5f;
            Settings.ZombieVision = v[8];
            // Perfiles antiguos no traen estos dos valores
            Settings.ZombieSpeed = parts.Length > 11 &&
                float.TryParse(parts[11], NumberStyles.Float, CultureInfo.InvariantCulture, out float sp) ? Mathf.Clamp(sp, 0.75f, 1f) : 1f;
            Settings.RoleMode = parts.Length > 12 && int.TryParse(parts[12], out int rm) ? rm : 1;
            Settings.Revive = parts.Length > 13 && parts[13] == "1";
            Settings.Doors = parts.Length > 14 && parts[14] == "1";
            Settings.DoorInterval = parts.Length > 15 &&
                float.TryParse(parts[15], NumberStyles.Float, CultureInfo.InvariantCulture, out float di) ? di : 30f;
            Settings.RpcDelay = parts.Length > 17 &&
                float.TryParse(parts[17], NumberStyles.Float, CultureInfo.InvariantCulture, out float rd) ? rd : 0.15f;
            Settings.AlphaByTurns = parts.Length > 18 && parts[18] == "1";
            Settings.Knife = parts.Length > 19 && parts[19] == "1";
            Settings.Curse = parts.Length > 20 && parts[20] == "1";
            Settings.Incubation = parts.Length > 21 &&
                float.TryParse(parts[21], NumberStyles.Float, CultureInfo.InvariantCulture, out float inc) ? inc : 30f;
            Settings.BatchNames = parts.Length > 22 && parts[22] == "1";
            Settings.CureMode = parts.Length > 24 && parts[24] == "1";
            Settings.CurseContact = parts.Length > 23 &&
                float.TryParse(parts[23], NumberStyles.Float, CultureInfo.InvariantCulture, out float cc) ? cc : 1f;
            Settings.DoorCount = parts.Length > 16 && int.TryParse(parts[16], out int dc) ? dc : 2;
            Settings.KnifeCount = (int)Number(parts, 25, 1f);
            Settings.CursesPerGhost = (int)Number(parts, 26, 1f);
            Settings.ImmuneTime = Number(parts, 27, 5f);
            Settings.CureWait = Number(parts, 28, 15f);
            Settings.CureRecharge = Number(parts, 29, 10f);
            Settings.FrenzyTime = Number(parts, 30, 60f);
            Settings.KillerImmune = Flag(parts, 31);
            Settings.Hidden = parts.Length > 32 && parts[32] == "1";
            Settings.CarrierTime = Mathf.Clamp(Number(parts, 33, 60f), 40f, 120f);
            Settings.CarrierWait = Mathf.Clamp(Number(parts, 34, 10f), 0f, 30f);
            // Perfiles anteriores compartían estos valores con el fantasma: se copian de él
            Settings.HiddenIncubation = Number(parts, 35, Settings.Incubation);
            Settings.HiddenContact = Number(parts, 36, Settings.CurseContact);
            Settings.GhostRange = Mathf.Clamp(Number(parts, 37, 2f), 1.5f, 4f);
            Settings.RescueCall = Number(parts, 38, 0f) > 0.5f;
            Settings.RescueWindow = Mathf.Clamp(Number(parts, 39, 30f), 15f, 30f);
            Settings.WinByTasks = Flag(parts, 9);
            Settings.WinByTime = Flag(parts, 10) && !Settings.Extraction;
            return true;
        }

        private static float Number(string[] parts, int k, float fallback) =>
            parts.Length > k && float.TryParse(parts[k], NumberStyles.Float, CultureInfo.InvariantCulture, out float n)
                ? n : fallback;

        private static bool Flag(string[] parts, int k) => parts.Length <= k || parts[k] != "0";
    }

    internal static class Session
    {
        private const byte Green = 2;
        private const byte Blue = 1;
        private const byte Gray = 15;
        private const byte White = 7;
        private const string ScientistSkin = "skin_Science";   // traje de quien tiene la cura
        private const string CaptainSkin = "skin_MilitaryDesert";   // oficial del desierto
        private const string ZombieSkin = "skin_None";      // sin traje
        private const string ZombieVisor = "visor_Crack";   // visor roto
        private const string NoHat = "hat_NoHat";   // nadie lleva sombrero durante la ronda
        private static bool pending;   // aún no aparece el primer zombie
        private static int nextMark;
        private static bool extraction;   // activo solo en Polus
        private static bool taskWin, timeWin;
        private static int nextAlert;
        private static readonly int[] Alerts = { 60, 45, 30, 20, 10, 5 };

        // ── Visión por jugador ──
        private static readonly HashSet<int> Dimmed = new();   // clientes con visión reducida
        private static bool hostDimmed;
        private static float baseCrew, baseImp, baseSpeed;
        private static float basePhysics;   // velocidad de movimiento original del anfitrión

        private static void SetStats(PlayerControl p, bool zombie, float vision = -1f)
        {
            try
            {
                // El fantasma no tiene desventajas: recupera velocidad y visión normales
                if (p.Data.IsDead) { zombie = false; vision = -1f; }
                float factor = vision >= 0f ? vision
                    : zombie && Settings.LowVision ? Settings.ZombieVision : 1f;
                float speed = zombie && !frenzy ? Settings.ZombieSpeed : 1f;
                bool changed = factor != 1f || speed != 1f;
                var opt = GameOptionsManager.Instance.CurrentGameOptions;
                if (p.AmOwner)
                {
                    // El anfitrión no se envía datos: se cambia su valor local
                    hostDimmed = changed;
                    if (basePhysics <= 0f) basePhysics = p.MyPhysics.Speed;
                    p.MyPhysics.Speed = basePhysics * speed;
                    opt.SetFloat(FloatOptionNames.CrewLightMod, baseCrew * factor);
                    opt.SetFloat(FloatOptionNames.ImpostorLightMod, baseImp * factor);
                    return;
                }
                if (IsFreeplay) return;   // los muñecos no tienen cliente

                // Serializar los ajustes modificados y devolver enseguida los del anfitrión
                float crew = opt.GetFloat(FloatOptionNames.CrewLightMod);
                float imp = opt.GetFloat(FloatOptionNames.ImpostorLightMod);
                float move = opt.GetFloat(FloatOptionNames.PlayerSpeedMod);
                opt.SetFloat(FloatOptionNames.PlayerSpeedMod, baseSpeed * speed);
                opt.SetFloat(FloatOptionNames.CrewLightMod, baseCrew * factor);
                opt.SetFloat(FloatOptionNames.ImpostorLightMod, baseImp * factor);
                var bytes = GameOptionsManager.Instance.gameOptionsFactory.ToBytes(
                    opt, AprilFoolsMode.IsAprilFoolsModeToggledOn);
                opt.SetFloat(FloatOptionNames.CrewLightMod, crew);
                opt.SetFloat(FloatOptionNames.ImpostorLightMod, imp);
                opt.SetFloat(FloatOptionNames.PlayerSpeedMod, move);

                var components = GameManager.Instance.LogicComponents;
                for (int i = 0; i < components.Count; i++)
                {
                    if (components[i].TryCast<LogicOptions>() == null) continue;
                    var writer = MessageWriter.Get(SendOption.Reliable);
                    writer.StartMessage(6);                          // GameDataTo
                    writer.Write(AmongUsClient.Instance.GameId);
                    writer.WritePacked(p.OwnerId);                   // solo este cliente
                    writer.StartMessage(1);                          // Data
                    writer.WritePacked(GameManager.Instance.NetId);
                    writer.StartMessage((byte)i);
                    writer.WriteBytesAndSize(bytes);
                    writer.EndMessage();
                    writer.EndMessage();
                    writer.EndMessage();
                    AmongUsClient.Instance.SendOrDisconnect(writer);
                    writer.Recycle();
                    break;
                }
                if (changed) Dimmed.Add(p.OwnerId); else Dimmed.Remove(p.OwnerId);
            }
            catch (Exception ex) { Plugin.Logger.LogError($"Error al cambiar la visión: {ex}"); }
        }

        // Aplica o quita el efecto a los zombies actuales (al marcar o desmarcar la casilla)
        public static void RefreshVision()
        {
            if (!Active) return;
            foreach (var p in Players())
            {
                if (!IsZombie(p)) continue;
                var target = p;
                Rpcs.Enqueue(() => { if (Alive(target)) SetStats(target, true); });
            }
        }

        private static void RestoreHostVision()
        {
            if (!hostDimmed) return;
            hostDimmed = false;
            var opt = GameOptionsManager.Instance.CurrentGameOptions;
            opt.SetFloat(FloatOptionNames.CrewLightMod, baseCrew);
            opt.SetFloat(FloatOptionNames.ImpostorLightMod, baseImp);
            var me = PlayerControl.LocalPlayer;
            if (me != null && basePhysics > 0f) me.MyPhysics.Speed = basePhysics;
        }

        // ── Reglas por chat (máx. 100 caracteres por mensaje) ──
        private static readonly Queue<string> Chat = new();
        private static float chatTimer;
        public static bool SendingRules => Chat.Count > 0;

        public static void SendRules(bool detailed)
        {
            if (!IsHost || LobbyBehaviour.Instance == null || Chat.Count > 0) return;
            foreach (var message in RuleMessages(detailed)) Chat.Enqueue(message);
        }

        // ── Resumen de la ronda anterior: cada jugador lo recibe al llegar a la sala ──
        private static readonly List<string> Summary = new();
        private static readonly List<string> patientZero = new();
        private static float waited;

        private static void BuildSummary()
        {
            ClearSummary();
            summaryGame = AmongUsClient.Instance.GameId;
            waited = 0f;
            Summary.Add(resultMessage);
            Summary.Add(L.T("Paciente cero: {0}. Duró {1:0}s.", string.Join(", ", patientZero), Settings.Duration + addedTime - Mathf.Max(0f, TimeLeft)));
            if (campaignResult != null) Summary.Add(campaignResult);
        }

        private const float SummaryDelay = 6.5f;
        private static int summaryGame;   // sala a la que pertenece el resumen

        private static void ClearSummary()
        {
            Summary.Clear();
            waited = 0f;
        }

        // Se llama solo en la sala: envía el resumen por chat una única vez
        private static void SummaryTick(float dt)
        {
            if (Summary.Count == 0) return;
            if (AmongUsClient.Instance.GameId != summaryGame) { ClearSummary(); return; }
            waited += dt;
            if (waited < SummaryDelay || PlayerControl.LocalPlayer == null) return;

            foreach (var message in PackSummary()) Chat.Enqueue(message);
            Plugin.Logger.LogInfo("Resumen de partida en cola para el chat.");
            ClearSummary();
        }

        // Junta las líneas para gastar menos mensajes
        private static List<string> PackSummary()
        {
            int limit = Mathf.Clamp(Plugin.ChatLimit.Value, 100, 120);
            var messages = new List<string>();
            string message = "";
            foreach (var line in Summary)
            {
                if (message.Length > 0 && message.Length + 1 + line.Length > limit)
                {
                    messages.Add(message);
                    message = "";
                }
                message = message.Length == 0 ? line : message + " " + line;
                if (message.Length > limit) message = message.Substring(0, limit);
            }
            if (message.Length > 0) messages.Add(message);
            return messages;
        }

        private static void SetName(PlayerControl p, string name) => Rpcs.Enqueue(() => { if (Alive(p)) p.RpcSetName(Tidy(name)); });
        private static bool restoring;   // hay nombres y atuendos devolviéndose

        // Junta frases mientras quepan en un mensaje; si una no cabe sola, la corta entre palabras
        public static List<string> RuleMessages(bool detailed)
        {
            int limit = Mathf.Clamp(Plugin.ChatLimit.Value, 100, 120);
            var messages = new List<string>();
            string message = "";
            var parts = new List<string>(BuildRules());
            if (detailed) parts.AddRange(Details());
            foreach (var part in parts)
                foreach (var word in part.Length <= limit ? new[] { part } : part.Split(' '))
                {
                    if (message.Length > 0 && message.Length + 1 + word.Length > limit)
                    {
                        messages.Add(message);
                        message = "";
                    }
                    message = message.Length == 0 ? word : message + " " + word;
                }
            if (message.Length > 0) messages.Add(message);
            return messages;
        }

        // Explicaciones extra, solo en las reglas detalladas
        private static IEnumerable<string> Details()
        {
            yield return L.T("Contagio a {0:0.0} m. Las paredes y los conductos te protegen.", Settings.Distance);
            yield return L.T("Tus avisos aparecen en tu nombre, sobre tu personaje.");
            if (Settings.Revive && Settings.ImmuneTime > 0f)
                yield return L.T("Al revivir tienes {0:0}s de inmunidad.", Settings.ImmuneTime);
            if (Settings.Knife) yield return L.T("Con cuchillo, acércate a un zombie para matarlo.");
            if (Settings.Curse)
                yield return L.T("Maldecir: el fantasma sigue cerca {0:0.0}s. Usos por fantasma: {1}.", Settings.CurseContact, Settings.CursesPerGhost);
            if (Settings.Knife && Settings.Curse && Settings.KillerImmune)
                yield return L.T("Un fantasma no puede maldecir a quien lo mató.");
            if (Settings.Extraction && AllowsExtraction)
                yield return L.T("El Dropship es donde aparecen al empezar en Polus.");
            if (Settings.RescueCall && Settings.Extraction && AllowsExtraction)
                yield return L.T("Un policía elegido debe pedir el rescate en Comunicaciones o se suman {0:0}s.", Rescue.Penalty);
        }

        // El texto se arma con la configuración actual del menú
        private static IEnumerable<string> BuildRules()
        {
            yield return L.T("MODO ZOMBIE: todos son policías; en {0:0}s aparecen {1} zombie(s).", Settings.HeadStart, MaxZombies);
            yield return L.T("Si un zombie sigue cerca de ti {0:0.0}s, te infectas.", Settings.ContactTime);
            yield return Settings.RoleMode != 0
                ? L.T("Sin impostores, sabotajes, reuniones ni reportes.")
                : L.T("Sin reuniones ni reportes. No saboteen.");
            if (Settings.Revive) yield return L.T("El 1er infectado vuelve a ser policía si infecta a alguien.");
            if (Settings.RoleMode == 2) yield return L.T("Todos usan conductos.");
            if (Settings.RoleMode == 3) yield return L.T("La mitad usa conductos.");
            if (Settings.Doors && AllowsDoors) yield return L.T("En Skeld se cierran puertas al azar.");
            if (Settings.Knife) yield return L.T("Cuchillos de un uso: {0}, al acabar las tareas.", Settings.KnifeCount);
            if (Settings.Curse) yield return L.T("Un zombie muerto puede maldecir: transforma en {0:0}s.", Settings.Incubation);
            if (Settings.Hidden)
                yield return L.T("Infección oculta: un portador parece policía y se transforma en {0:0}s.", Settings.CarrierTime);
            if (Settings.LowVision) yield return L.T("Los zombies ven menos.");
            if (Settings.ZombieSpeed < 1f) yield return L.T("Últimos {0:0}s: zombies igual de rápidos.", Settings.FrenzyTime);
            yield return L.T("Duración: {0:0}s.", Settings.Duration);

            if (Campaign.Playing)
            {
                foreach (var line in Campaign.Rules()) yield return line;
                yield break;
            }

            if (Settings.CureMode && MapId == 1)
            {
                foreach (var line in Campaign.CureRules()) yield return line;
                yield break;
            }

            var goals = new List<string>();
            if (Settings.WinByTasks) goals.Add(L.T("completando tareas"));
            if (Settings.Extraction && AllowsExtraction) goals.Add(L.T("con alguien en el Dropship al final"));
            else if (Settings.WinByTime || Settings.Extraction) goals.Add(L.T("aguantando el tiempo"));
            if (goals.Count > 0) yield return L.T("Policías ganan {0}.", string.Join(L.T(" o "), goals));
            yield return Settings.WinByTime || Settings.Extraction
                ? L.T("Zombies ganan infectando a todos o si los policías fallan.")
                : L.T("Zombies ganan infectando a todos o al acabarse el tiempo.");
            yield return Settings.RoleMode != 0
                ? L.T("Final: VICTORIA = policías, DERROTA = zombies.")
                : L.T("El ganador real se anuncia por chat en la sala.");
        }

        // Mapa actual, o el elegido para la siguiente partida si estamos en la sala (-1 = sin sala)
        public static int MapId
        {
            get
            {
                var ship = ShipStatus.Instance;
                if (ship != null)
                {
                    if (ship.TryCast<AirshipStatus>() != null) return 4;
                    return ship.Type == ShipStatus.MapType.Pb ? 2 : ship.Type == ShipStatus.MapType.Ship ? 0
                        : ship.Type == ShipStatus.MapType.Hq ? 1 : 5;
                }
                return LobbyBehaviour.Instance != null ? GameOptionsManager.Instance.CurrentGameOptions.MapId : -1;
            }
        }
        public static bool AllowsExtraction => MapId == -1 || MapId == 2;
        public static bool AllowsCure => MapId == -1 || MapId == 1;
        public static bool AllowsDoors => MapId == -1 || MapId == 0 || MapId == 3;
        public static string MapName => MapId switch
        {
            -1 => L.T("sin elegir"), 0 => "Skeld", 1 => "MIRA HQ", 2 => "Polus", 3 => L.T("Skeld invertido"), 4 => "Airship", _ => L.T("otro")
        };

        public static bool IsPolus =>
            ShipStatus.Instance != null && ShipStatus.Instance.Type == ShipStatus.MapType.Pb;

        // El Dropship es el punto de aparición inicial de Polus
        public static bool InZone(PlayerControl p) =>
            !p.inVent && Vector2.Distance(p.GetTruePosition(), ShipStatus.Instance.InitialSpawnCenter)
                <= Settings.ExtractionRadius;
        private const string Tag = "[Zombie] ";

        public static bool Active;
        public static float TimeLeft;

        // ── Señal para invitados con el mod: texto de tamaño cero en el nombre del anfitrión ──
        private const string MusicSignal = "<size=0>♪</size>";
        private static bool signaled, heard;
        private const string HelicopterSignal = "<size=0>⚑</size>";   // la ronda final es una extracción
        private static bool heardHelicopter;
        public static bool HelicopterCue => IsHost ? MusicCue && extraction : heardHelicopter;
        // Señales vigentes: van en TODOS los nombres públicos del anfitrión, para que ningún cambio las borre
        private static string hostMarks = "", roundSignal = "";

        public static bool MusicWanted()
        {
            if (IsHost)
            {
                if (!Active) signaled = false;
                bool cue = MusicCue;
                if (cue && !signaled && !IsFreeplay) { signaled = true; SendMusicSignal(); }
                return cue;
            }

            // Invitado: empieza al ver la señal y sigue hasta que termine la ronda
            if (ShipStatus.Instance == null || AmongUsClient.Instance == null) return heard = heardHelicopter = false;
            if (heard) return true;
            var all = PlayerControl.AllPlayerControls;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var p = all[i];
                if (p != null && p.Data != null && p.OwnerId == AmongUsClient.Instance.HostId &&
                    p.Data.PlayerName.Contains(MusicSignal))
                {
                    heard = true;
                    heardHelicopter = p.Data.PlayerName.Contains(HelicopterSignal);
                }
            }
            return heard;
        }

        private static void SendMusicSignal()
        {
            var me = PlayerControl.LocalPlayer;
            if (endTimer > 0f || me == null || !Originals.TryGetValue(Key(me), out var o)) return;
            string name = (IsZombie(me) ? Tag : RolePrefix(me)) + Display(me, o.Name);
            hostMarks += extraction ? MusicSignal + HelicopterSignal : MusicSignal;
            Rpcs.Enqueue(() => { if (Alive(me)) SendHostName(me, name); });
            // El cambio anterior pisa el aviso propio del anfitrión: se repone
            if (!IsZombie(me)) RefreshNotice(me);
            else if (me.PlayerId == redeemer) PrivateName(me, L.T("[Infecta y revive]"));
        }
        // Tramo final de una ronda que se gana por extracción o aguantando
        public static bool MusicCue => IsHost && Active && !pending && ShipStatus.Instance != null &&
            (extraction || timeWin) && TimeLeft > 0f && TimeLeft <= 65f;

        private static float grace;
        private static readonly HashSet<byte> Zombies = new();
        private static readonly Dictionary<byte, float> Contact = new();
        private static readonly Dictionary<int, (string Name, byte Color, string Skin, string Visor, string Hat)> Originals = new();
        private static readonly Queue<Action> Rpcs = new();   // evita ráfagas de paquetes
        private static float rpcTimer;
        private static float lobbyTimer;
        private static string resultMessage;
        private static readonly System.Random Rng = new();

        public static bool IsHost => AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost;
        public static bool IsFreeplay =>
            AmongUsClient.Instance != null && AmongUsClient.Instance.NetworkMode == NetworkModes.FreePlay;
        public static string LastResult => resultMessage;
        // Solo se bloquea el final si ESTE anfitrión preparó la ronda (no si heredó la sala a mitad de partida)
        private static bool running;
        public static bool Blocking => running && IsHost && Settings.Enabled && ShipStatus.Instance != null;
        public static bool IsZombie(PlayerControl p) => p != null && Zombies.Contains(p.PlayerId);

        private static int Key(PlayerControl p) => IsFreeplay ? p.PlayerId : p.OwnerId;

        private static bool Alive(PlayerControl p) => p != null && p.Data != null && !p.Data.Disconnected;

        // Aspecto original de la ronda anterior, por si la restauración no alcanzó a terminar
        private static readonly Dictionary<int, (string Name, byte Color, string Skin, string Visor, string Hat)> Previous = new();
        public static int Pending => Rpcs.Count;

        private static List<PlayerControl> Players()
        {
            var result = new List<PlayerControl>();
            var all = PlayerControl.AllPlayerControls;   // lista IL2CPP: recorrer por índice
            if (all == null) return result;
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i];
                if (p != null && p.Data != null && !p.Data.Disconnected) result.Add(p);
            }
            return result;
        }

        private static bool prepared;   // ya se enviaron los trajes para esta partida

        // Se llama al repartir roles (pantalla de carga): guarda el aspecto original y viste a todos
        // El texto se centra contando los espacios del final: si el nombre va oculto, el espacio de
        // "[Zombie] " quedaba antes de las señales invisibles y corría el texto a la izquierda
        private static string Tidy(string name)
        {
            int marks = name.IndexOf("<size=0>", StringComparison.Ordinal);
            return marks < 0 ? name.TrimEnd(' ') : name.Substring(0, marks).TrimEnd(' ') + name.Substring(marks);
        }

        // ── Sin nombres durante la partida: ese espacio queda solo para mensajes ──
        private const string Blank = "<size=0>-</size>";   // no se dibuja nada
        private static readonly HashSet<int> nameless = new();

        private static string Display(PlayerControl p, string full) =>
            nameless.Contains(Key(p)) ? Blank : full;

        // Señal para la presentación: viaja en el nombre del anfitrión, sin envíos extra si los nombres se ocultan
        public const string IntroMark = "<size=0>☀</size>";

        private static void HideName(PlayerControl p)
        {
            if (!Plugin.HideNames.Value) return;
            nameless.Add(Key(p));
            SetName(p, p.AmOwner ? Blank + IntroMark : Blank);
        }

        public static void Prepare()
        {
            if (!IsHost) return;
            ClearSummary();
            if (!Settings.Enabled) return;
            foreach (var kv in Originals) Previous[kv.Key] = kv.Value;
            Reset();

            var players = Players();
            if (players.Count < 2) return;

            TaskBarTick();   // Freeplay no tiene sala
            var options = GameOptionsManager.Instance.CurrentGameOptions;
            baseCrew = options.GetFloat(FloatOptionNames.CrewLightMod);
            baseImp = options.GetFloat(FloatOptionNames.ImpostorLightMod);
            baseSpeed = options.GetFloat(FloatOptionNames.PlayerSpeedMod);

            // El anfitrión va primero: su nombre lleva la marca que leen los clientes con el mod en la presentación
            players.Sort((a, b) => b.AmOwner.CompareTo(a.AmOwner));

            // Primero se ocultan todos los nombres; los trajes van después en la cola
            foreach (var p in players) HideName(p);

            foreach (var p in players)
            {
                var look = p.Data.DefaultOutfit;
                bool old = Previous.TryGetValue(Key(p), out var o);
                if (!old)
                    o = (p.Data.PlayerName, (byte)look.ColorId, OrNone(look.SkinId, "skin_None"),
                        OrNone(look.VisorId, "visor_EmptyVisor"), OrNone(look.HatId, "hat_NoHat"));
                Originals[Key(p)] = o;
                if (!Plugin.HideNames.Value && (old || p.AmOwner))
                    SetName(p, p.AmOwner ? o.Name + IntroMark : o.Name);
            }

            // Todos se visten durante la carga, también el anfitrión. Por tandas y solo lo que cambia:
            // primero el traje de todos, luego el color y al final los accesorios
            string suit = Plugin.PoliceSkin.Value;
            foreach (var p in players)
                if (!string.IsNullOrEmpty(suit) && p.Data.DefaultOutfit.SkinId != suit) SendSkin(p, suit);
            foreach (var p in players)
                if (p.Data.DefaultOutfit.ColorId != Blue) SendColor(p, Blue);
            foreach (var p in players)
            {
                var o = Originals[Key(p)];
                if (p.Data.DefaultOutfit.VisorId != o.Visor) SendVisor(p, o.Visor);
                string hat = TakesColor(o.Hat) ? o.Hat : NoHat;
                // Si venía de una ronda sin restaurar, el sombrero actual puede no ser el definitivo
                if (Previous.ContainsKey(Key(p)) || p.Data.DefaultOutfit.HatId != hat) RemoveHat(p);
            }
            prepared = true;
            running = true;
        }

        // Se llama al terminar la presentación: arranca la ronda
        public static void Begin()
        {
            if (!IsHost || !Settings.Enabled) return;
            if (!prepared) Prepare();   // Freeplay, o si no se pudo preparar antes
            if (!prepared) return;
            prepared = false;
            Previous.Clear();
            hostMarks = "";
            evacTimer = victoryTimer = 0f;
            victoryShown = false;
            drainNow = false;
            Hud.Reset();
            frenzy = false;
            frenzyNameTimer = 0f;
            pending = true;
            redeemer = -1;
            redeemerAssigned = false;
            lastId = -1;
            lastTimer = 0f;
            dropLabel = null;
            knives.Clear();
            knifeNotice.Clear();
            knifeOwners.Clear();
            patientZero.Clear();
            takenTasks.Clear();
            killedBy.Clear();
            curseUses.Clear();
            incubation.Clear();
            incubationMark.Clear();
            curseProgress.Clear();
            curseDone.Clear();
            curseMessage.Clear();
            curseState.Clear();
            curser.Clear();
            hidden = Settings.Hidden;   // se fija al empezar: no cambia a media ronda
            announced = false;
            carrierTime = Settings.CarrierTime;
            carrierWait = Settings.CarrierWait;
            carriers.Clear();
            carrierMark.Clear();
            carrierContact.Clear();
            carrierBusy.Clear();
            immuneTime = 0f;
            doorTimer = Settings.DoorInterval;
            // Extracción fuera de Polus: se cambia sola a "Aguantar el tiempo" (la campaña no toca ajustes)
            if (!Campaign.Playing && Settings.Extraction && !IsPolus)
            {
                Settings.Extraction = false;
                Settings.WinByTime = true;
            }
            if (!Campaign.Playing && Settings.CureMode && MapId != 1)
            {
                Settings.CureMode = false;
                // En Polus se respeta la extracción si estaba elegida
                if (!(Settings.Extraction && IsPolus)) Settings.WinByTime = true;
            }
            extraction = Settings.Extraction && IsPolus;
            taskWin = Settings.WinByTasks;
            timeWin = Settings.WinByTime || (Settings.Extraction && !IsPolus);   // fuera de Polus: por tiempo
            carrier = -1;
            cureCooldown = 0f;
            cureContact = 0f;
            medTime.Clear();
            medMark.Clear();
            campaignResult = null;
            chapter = Campaign.Playing ? Campaign.Chapter : -1;
            if (chapter >= 0)
            {
                taskWin = false;
                timeWin = chapter == 0;                  // Skeld: aguantar
                extraction = chapter == 1 && IsPolus;    // Polus: evacuar
            }
            cureMode = chapter == 2 || (chapter < 0 && Settings.CureMode && MapId == 1);   // curar a todos
            if (cureMode) { taskWin = false; timeWin = false; extraction = false; }
            nextAlert = 0;
            ResetRescue();
            nextMark = Mathf.FloorToInt(Settings.HeadStart / 5f) * 5;

            TimeLeft = Settings.Duration;
            grace = Settings.HeadStart;
            Active = true;

            var host = PlayerControl.LocalPlayer;
            foreach (var p in Players())
                if (!p.AmOwner && nameless.Contains(Key(p))) Rename(p, "");
            if (host != null && Originals.TryGetValue(Key(host), out var mine))
            {
                Dress(host, Blue, Plugin.PoliceSkin.Value, mine.Visor);
                RemoveHat(host);
                hostRecheck = 4f;
                // Avisa a los clientes con el mod de que la ronda empezó
                Hud.RoundSeed = Rng.Next(1, 999999);
                roundSignal = $"{Hud.RoundMark}{Hud.RoundSeed}</size>";
                if (!IsFreeplay)
                {
                    hostMarks = roundSignal;
                    string name = RolePrefix(host) + Display(host, mine.Name);
                    Rpcs.Enqueue(() => { if (Alive(host)) host.RpcSetName(Tidy(name + hostMarks)); });
                }
            }
        }

        // Un accesorio vacío no se puede "poner": hay que enviar el identificador de "ninguno"
        private static string OrNone(string id, string none) => string.IsNullOrEmpty(id) ? none : id;

        private static void Dress(PlayerControl p, byte color, string skin, string visor)
        {
            SendColor(p, color);
            if (!string.IsNullOrEmpty(skin)) SendSkin(p, skin);
            if (!string.IsNullOrEmpty(visor)) SendVisor(p, visor);
        }

        // ── Atuendo que le toca a cada uno ──
        // Los juegos sin el mod a veces no muestran un cambio: unos segundos después se envía todo otra vez
        private const float FirstResend = 3f, SecondResend = 9f;
        private class Look { public int Color = -1; public string Skin, Visor, Hat; public float Age; public int Sent = 2; }
        private static readonly Dictionary<byte, Look> looks = new();

        private static Look Changed(PlayerControl p)
        {
            if (!looks.TryGetValue(p.PlayerId, out var look)) looks[p.PlayerId] = look = new Look();
            look.Age = 0f;
            look.Sent = 0;
            return look;
        }

        private static void SendColor(PlayerControl p, byte color)
        {
            Changed(p).Color = color;
            Rpcs.Enqueue(() => { if (Alive(p)) p.RpcSetColor(color); });
        }

        private static void SendSkin(PlayerControl p, string skin)
        {
            Changed(p).Skin = skin;
            Rpcs.Enqueue(() => { if (Alive(p)) p.RpcSetSkin(skin); });
        }

        private static void SendVisor(PlayerControl p, string visor)
        {
            Changed(p).Visor = visor;
            Rpcs.Enqueue(() => { if (Alive(p)) p.RpcSetVisor(visor); });
        }

        // Reenvía de a un jugador y solo con la cola libre, para no retrasar nada más
        private static void ResendLooks(float dt)
        {
            foreach (var look in looks.Values) look.Age += dt;
            if (Rpcs.Count > 0) return;
            var all = PlayerControl.AllPlayerControls;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var p = all[i];
                if (!Alive(p) || !looks.TryGetValue(p.PlayerId, out var look) || look.Sent >= 2 ||
                    look.Age < (look.Sent == 0 ? FirstResend : SecondResend)) continue;
                look.Sent++;
                // Se lee al enviar: si el atuendo cambió entretanto, sale el nuevo
                if (look.Color >= 0) Rpcs.Enqueue(() => { if (Alive(p)) p.RpcSetColor((byte)look.Color); });
                if (look.Skin != null) Rpcs.Enqueue(() => { if (Alive(p)) p.RpcSetSkin(look.Skin); });
                if (look.Visor != null) Rpcs.Enqueue(() => { if (Alive(p)) p.RpcSetVisor(look.Visor); });
                if (look.Hat != null) Rpcs.Enqueue(() => { if (Alive(p)) p.RpcSetHat(look.Hat); });
                return;
            }
        }

        // ── Los zombies no tienen tareas; si vuelven a ser policías, las recuperan ──
        private static readonly Dictionary<byte, byte[]> takenTasks = new();   // jugador → tipos de tarea

        private static void TakeTasks(PlayerControl p) => Rpcs.Enqueue(() =>
        {
            if (!Alive(p) || takenTasks.ContainsKey(p.PlayerId)) return;
            var tasks = p.Data.Tasks;
            if (tasks == null || tasks.Count == 0) return;
            var types = new byte[tasks.Count];
            for (int i = 0; i < types.Length; i++) types[i] = tasks[i].TypeId;
            takenTasks[p.PlayerId] = types;
            p.Data.RpcSetTasks(Array.Empty<byte>());
        });

        private static void GiveTasks(PlayerControl p) => Rpcs.Enqueue(() =>
        {
            if (Alive(p) && takenTasks.Remove(p.PlayerId, out var types)) p.Data.RpcSetTasks(types);
        });

        // Durante la ronda solo se permiten sombreros que adoptan el color del personaje.
        // El original queda guardado en Originals y vuelve al terminar la partida.
        private static void RemoveHat(PlayerControl p) => Rpcs.Enqueue(() =>
        {
            if (!Alive(p)) return;
            string hat = Originals.TryGetValue(Key(p), out var o) && TakesColor(o.Hat) ? o.Hat : NoHat;
            Changed(p).Hat = hat;
            if (hat != NoHat) Plugin.Logger.LogInfo($"Sombrero permitido: {hat}");
            p.RpcSetHat(hat);
        });

        private static bool hatErrorLogged;

        private static bool TakesColor(string id)
        {
            if (string.IsNullOrEmpty(id) || id == NoHat) return false;
            try
            {
                var hat = HatManager.Instance.GetHatById(id);
                // Se busca por nombre: si el juego no tiene la propiedad, se avisa y se quita el sombrero
                var property = hat.GetType().GetProperty("PreviewCrewmateColor");
                if (property != null) return (bool)property.GetValue(hat);
                var field = hat.GetType().GetField("PreviewCrewmateColor");
                if (field != null) return (bool)field.GetValue(hat);
                throw new MissingMemberException("PreviewCrewmateColor");
            }
            catch (Exception ex)
            {
                if (!hatErrorLogged) { hatErrorLogged = true; Plugin.Logger.LogWarning($"Sombreros: no se pudo leer el color ({ex.Message})"); }
                return false;
            }
        }

        // "own" es el aviso que ese jugador debe ver en lugar de su nombre (null = ninguno)
        private static void Rename(PlayerControl p, string prefix, string own = null)
        {
            Batch.Remove(p.PlayerId);
            if (!Originals.TryGetValue(Key(p), out var o)) return;
            if (prefix.Length == 0) prefix = PoliceTag(p);
            string name = prefix + Display(p, o.Name);
            shown[p.PlayerId] = own ?? name;
            // Las señales se añaden al enviar, no al encolar
            Rpcs.Enqueue(() =>
            {
                if (!Alive(p)) return;
                string visible = p.AmOwner ? name + hostMarks : name;
                if (own == null) p.RpcSetName(Tidy(visible));
                else SendName(p, visible, own);
            });
        }

        // Nombre para todos y, enseguida, el aviso solo para su dueño: dos envíos sueltos, sin agrupar
        private static void SendName(PlayerControl p, string visible, string own)
        {
            p.RpcSetName(Tidy(visible));
            if (p.AmOwner) { p.SetName(Tidy(own)); return; }   // anfitrión: mismo cuadro, no parpadea
            if (IsFreeplay) return;
            var writer = AmongUsClient.Instance.StartRpcImmediately(
                p.NetId, (byte)RpcCalls.SetName, SendOption.Reliable, p.OwnerId);
            writer.Write(p.Data.NetId);
            writer.Write(Tidy(own));
            AmongUsClient.Instance.FinishRpcImmediately(writer);
        }

        // Nombre del anfitrión con sus señales, sin pisar en su pantalla el aviso que tenía
        private static void SendHostName(PlayerControl me, string name)
        {
            me.RpcSetName(Tidy(name + hostMarks));
            if (shown.TryGetValue(me.PlayerId, out var own) && own != name) me.SetName(Tidy(own));
        }

        // ── Sonido de mordida: se avisa solo a la víctima y a quien la contagió ──
        private static readonly Dictionary<byte, string> shown = new();   // nombre que ve cada jugador sobre sí mismo
        private static int biteNumber;

        private static void SendBite(PlayerControl p, string name)
        {
            if (p.AmOwner) { Sounds.Bite(); return; }   // el anfitrión lo oye sin enviar nada
            if (IsFreeplay) return;
            if (!Alive(p)) return;
            // Sin pasar por la cola: en el último contagio la partida termina antes de que llegue su turno
            var writer = AmongUsClient.Instance.StartRpcImmediately(
                p.NetId, (byte)RpcCalls.SetName, SendOption.Reliable, p.OwnerId);
            writer.Write(p.Data.NetId);
            writer.Write(Tidy(name) + Sounds.Signal(++biteNumber));
            AmongUsClient.Instance.FinishRpcImmediately(writer);
        }

        private static void Infect(PlayerControl p, PlayerControl source = null, string own = null)
        {
            Zombies.Add(p.PlayerId);
            carriers.Remove(p.PlayerId);
            carrierMark.Remove(p.PlayerId);
            bool incubated = incubation.Remove(p.PlayerId);
            incubationMark.Remove(p.PlayerId);   // para que una nueva maldición vuelva a avisar
            knives.Remove(p.PlayerId);   // al infectarse se pierde el cuchillo
            curser.Remove(p.PlayerId);
            medTime.Remove(p.PlayerId);
            medMark.Remove(p.PlayerId);
            Contact.Remove(p.PlayerId);
            // Primero la jugabilidad y el color; el resto del atuendo y el nombre van después
            if (incubated || Settings.LowVision || Settings.ZombieSpeed != 1f)
                Rpcs.Enqueue(() => { if (Alive(p)) SetStats(p, true); });
            if (Originals.ContainsKey(Key(p)))
            {
                SendColor(p, Green);
                SendBite(p, own ?? Tag + Display(p, NameOf(p)));
                if (source != null && Alive(source))
                    SendBite(source, shown.TryGetValue(source.PlayerId, out var current)
                        ? current : Display(source, NameOf(source)));
                SendSkin(p, ZombieSkin);
                SendVisor(p, ZombieVisor);
                RemoveHat(p);
                TakeTasks(p);
            }
            Rename(p, Tag, own);
        }

        // ── Segunda oportunidad ──
        private static int redeemer = -1, immune = -1;
        private static bool redeemerAssigned;
        private static float immuneTime;

        // ── Envío agrupado: un paquete con un aviso dirigido a cada jugador ──
        private static readonly Dictionary<byte, (PlayerControl Player, string Name)> Batch = new();

        private static void FlushBatch()
        {
            if (Batch.Count == 0) return;
            var items = new List<(PlayerControl Player, string Name)>(Batch.Values);
            Batch.Clear();
            // Pasa por la cola para no adelantarse a los cambios de nombre ya pendientes
            Rpcs.Enqueue(() =>
            {
                var writer = MessageWriter.Get(SendOption.Reliable);
                int count = 0;
                foreach (var item in items)
                {
                    var p = item.Player;
                    if (!Alive(p)) continue;
                    writer.StartMessage(6);                        // GameDataTo
                    writer.Write(AmongUsClient.Instance.GameId);
                    writer.WritePacked(p.OwnerId);
                    writer.StartMessage(2);                        // RPC
                    writer.WritePacked(p.NetId);
                    writer.Write((byte)RpcCalls.SetName);
                    writer.Write(p.Data.NetId);
                    writer.Write(Tidy(item.Name));
                    writer.EndMessage();
                    writer.EndMessage();
                    count++;
                }
                if (count > 0) AmongUsClient.Instance.SendOrDisconnect(writer);
                writer.Recycle();
            });
        }

        private static string RolePrefix(PlayerControl p) =>
            cureMode && p.PlayerId == carrier ? L.T("[Científico] ")
                : knives.Contains(p.PlayerId) ? L.T("[Capitán] ") : PoliceTag(p);

        // Sin nombres, la etiqueta [Policía] ocupa su lugar
        private static string PoliceTag(PlayerControl p) =>
            nameless.Contains(Key(p)) ? L.T("[Policía] ") : "";

        // Cambia el nombre solo en la pantalla de ese jugador (null = su nombre original)
        private static void PrivateName(PlayerControl p, string text)
        {
            if (!Originals.TryGetValue(Key(p), out var o)) return;
            string name = Tidy(text ?? RolePrefix(p) + Display(p, o.Name));
            shown[p.PlayerId] = name;
            if (Settings.BatchNames && !IsFreeplay && !p.AmOwner)
            {
                Batch[p.PlayerId] = (p, name);   // si hay dos avisos seguidos, vale el último
                return;
            }
            Rpcs.Enqueue(() =>
            {
                if (!Alive(p)) return;
                if (p.AmOwner) { p.SetName(name); return; }
                var writer = AmongUsClient.Instance.StartRpcImmediately(
                    p.NetId, (byte)RpcCalls.SetName, SendOption.Reliable, p.OwnerId);
                writer.Write(p.Data.NetId);
                writer.Write(name);
                AmongUsClient.Instance.FinishRpcImmediately(writer);
            });
        }

        private static void ReviveAsPolice(PlayerControl p, bool teleport = true)
        {
            if (!Originals.TryGetValue(Key(p), out var o)) return;
            Zombies.Remove(p.PlayerId);
            if (p.PlayerId == redeemer) redeemer = -1;   // curar a otro no quita la oportunidad
            immune = p.PlayerId;
            immuneTime = Settings.ImmuneTime;
            // Reaparece en un conducto al azar (si el mapa no tuviera, en el punto inicial)
            var vents = new List<Vent>();
            var all = ShipStatus.Instance.AllVents;
            if (all != null)
                for (int i = 0; i < all.Length; i++)
                    if (all[i] != null && !IsBrokenVent(all[i])) vents.Add(all[i]);
            Vector2 spawn = ShipStatus.Instance.InitialSpawnCenter;
            if (vents.Count > 0)
            {
                var vent = vents[Rng.Next(vents.Count)];
                Vector3 position = vent.transform.position;
                spawn = new Vector2(position.x, position.y);
                if (teleport) Plugin.Logger.LogInfo($"Reaparición en el ducto: {vent.name} {spawn.x:0.0};{spawn.y:0.0}");
            }
            if (teleport) Rpcs.Enqueue(() => { if (Alive(p)) p.NetTransform.RpcSnapTo(spawn); });
            Dress(p, Blue, OrNone(Plugin.PoliceSkin.Value, o.Skin), o.Visor);
            RemoveHat(p);
            GiveTasks(p);
            Rename(p, "", NoticeText(p));
            if (dropLabel != null) RefreshNotice(p);
            Rpcs.Enqueue(() => { if (Alive(p)) SetStats(p, false); });
        }

        // El ducto de Administración de Polus deja al jugador fuera del mapa
        private static bool IsBrokenVent(Vent vent) =>
            IsPolus && vent.name.IndexOf("Admin", StringComparison.OrdinalIgnoreCase) >= 0;

        // ── Campaña y modo cura ──
        private const float MedRadius = 2.5f;
        private static int chapter = -1, carrier = -1;
        private static bool cureMode;
        private static float cureCooldown, cureContact;
        private static readonly Dictionary<byte, float> medTime = new();
        private static readonly Dictionary<byte, int> medMark = new();
        private static string campaignResult;

        private static bool HasCure(PlayerControl p) => cureMode && p.PlayerId == carrier && cureCooldown <= 0f;

        private static bool InMedBay(PlayerControl p)
        {
            var scanner = ShipStatus.Instance.MedScanner;
            if (scanner == null || p.inVent) return false;
            Vector3 center = scanner.transform.position;
            return Vector2.Distance(p.GetTruePosition(), new Vector2(center.x, center.y)) <= MedRadius;
        }

        private static void CureTick(float dt, List<PlayerControl> survivors, List<PlayerControl> zombies)
        {
            if (!cureMode) return;
            var holder = survivors.Find(p => p.PlayerId == carrier);
            if (holder == null)
            {
                carrier = -1;   // infectado o desconectado: la cura se pierde
                foreach (var p in survivors)
                {
                    byte id = p.PlayerId;
                    if (knives.Contains(id) || carriers.ContainsKey(id) || !InMedBay(p))   // con cuchillo no se consigue la cura
                    {
                        medTime.Remove(id);
                        if (medMark.Remove(id)) RefreshNotice(p);
                        continue;
                    }
                    medTime.TryGetValue(id, out float time);
                    time += dt;
                    medTime[id] = time;
                    if (time >= Settings.CureWait)
                    {
                        carrier = id;
                        cureCooldown = 0f;
                        cureContact = 0f;
                        var waiting = survivors.FindAll(w => medMark.ContainsKey(w.PlayerId));
                        medTime.Clear();
                        medMark.Clear();
                        foreach (var w in waiting) RefreshNotice(w);
                        DressRole(p);
                        RefreshNotice(p);
                        return;
                    }
                    int mark = Mathf.CeilToInt((Settings.CureWait - time) / 5f) * 5;
                    if (medMark.TryGetValue(id, out int shown) && shown == mark) continue;
                    medMark[id] = mark;
                    RefreshNotice(p);
                }
                return;
            }

            if (cureCooldown > 0f)
            {
                cureCooldown -= dt;
                if (cureCooldown <= 0f) RefreshNotice(holder);
                return;
            }

            var target = Toucher(holder, zombies);
            if (target == null) { cureContact = 0f; return; }
            cureContact += dt;
            if (cureContact < Settings.ContactTime) return;

            cureContact = 0f;
            cureCooldown = Settings.CureRecharge;
            ReviveAsPolice(target, false);
            zombies.Remove(target);
            survivors.Add(target);
            RefreshNotice(holder);
        }

        // ── Puertas de Skeld ──
        private static float doorTimer;
        private static readonly SystemTypes[] DoorRooms =
        {
            SystemTypes.Cafeteria, SystemTypes.Storage, SystemTypes.MedBay, SystemTypes.UpperEngine,
            SystemTypes.LowerEngine, SystemTypes.Security, SystemTypes.Electrical
        };

        private static void DoorTick(float dt)
        {
            if (!Settings.Doors || !AllowsDoors) return;
            doorTimer -= dt;
            if (doorTimer > 0f) return;
            doorTimer = Settings.DoorInterval;

            var rooms = new List<SystemTypes>(DoorRooms);
            for (int i = 0; i < Settings.DoorCount && rooms.Count > 0; i++)
            {
                var room = rooms[Rng.Next(rooms.Count)];
                rooms.Remove(room);
                Rpcs.Enqueue(() => { if (ShipStatus.Instance != null) ShipStatus.Instance.RpcCloseDoorsOfType(room); });
            }
        }

        // Cuenta regresiva en los nombres y, al llegar a cero, aparece el paciente cero
        private static void HeadStartTick(float dt)
        {
            // La cuenta se detiene mientras queden envíos: así nadie ve el aviso con menos tiempo del que dice
            if (Rpcs.Count > 0) return;
            grace -= dt;
            var alive = Players().FindAll(p => !p.Data.IsDead);
            if (grace > 0f)
            {
                if (!hidden && nextMark > 0 && grace <= nextMark)   // en modo oculto no se avisa
                {
                    foreach (var p in alive) PrivateName(p, L.T("[Zombie en {0}s]", nextMark));
                    nextMark -= 5;
                }
                return;
            }
            // Se fueron casi todos durante la cuenta: se cierra la ronda en vez de dejarla colgada
            if (alive.Count < 2) { Finish(false, L.T("no quedan jugadores suficientes")); return; }

            var pool = new List<PlayerControl>(alive);
            var marked = pool.FindAll(p => NextAlphas.Contains(Key(p)));   // elegidos a mano
            // En la prueba de extracción tú sigues siendo policía
            if (drainNow) { pool.RemoveAll(p => p.AmOwner); marked.RemoveAll(p => p.AmOwner); }
            int count = Mathf.Clamp(MaxZombies, 1, Math.Max(1, pool.Count - 1));
            for (int i = 0; i < count; i++)
            {
                PlayerControl pick;
                if (marked.Count > 0) { pick = marked[0]; marked.RemoveAt(0); }
                else if (Settings.AlphaByTurns)
                {
                    var waiting = pool.FindAll(p => !HadTurn.Contains(Key(p)));
                    if (waiting.Count == 0) { HadTurn.Clear(); waiting = pool; }
                    pick = waiting[Rng.Next(waiting.Count)];
                }
                else pick = pool[Rng.Next(pool.Count)];

                HadTurn.Add(Key(pick));
                patientZero.Add(NameOf(pick));
                if (hidden) carriers[pick.PlayerId] = carrierTime;   // por fuera sigue igual
                else Infect(pick);
                pool.Remove(pick);
            }
            NextAlphas.Clear();
            if (!hidden) AnnounceFirstZombie();   // oculto: se anuncia al verse el primer zombie
            foreach (var p in pool) PrivateName(p, null);
            pending = false;
            grace = hidden ? 0f : 3f;
            if (drainNow) { drainNow = false; TimeLeft = 5f; }
        }

        // Rugido y panel: una sola señal en el nombre del anfitrión, que leen los clientes con el mod
        private static void AnnounceFirstZombie()
        {
            var first = new List<byte>();
            foreach (var p in Players())
                if (IsZombie(p)) first.Add(p.PlayerId);
            Hud.Announce(first, TimeLeft);

            var me = PlayerControl.LocalPlayer;
            if (IsFreeplay || me == null || !Originals.TryGetValue(Key(me), out var o)) return;
            hostMarks = roundSignal + Hud.Signal(TimeLeft, first) + rescueMark;
            me.RpcSetName(Tidy((IsZombie(me) ? Tag : RolePrefix(me)) + Display(me, o.Name) + hostMarks));
        }

        // ── Infección oculta: el portador se ve y juega como policía, pero ya contagia ──
        private static float carrierTime, carrierWait;   // se fijan al empezar la ronda
        private static bool hidden, announced;
        private static readonly Dictionary<byte, float> carriers = new();         // portador → segundos restantes
        private static readonly Dictionary<byte, int> carrierMark = new();
        private static readonly Dictionary<byte, float> carrierContact = new();   // policía → tiempo junto a un portador

        private static readonly Dictionary<byte, float> carrierBusy = new();      // portador → aviso "Infectando..."
        private const float BusyHold = 1f;   // evita que el aviso parpadee y llene la cola de envíos

        private static float WaitLeft(float left) => carrierWait - (carrierTime - left);

        private static void CarrierTick(float dt, List<PlayerControl> survivors, List<PlayerControl> zombies)
        {
            if (carriers.Count == 0) return;
            foreach (var p in survivors.FindAll(s => carriers.ContainsKey(s.PlayerId)))
            {
                byte id = p.PlayerId;
                float left = carriers[id] - dt;
                if (left <= 0f)
                {
                    Infect(p);   // desde aquí es un zombie normal
                    survivors.Remove(p);
                    zombies.Add(p);
                    continue;
                }
                carriers[id] = left;
                // Negativo mientras espera para contagiar; positivo cuando ya puede
                float wait = WaitLeft(left);
                int mark = wait > 0f ? -Mathf.CeilToInt(wait / 5f) * 5 : Mathf.CeilToInt(left / 5f) * 5;
                if (carrierMark.TryGetValue(id, out int shownMark) && shownMark == mark) continue;
                carrierMark[id] = mark;
                RefreshNotice(p);   // aviso privado: solo lo ve el portador
            }

            // Contagia como la maldición (mismo contacto e incubación), pero vivo y sin límite de usos
            var sources = survivors.FindAll(s => carriers.TryGetValue(s.PlayerId, out float left) && WaitLeft(left) <= 0f);
            var touching = new HashSet<byte>();
            foreach (var s in survivors)
            {
                byte id = s.PlayerId;
                bool safe = carriers.ContainsKey(id) || incubation.ContainsKey(id) || HasCure(s) ||
                    (immuneTime > 0f && id == immune);
                var source = safe ? null : Toucher(s, sources);
                if (source == null) { carrierContact.Remove(id); continue; }
                touching.Add(source.PlayerId);
                carrierContact.TryGetValue(id, out float t);
                t += dt;
                if (t < Settings.HiddenContact) { carrierContact[id] = t; continue; }

                carrierContact.Remove(id);
                incubation[id] = incubationTotal[id] = Settings.HiddenIncubation;
                incubationMark.Remove(id);
                curser[id] = source;   // el portador ve la cuenta sobre su víctima
            }

            // El nombre del portador se amplía mientras está infectando
            foreach (var p in sources)
            {
                byte id = p.PlayerId;
                bool was = carrierBusy.TryGetValue(id, out float hold);
                hold = touching.Contains(id) ? BusyHold : hold - dt;
                if (hold > 0f) carrierBusy[id] = hold;
                else carrierBusy.Remove(id);
                if (was != hold > 0f) RefreshNotice(p);
            }
        }

        // ── Control manual desde la pestaña Jugadores ──
        private static readonly HashSet<int> NextAlphas = new();   // se conservan entre rondas
        private static readonly HashSet<int> HadTurn = new();

        public static List<PlayerControl> Roster() => Players();
        // ── Juego limpio: límites que el propio anfitrión no puede saltarse online ──
        public static bool RoundLocked => Active && !IsFreeplay;
        public static bool CanAct => IsHost && Active && !pending && IsFreeplay && evacTimer <= 0f && victoryTimer <= 0f;

        // Freeplay: probar la extracción real sin esperar toda la ronda
        // El botón prepara solo la prueba, así que basta con estar en Freeplay en Polus
        private static bool drainNow;   // falta que aparezca el primer zombie para bajar el reloj
        public static bool CanDrain => IsHost && IsFreeplay && ShipStatus.Instance != null && IsPolus &&
            !(Active && (evacTimer > 0f || victoryTimer > 0f));

        // Por qué el botón está apagado; null si se puede usar
        public static string DrainBlock()
        {
            if (!IsPolus) return L.T("Solo funciona en Polus.");
            return CanDrain ? null : L.T("La extracción ya está en marcha.");
        }

        public static void DrainToExtraction()
        {
            if (!CanDrain) return;
            var me = PlayerControl.LocalPlayer;
            // Sin prueba en marcha (o si eres zombie y no podrías evacuar) se empieza una nueva
            if (!Active || (!pending && me != null && IsZombie(me)))
            {
                Stop();
                Settings.Enabled = true;
                Begin();
            }
            if (!Active)
            {
                Plugin.Logger.LogError("Extracción de prueba: la ronda no pudo empezar.");
                return;
            }
            // Solo para esta prueba: no cambia tus ajustes
            extraction = true;
            cureMode = false;
            timeWin = false;
            rescueOn = false;   // sin esto, el rescate sin pedir sumaría tiempo
            Rescue.Clear();
            if (pending) { drainNow = true; grace = 0f; }
            else TimeLeft = 5f;
        }

        // Nunca más zombies que los configurados, ni más de la mitad de los jugadores
        public static int MaxZombies =>
            Mathf.Clamp(Settings.ZombieCount, 1, Math.Max(1, Math.Min(5, Players().Count / 2)));
        public static int ZombiesAlive => Players().FindAll(p => !p.Data.IsDead && IsZombie(p)).Count;
        public static string NameOf(PlayerControl p) =>
            Originals.TryGetValue(Key(p), out var o) ? o.Name : p.Data.PlayerName;
        public static int MarkedCount => Players().FindAll(p => NextAlphas.Contains(Key(p))).Count;
        public static bool IsMarked(PlayerControl p) => NextAlphas.Contains(Key(p));

        // Devuelve false si ya están marcados todos los alfas permitidos
        public static bool ToggleMark(PlayerControl p)
        {
            if (NextAlphas.Remove(Key(p))) return true;
            var present = new HashSet<int>();
            foreach (var other in Players()) present.Add(Key(other));
            NextAlphas.IntersectWith(present);   // se descartan las marcas de quienes se fueron
            if (NextAlphas.Count >= MaxZombies) return false;
            NextAlphas.Add(Key(p));
            return true;
        }

        public static void ForceInfect(PlayerControl p)
        {
            if (CanAct && !IsZombie(p) && !p.Data.IsDead) Infect(p);
        }

        public static void ForceCure(PlayerControl p)
        {
            // Nunca se cura al último zombie: la ronda terminaría
            if (CanAct && IsZombie(p) && ZombiesAlive > 1) ReviveAsPolice(p, false);
            else if (CanAct && IsIncubating(p)) CancelCurse(p);
        }

        public static bool IsIncubating(PlayerControl p) => incubation.ContainsKey(p.PlayerId);

        // Maldición manual: la cuenta solo la ve la víctima
        public static void ForceCurse(PlayerControl p)
        {
            if (!CanAct || IsZombie(p) || p.Data.IsDead || IsIncubating(p) || carriers.ContainsKey(p.PlayerId)) return;
            incubation[p.PlayerId] = incubationTotal[p.PlayerId] = Settings.Incubation;
            incubationMark.Remove(p.PlayerId);
            curser.Remove(p.PlayerId);   // desde el menú no hay fantasma: solo lo ve el infectado
        }

        private static void CancelCurse(PlayerControl p)
        {
            byte id = p.PlayerId;
            incubation.Remove(id);
            incubationMark.Remove(id);
            if (curser.TryGetValue(id, out var viewer)) ViewerName(viewer, p, RolePrefix(p) + Display(p, NameOf(p)));
            curser.Remove(id);
            RefreshNotice(p);
            Rpcs.Enqueue(() => { if (Alive(p)) SetStats(p, false); });
        }

        // ── Frenesí final: en el último minuto los zombies pierden la desventaja de velocidad ──
        private static bool frenzy;
        private static float frenzyNameTimer;

        private static void FrenzyTick(float dt, List<PlayerControl> zombies)
        {
            if (!frenzy)
            {
                if (TimeLeft > Settings.FrenzyTime || Settings.ZombieSpeed >= 1f) return;
                frenzy = true;
                frenzyNameTimer = 5f;
                RefreshVision();   // primero la velocidad, luego los avisos
                foreach (var z in zombies)
                {
                    var target = z;
                    PrivateName(target, L.T("[¡Frenesí!]"));
                }
                return;
            }
            if (frenzyNameTimer <= 0f) return;
            frenzyNameTimer -= dt;
            if (frenzyNameTimer <= 0f)
                foreach (var z in zombies)
                    PrivateName(z, z.PlayerId == redeemer ? L.T("[Infecta y revive]") : Tag + Display(z, NameOf(z)));
        }

        // ── Aviso de último superviviente ──
        private static int lastId = -1;
        private static float lastTimer;
        private static string dropLabel;   // último aviso de extracción, p. ej. "Dropship 30s"

        private static void LastSurvivorTick(float dt, List<PlayerControl> survivors)
        {
            if (survivors.Count != 1)
            {
                // Volvió a haber más policías: quien tenía el aviso recupera su texto normal
                if (lastTimer > 0f)
                {
                    var old = survivors.Find(p => p.PlayerId == lastId);
                    if (old != null) { lastTimer = 0f; RefreshNotice(old); }
                }
                lastId = -1;
                lastTimer = 0f;
                return;
            }

            var last = survivors[0];
            if (last.PlayerId != lastId)
            {
                lastId = last.PlayerId;
                lastTimer = 5f;
                RefreshNotice(last);
            }
            else if (lastTimer > 0f)
            {
                lastTimer -= dt;
                if (lastTimer <= 0f) RefreshNotice(last);
            }
        }

        // ── Cuchillo de un solo uso ──
        private static readonly HashSet<byte> knives = new();      // quién tiene uno ahora
        private static readonly HashSet<byte> knifeOwners = new(); // quién ya recibió uno
        private static readonly Dictionary<byte, byte> killedBy = new();   // zombie muerto → quien lo mató

        private static bool IsProtected(PlayerControl ghost, PlayerControl p) =>
            Settings.KillerImmune && killedBy.TryGetValue(ghost.PlayerId, out byte killer) && killer == p.PlayerId;

        // Un único texto con todo lo que ese policía debe saber, para que no se tapen entre sí
        private static void RefreshNotice(PlayerControl p)
        {
            PrivateName(p, NoticeText(p));
            // Solo el fantasma que lo maldijo ve también el estado sobre su cabeza
            if (incubation.ContainsKey(p.PlayerId) && incubationMark.TryGetValue(p.PlayerId, out int left)
                && curser.TryGetValue(p.PlayerId, out var ghost))
                ViewerName(ghost, p, "[" + L.T("Infectado {0}s", left) + "]");
        }

        private static string NoticeText(PlayerControl p)
        {
            var parts = new List<string>();
            if (cureMode && p.PlayerId == carrier)
                parts.Add(cureCooldown > 0f ? L.T("Recargando cura") : L.T("Tienes la cura"));
            else if (cureMode && medMark.TryGetValue(p.PlayerId, out int wait))
                parts.Add(L.T("Cura en {0}s", wait));
            if (incubation.ContainsKey(p.PlayerId) && incubationMark.TryGetValue(p.PlayerId, out int mark))
                parts.Add(L.T("Infectado {0}s", mark));
            if (carriers.ContainsKey(p.PlayerId) && carrierMark.TryGetValue(p.PlayerId, out int hiddenLeft))
                parts.Add(hiddenLeft < 0 ? L.T("Contagias en {0}s", -hiddenLeft) : L.T("Portador {0}s", hiddenLeft));
            if (carriers.ContainsKey(p.PlayerId) && carrierBusy.ContainsKey(p.PlayerId)) parts.Add(L.T("Infectando..."));
            if (knives.Contains(p.PlayerId) && knifeNotice.ContainsKey(p.PlayerId)) parts.Add(L.T("Cuchillo"));
            if (p.PlayerId == lastId && lastTimer > 0f) parts.Add(L.T("¡Último!"));
            if (dropLabel != null) parts.Add(dropLabel);
            string text = parts.Count == 0 ? null : $"[{string.Join(" · ", parts)}]";
            // El encargo del rescate ocupa el lugar del nombre; los demás avisos van detrás
            string call = null;
            if (rescueOn && p.PlayerId == caller)
            {
                if (!rescueDone && callerMark != 0)
                    call = callerMark < 0 ? L.T("[Comms] ¡Quédate 3s!") : L.T("[Comms] ¡Pide el rescate! {0}s", callerMark);
                else if (thanksTimer > 0f) call = L.T("[¡Rescate pedido!]");
            }
            if (call != null) text = text == null ? call : call + " " + text;
            return text;
        }

        private static bool FinishedTasks(PlayerControl p)
        {
            if (p.Data.Role != null && p.Data.Role.IsImpostor) return false;
            var tasks = p.Data.Tasks;
            if (tasks == null || tasks.Count == 0) return false;
            for (int i = 0; i < tasks.Count; i++)
                if (!tasks[i].Complete) return false;
            return true;
        }

        // Apariencia de un policía según lo que tenga: cura, cuchillo o nada
        private static void DressRole(PlayerControl p)
        {
            if (cureMode && p.PlayerId == carrier)
            {
                Dress(p, White, ScientistSkin, null);
                Rename(p, L.T("[Científico] "), NoticeText(p));
            }
            else if (knives.Contains(p.PlayerId))
            {
                Dress(p, Gray, CaptainSkin, null);
                Rename(p, L.T("[Capitán] "), NoticeText(p));
            }
            else
            {
                Dress(p, Blue, OrNone(Plugin.PoliceSkin.Value, "skin_None"), null);
                Rename(p, "", NoticeText(p));
            }
        }

        private static readonly Dictionary<byte, float> knifeNotice = new();   // segundos que queda el aviso

        private static void KnifeTick(List<PlayerControl> survivors, List<PlayerControl> zombies)
        {
            if (!Settings.Knife) return;
            // El aviso "Cuchillo" dura 5 s: después basta con el traje
            foreach (var p in survivors)
            {
                if (!knifeNotice.TryGetValue(p.PlayerId, out float left)) continue;
                left -= Time.fixedDeltaTime;
                if (left > 0f) { knifeNotice[p.PlayerId] = left; continue; }
                knifeNotice.Remove(p.PlayerId);
                RefreshNotice(p);
            }
            if (knifeOwners.Count < Settings.KnifeCount)
            {
                var next = survivors.Find(p => !knifeOwners.Contains(p.PlayerId) &&
                    !(cureMode && p.PlayerId == carrier) &&
                    !carriers.ContainsKey(p.PlayerId) && FinishedTasks(p));   // el Científico no recibe cuchillo
                if (next != null)
                {
                    knifeOwners.Add(next.PlayerId);
                    knives.Add(next.PlayerId);
                    knifeNotice[next.PlayerId] = 5f;
                    DressRole(next);       // los demás ven la etiqueta
                    RefreshNotice(next);   // él ve su propio aviso
                    return;
                }
            }

            foreach (var holder in survivors.FindAll(p => knives.Contains(p.PlayerId)))
            {
                var victim = Toucher(holder, zombies);
                if (victim == null) continue;
                knives.Remove(holder.PlayerId);
                holder.RpcMurderPlayer(victim, true);   // muerte vanilla ordenada por el anfitrión
                killedBy[victim.PlayerId] = holder.PlayerId;
                var ghost = victim;
                Rpcs.Enqueue(() => { if (Alive(ghost)) SetStats(ghost, false); });
                zombies.Remove(victim);
                DressRole(holder);   // sin cuchillo recupera su apariencia anterior
                RefreshNotice(holder);
            }
        }

        // ── Maldición del fantasma e incubación ──
        private static readonly Dictionary<byte, PlayerControl> curser = new();   // víctima → fantasma

        // Cambia el nombre de "target" únicamente en la pantalla de "viewer"
        private static void ViewerName(PlayerControl viewer, PlayerControl target, string name)
        {
            name = Tidy(name);
            Rpcs.Enqueue(() =>
            {
                if (!Alive(viewer) || !Alive(target)) return;
                if (viewer.AmOwner) { target.SetName(name); return; }
                var writer = AmongUsClient.Instance.StartRpcImmediately(
                    target.NetId, (byte)RpcCalls.SetName, SendOption.Reliable, viewer.OwnerId);
                writer.Write(target.Data.NetId);
                writer.Write(name);
                AmongUsClient.Instance.FinishRpcImmediately(writer);
            });
        }
        private static readonly Dictionary<byte, float> incubation = new();
        private static readonly Dictionary<byte, float> incubationTotal = new();
        private static readonly Dictionary<byte, int> incubationMark = new();
        private static readonly Dictionary<byte, float> curseProgress = new();
        private static readonly Dictionary<byte, float> curseMessage = new();   // "Maldición usada"
        private static readonly Dictionary<byte, int> curseState = new();
        private static readonly HashSet<byte> curseDone = new();               // sin usos
        private static readonly Dictionary<byte, int> curseUses = new();

        private static bool ThreatRemains(List<PlayerControl> survivors) =>
            survivors.Exists(p => incubation.ContainsKey(p.PlayerId) || carriers.ContainsKey(p.PlayerId)) ||
            (Settings.Curse && Players().Exists(g => IsZombie(g) && g.Data.IsDead && !curseDone.Contains(g.PlayerId)
                && survivors.Exists(p => !IsProtected(g, p))));   // solo si le queda a quién maldecir

        private static void GhostNotice(PlayerControl ghost, int state, string text)
        {
            if (curseState.TryGetValue(ghost.PlayerId, out int old) && old == state) return;
            curseState[ghost.PlayerId] = state;
            PrivateName(ghost, text);
        }

        private static void CurseTick(float dt, List<PlayerControl> survivors)
        {
            if (!Settings.Curse) return;
            foreach (var ghost in Players())
            {
                byte id = ghost.PlayerId;
                if (!IsZombie(ghost) || !ghost.Data.IsDead) continue;

                // Pausa de 5 s con "Maldición usada" antes de seguir
                if (curseMessage.TryGetValue(id, out float left))
                {
                    left -= dt;
                    if (left > 0f) { curseMessage[id] = left; continue; }
                    curseMessage.Remove(id);
                    curseState.Remove(id);
                    if (curseDone.Contains(id)) PrivateName(ghost, Tag + Display(ghost, NameOf(ghost)));   // vuelve a su etiqueta
                    continue;
                }
                if (curseDone.Contains(id)) continue;

                Vector2 position = ghost.GetTruePosition();
                var target = survivors.Find(p => !p.inVent && !incubation.ContainsKey(p.PlayerId) && !carriers.ContainsKey(p.PlayerId) &&
                    !(immuneTime > 0f && p.PlayerId == immune) && !IsProtected(ghost, p) && Vector2.Distance(position, p.GetTruePosition()) <= Settings.GhostRange);
                if (target == null)
                {
                    curseProgress.Remove(id);
                    bool nearKiller = survivors.Exists(p => IsProtected(ghost, p) &&
                        Vector2.Distance(position, p.GetTruePosition()) <= Settings.GhostRange);
                    if (nearKiller) GhostNotice(ghost, 4, L.T("[A tu asesino no]"));
                    else GhostNotice(ghost, 1, L.T("[Infecta a un policía]"));
                    continue;
                }

                GhostNotice(ghost, 2, L.T("[Infectando... ]"));
                curseProgress.TryGetValue(id, out float time);
                time += dt;
                if (time < Settings.CurseContact) { curseProgress[id] = time; continue; }

                incubation[target.PlayerId] = incubationTotal[target.PlayerId] = Settings.Incubation;
                curser[target.PlayerId] = ghost;
                curseProgress.Remove(id);
                curseUses.TryGetValue(id, out int used);
                curseUses[id] = used + 1;
                if (used + 1 >= Settings.CursesPerGhost) curseDone.Add(id);
                curseMessage[id] = 5f;
                GhostNotice(ghost, 3, L.T("[Maldición usada]"));
            }
        }

        private static void IncubationTick(float dt, List<PlayerControl> survivors)
        {
            foreach (var p in new List<PlayerControl>(survivors))
            {
                byte id = p.PlayerId;
                if (!incubation.TryGetValue(id, out float left)) continue;
                left -= dt;
                if (left <= 0f)
                {
                    curser.TryGetValue(id, out var author);   // quién maldijo, si se sabe
                    Infect(p, author);
                    survivors.Remove(p);
                    continue;
                }
                incubation[id] = left;

                // Aviso y pérdida de visión cada 5 segundos.
                // A propósito se aplica aunque LowVision esté apagado: simula la pérdida de noción
                int mark = Mathf.CeilToInt(left / 5f) * 5;
                if (incubationMark.TryGetValue(id, out int shown) && shown == mark) continue;
                incubationMark[id] = mark;
                RefreshNotice(p);
                float vision = Mathf.Lerp(Settings.ZombieVision, 1f, left / incubationTotal[id]);
                var target = p;
                Rpcs.Enqueue(() => { if (Alive(target)) SetStats(target, false, vision); });
            }
        }

        private static float hostRecheck;

        // Por si el traje del anfitrión no llegó a dibujarse: se vuelve a poner una vez
        private static void HostOutfitTick(float dt)
        {
            if (hostRecheck <= 0f) return;
            hostRecheck -= dt;
            var me = PlayerControl.LocalPlayer;
            if (hostRecheck > 0f || me == null || IsZombie(me) || knives.Contains(me.PlayerId) ||
                (cureMode && me.PlayerId == carrier)) return;
            SendSkin(me, OrNone(Plugin.PoliceSkin.Value, "skin_None"));
            RemoveHat(me);
        }

        public static void Tick(float dt)
        {
            if (!Active || !IsHost || ShipStatus.Instance == null) return;
            // Partida ya decidida: nada más puede tocar los nombres
            if (endTimer > 0f) { EndTick(dt); return; }
            HostOutfitTick(dt);

            // Evacuación en curso: el resultado ya está decidido, solo se espera la animación
            if (evacTimer > 0f)
            {
                evacTimer -= dt;
                PurgeTick(dt);
                if (evacTimer <= 0f) Finish(false, L.T("escaparon en el Dropship"));
                return;
            }

            // Escena de victoria zombie en curso: se espera a que termine
            if (victoryTimer > 0f)
            {
                victoryTimer -= dt;
                if (victoryTimer <= 0f) Finish(true, victoryReason);
                return;
            }

            if (pending) { HeadStartTick(dt); return; }
            DoorTick(dt);
            if (immuneTime > 0f) immuneTime -= dt;

            var zombies = new List<PlayerControl>();
            var survivors = new List<PlayerControl>();
            foreach (var p in Players())
            {
                if (p.Data.IsDead) continue;
                (IsZombie(p) ? zombies : survivors).Add(p);
            }

            // Oculto: música, panel y rugido esperan al primer zombie visible
            if (hidden && !announced && zombies.Count > 0)
            {
                announced = true;
                AnnounceFirstZombie();
                var mine = PlayerControl.LocalPlayer;   // el anuncio cambió el nombre del anfitrión: repone su aviso
                if (mine != null && (carriers.ContainsKey(mine.PlayerId) || incubation.ContainsKey(mine.PlayerId) ||
                    (mine.PlayerId == caller && !IsZombie(mine))))
                    RefreshNotice(mine);
            }

            if (survivors.Count == 0) { Finish(true, L.T("todos fueron infectados")); return; }
            if (zombies.Count == 0 && !ThreatRemains(survivors)) { Finish(false, L.T("no quedan zombies")); return; }

            TimeLeft -= dt;
            if (extraction)
            {
                RescueTick(dt, survivors);
                // Aviso sobre la cabeza de los policías
                if (nextAlert < Alerts.Length && TimeLeft <= Alerts[nextAlert])
                {
                    dropLabel = L.T("Nave {0}s", Alerts[nextAlert]);
                    foreach (var p in survivors) RefreshNotice(p);
                    nextAlert++;
                }
                if (TimeLeft <= 0f)
                {
                    var escaped = survivors.FindAll(p => InZone(p));
                    if (escaped.Count > 0) BeginEvacuation(escaped);
                    else Finish(true, L.T("nadie llegó al Dropship"));
                    return;
                }
            }
            else
            {
                if (TimeLeft <= 0f)
                {
                    Finish(!timeWin, timeWin ? L.T("se agotó el tiempo") : L.T("no terminaron a tiempo"));
                    return;
                }
            }
            LastSurvivorTick(dt, survivors);
            FrenzyTick(dt, zombies);

            // Solo cuentan policías vivos: fantasmas, zombies y desconectados quedan fuera
            if (taskWin && AllTasksDone(survivors)) { Finish(false, L.T("completaron las tareas")); return; }

            if (grace > 0f) { grace -= dt; return; }

            CarrierTick(dt, survivors, zombies);
            CurseTick(dt, survivors);
            IncubationTick(dt, survivors);
            if (survivors.Count > 0 && survivors.TrueForAll(p => incubation.ContainsKey(p.PlayerId) || carriers.ContainsKey(p.PlayerId)))
            {
                Finish(true, L.T("todos los policías están infectados"));
                return;
            }
            KnifeTick(survivors, zombies);
            CureTick(dt, survivors, zombies);

            foreach (var s in survivors)
            {
                if (carriers.ContainsKey(s.PlayerId)) continue;   // ya está infectado
                var source = HasCure(s) || (immuneTime > 0f && s.PlayerId == immune) ? null : Toucher(s, zombies);
                if (source == null) { Contact.Remove(s.PlayerId); continue; }
                Contact.TryGetValue(s.PlayerId, out float t);
                t += dt;
                if (t < Settings.ContactTime) { Contact[s.PlayerId] = t; continue; }

                // Se decide antes de infectar, para que su nombre no aparezca antes que el aviso
                bool chance = Settings.Revive && !redeemerAssigned;
                Infect(s, source, chance ? L.T("[Infecta y revive]") : null);
                if (!Settings.Revive) continue;
                if (source.PlayerId == redeemer)
                {
                    ReviveAsPolice(source);
                    zombies.Remove(source);
                }
                else if (chance)
                {
                    redeemerAssigned = true;
                    redeemer = s.PlayerId;
                }
            }
        }

        // Devuelve el zombie que está tocando al policía (con prioridad para quien puede revivir)
        private static PlayerControl Toucher(PlayerControl survivor, List<PlayerControl> zombies)
        {
            if (survivor.inVent) return null;
            PlayerControl found = null;
            Vector2 a = survivor.GetTruePosition();
            foreach (var z in zombies)
            {
                if (z.inVent) continue;
                Vector2 b = z.GetTruePosition();
                if (Vector2.Distance(a, b) > Settings.Distance ||
                    PhysicsHelpers.AnythingBetween(a, b, Constants.ShipAndObjectsMask, false)) continue;
                if (z.PlayerId == redeemer) return z;
                found ??= z;
            }
            return found;
        }

        // Solo cuentan las tareas de supervivientes que no sean impostores (sus tareas son falsas)
        private static bool AllTasksDone(List<PlayerControl> survivors)
        {
            int total = 0;
            foreach (var p in survivors)
            {
                if (p.Data.Role != null && p.Data.Role.IsImpostor) continue;
                var tasks = p.Data.Tasks;
                if (tasks == null) return false;
                for (int i = 0; i < tasks.Count; i++)
                {
                    total++;
                    if (!tasks[i].Complete) return false;
                }
            }
            return total > 0;
        }

        // ── Solicitud de rescate en Comunicaciones ──
        private static bool rescueOn, rescueDone;   // se fija al empezar; una sola vez por ronda
        private static float rescueWindow, rescueHeld, addedTime, thanksTimer;
        private static int caller = -1, callerMark;
        private static string rescueMark = "";

        private static void ResetRescue()
        {
            rescueOn = extraction && Settings.RescueCall;
            rescueWindow = Settings.RescueWindow;
            rescueDone = false;
            rescueHeld = addedTime = thanksTimer = 0f;
            caller = -1;
            callerMark = 0;
            rescueMark = "";
            Rescue.Clear();
        }

        private static void RescueTick(float dt, List<PlayerControl> survivors)
        {
            if (!rescueOn) return;
            if (thanksTimer > 0f)
            {
                thanksTimer -= dt;
                if (thanksTimer <= 0f)
                {
                    // Pasó el "¡Rescate pedido!": vuelve su nombre
                    var thanked = survivors.Find(s => s.PlayerId == caller);
                    if (thanked != null) RefreshNotice(thanked);
                }
            }
            if (rescueDone) return;
            if (caller < 0)
            {
                if (TimeLeft > Rescue.Deadline + rescueWindow) return;
                // Ronda demasiado corta para dar tiempo a llegar: no hay solicitud
                if (TimeLeft <= Rescue.Deadline + Rescue.Hold) { rescueDone = true; return; }
            }

            var p = survivors.Find(s => s.PlayerId == caller);
            if (p == null)
            {
                // Sin elegido (o lo perdimos): se elige otro, sin reiniciar el plazo
                var pool = survivors.FindAll(s => !carriers.ContainsKey(s.PlayerId) && !incubation.ContainsKey(s.PlayerId));
                if (pool.Count == 0) pool = survivors;
                p = pool[Rng.Next(pool.Count)];
                // Si el anterior murió, recupera su nombre (si fue infectado, ya tiene el de zombie)
                var old = Players().Find(s => s.PlayerId == caller);
                caller = p.PlayerId;
                if (old != null && !IsZombie(old)) RefreshNotice(old);
                rescueHeld = 0f;
                callerMark = 0;
                SendRescue(Rescue.Pending, p.PlayerId);
            }

            rescueHeld = Rescue.InComms(p) ? rescueHeld + dt : 0f;
            bool success = rescueHeld >= Rescue.Hold;
            if (success || TimeLeft <= Rescue.Deadline)
            {
                rescueDone = true;
                if (success) thanksTimer = 3f;
                if (!success)
                {
                    TimeLeft += Rescue.Penalty;
                    addedTime += Rescue.Penalty;
                }
                SendRescue(success ? Rescue.Success : Rescue.Failed, p.PlayerId);
                RefreshNotice(p);
                return;
            }

            // -1 dentro de la sala; fuera, los segundos que quedan para pedirlo
            int mark = rescueHeld > 0f ? -1 : Mathf.CeilToInt((TimeLeft - Rescue.Deadline) / 5f) * 5;
            if (mark == callerMark) return;
            callerMark = mark;
            RefreshNotice(p);
        }

        // Efecto propio y aviso para invitados con el mod
        private static void SendRescue(int state, byte id)
        {
            Rescue.Set(state, id);
            var me = PlayerControl.LocalPlayer;
            if (IsFreeplay || me == null || !Originals.TryGetValue(Key(me), out var o)) return;
            if (rescueMark.Length > 0) hostMarks = hostMarks.Replace(rescueMark, "");
            rescueMark = Rescue.Signal(state, id);
            hostMarks += rescueMark;
            string name = (IsZombie(me) ? Tag : RolePrefix(me)) + Display(me, o.Name);
            Rpcs.Enqueue(() => { if (Alive(me)) SendHostName(me, name); });
            // El cambio anterior pisa el aviso propio del anfitrión: se repone
            if (!IsZombie(me)) RefreshNotice(me);
            else if (me.PlayerId == redeemer) PrivateName(me, L.T("[Infecta y revive]"));
        }

        private static float evacTimer;

        // Purga: al asomar el faro, los zombies que estén en el Dropship caen uno tras otro
        private const float PurgeAt = 1.9f;       // segundos desde el inicio de la escena
        private const float PurgeStep = 0.22f;    // separación entre muertes
        private const float PurgeWindow = 1.4f;   // todas caen dentro de este margen, antes del corte a negro
        private static List<PlayerControl> purge;
        private static float purgeWait, purgeGap;

        private static void PurgeTick(float dt)
        {
            if (Evacuation.Length - evacTimer < PurgeAt) return;
            if (purge == null)
            {
                purge = Players().FindAll(p => Alive(p) && !p.Data.IsDead && IsZombie(p) && InZone(p));
                Vector2 middle = ShipStatus.Instance.InitialSpawnCenter;
                purge.Sort((a, b) => Vector2.Distance(a.GetTruePosition(), middle)
                    .CompareTo(Vector2.Distance(b.GetTruePosition(), middle)));
                purgeGap = Mathf.Min(PurgeStep, PurgeWindow / Mathf.Max(1, purge.Count - 1));
                purgeWait = 0f;
            }
            purgeWait -= dt;
            if (purgeWait > 0f || purge.Count == 0) return;
            purgeWait += purgeGap;
            var zombie = purge[0];
            purge.RemoveAt(0);
            // Muere solo: la orden es la del cuchillo, pero el autor es el propio zombie y nadie más se mueve
            if (Alive(zombie) && !zombie.Data.IsDead) zombie.RpcMurderPlayer(zombie, true);
        }

        private static void BeginEvacuation(List<PlayerControl> escaped)
        {
            TimeLeft = 0f;
            evacTimer = Evacuation.Length;
            purge = null;
            var ids = new List<byte>();
            foreach (var p in escaped) ids.Add(p.PlayerId);
            Evacuation.Play(ids);

            // Aviso para invitados con el mod, igual que las otras señales
            var me = PlayerControl.LocalPlayer;
            if (IsFreeplay || me == null || !Originals.TryGetValue(Key(me), out var o)) return;
            hostMarks += Evacuation.Signal(ids);
            me.RpcSetName(Tidy((IsZombie(me) ? Tag : RolePrefix(me)) + Display(me, o.Name) + hostMarks));
        }

        private static float victoryTimer;
        private static string victoryReason;
        private static bool victoryShown;

        private static void BeginVictory(string reason)
        {
            victoryShown = true;
            victoryReason = reason;
            victoryTimer = Defeat.Length;
            Defeat.Play();

            // Aviso para invitados con el mod, igual que las otras señales
            var me = PlayerControl.LocalPlayer;
            if (IsFreeplay || me == null || !Originals.TryGetValue(Key(me), out var o)) return;
            hostMarks += Defeat.Signal;
            me.RpcSetName(Tidy((IsZombie(me) ? Tag : RolePrefix(me)) + Display(me, o.Name) + hostMarks));
        }

        // Margen entre devolver los nombres y cerrar la partida: los envíos pueden llegar desordenados
        private const float EndDelay = 1.5f, EndResendAt = 0.9f;   // segundos que quedan al repetirlos
        private static float endTimer;
        private static bool endResent, endZombiesWin;

        private static void RestoreEndNames()
        {
            foreach (var p in Players())
                if (Originals.TryGetValue(Key(p), out var o)) p.RpcSetName(Tidy(o.Name));
        }

        // Cada quien sale en la pantalla final con el atuendo de su bando, aunque el cambio
        // aún estuviera en la cola (último contagio, portadores, revividos)
        private static void DressForEnd(PlayerControl p, bool zombieSide)
        {
            if (!Originals.TryGetValue(Key(p), out var o)) return;
            var look = p.Data.DefaultOutfit;
            string skin, visor;
            if (zombieSide) { skin = ZombieSkin; visor = ZombieVisor; }
            else
            {
                visor = o.Visor;
                byte? role = null;
                if (cureMode && p.PlayerId == carrier) { skin = ScientistSkin; role = White; }
                else if (knives.Contains(p.PlayerId)) { skin = CaptainSkin; role = Gray; }
                else skin = OrNone(Plugin.PoliceSkin.Value, o.Skin);
                if (role.HasValue && look.ColorId != role.Value) SendColor(p, role.Value);
            }
            if (look.SkinId != skin) SendSkin(p, skin);
            if (look.VisorId != visor) SendVisor(p, visor);
            RemoveHat(p);   // deja solo un sombrero permitido
        }

        private static void EndTick(float dt)
        {
            // El margen empieza a contar cuando ya salieron todos los atuendos
            if (Rpcs.Count > 0) return;
            endTimer -= dt;
            if (!endResent && endTimer <= EndResendAt) { endResent = true; RestoreEndNames(); }
            if (endTimer > 0f) return;
            Active = false;
            GameManager.Instance.RpcEndGame(
                endZombiesWin ? GameOverReason.ImpostorsByKill : GameOverReason.CrewmatesByTask, false);
        }

        private static void Finish(bool zombiesWin, string reason)
        {
            // Primero la escena; cuando acaba se vuelve a llamar y se cierra la partida
            if (zombiesWin && !victoryShown) { BeginVictory(reason); return; }
            // En una partida real la ronda sigue "activa" (y congelada) hasta que EndTick la cierra
            if (IsFreeplay) Active = false;
            // Si ganan los zombies, portadores e incubando también son de su bando
            bool ZombieSide(PlayerControl p) => IsZombie(p) ||
                (zombiesWin && (incubation.ContainsKey(p.PlayerId) || carriers.ContainsKey(p.PlayerId)));
            resultMessage = (zombiesWin ? L.T("GANAN LOS ZOMBIES: ") : L.T("GANAN LOS SUPERVIVIENTES: ")) + reason;
            if (chapter >= 0 && !IsFreeplay) campaignResult = Campaign.Record(zombiesWin);
            chapter = -1;
            if (!IsFreeplay) BuildSummary();
            // La pantalla vanilla decide ganadores según el rol original; el resultado real va por chat
            if (IsFreeplay) { Restore(); return; }   // en Freeplay no se termina la partida: el resultado sale en el menú
            // Nada de la cola debe salir después de cerrar la partida: puede desconectar al anfitrión
            looks.Clear();
            Rpcs.Clear();
            Batch.Clear();
            // Terminó la partida: vuelven los nombres, para la pantalla final
            RestoreEndNames();
            // Los colores que aún esperaban en la cola se envían ya: la pantalla final se basa en ellos
            foreach (var p in Players())
            {
                bool zombieSide = ZombieSide(p);
                int color = p.Data.DefaultOutfit.ColorId;
                if (zombieSide && color != Green) p.RpcSetColor(Green);
                else if (!zombieSide && color == Green) p.RpcSetColor(Blue);
                DressForEnd(p, zombieSide);
            }
            endZombiesWin = zombiesWin;
            endResent = false;
            endTimer = EndDelay;
        }

        public static void Stop()
        {
            Active = false;
            if (IsFreeplay) Restore();
        }

        // La partida se cerró, por el mod o desde fuera (p. ej. un menú que fuerza la victoria):
        // la ronda se da por terminada. Los aspectos originales se devuelven después, en la sala
        public static void RoundEnded()
        {
            Active = false;
            running = false;
            pending = false;
            prepared = false;
            evacTimer = victoryTimer = endTimer = 0f;
            victoryShown = false;
            hostMarks = "";
            Rpcs.Clear();
            Batch.Clear();
            looks.Clear();
            Defeat.Clear();
            Evacuation.Clear();
        }

        // Freeplay: quita los cadáveres y revive a quienes murieron durante la prueba
        private static void ReviveAll()
        {
            var bodies = UnityEngine.Object.FindObjectsOfType<DeadBody>();
            for (int i = 0; i < bodies.Length; i++) UnityEngine.Object.Destroy(bodies[i].gameObject);
            foreach (var p in Players())
            {
                if (!p.Data.IsDead) continue;
                p.Revive();
                RoleManager.Instance.SetRole(p, RoleTypes.Crewmate);   // deja el rol de fantasma
            }
        }

        // Devuelve nombres y colores originales
        private static void Restore()
        {
            running = false;
            hostMarks = "";
            Effects.ClearBlood();
            if (Originals.Count == 0) return;
            if (IsFreeplay) ReviveAll();
            restoring = true;
            Rpcs.Clear();
            Batch.Clear();
            prepared = false;
            foreach (var kv in Originals) Previous[kv.Key] = kv.Value;
            foreach (var p in Players())
            {
                if (!Originals.TryGetValue(Key(p), out var o)) continue;
                var target = p;
                Rpcs.Enqueue(() => { if (Alive(target)) target.RpcSetName(Tidy(o.Name)); });
                Dress(target, o.Color, null, null);
                Rpcs.Enqueue(() => { if (Alive(target)) target.RpcSetSkin(o.Skin); });
                Rpcs.Enqueue(() => { if (Alive(target)) target.RpcSetVisor(o.Visor); });
                Rpcs.Enqueue(() => { if (Alive(target)) target.RpcSetHat(o.Hat); });
            }
            RestoreHostVision();
            foreach (var p in Players())
            {
                if (p.AmOwner || !Dimmed.Contains(p.OwnerId)) continue;
                var target = p;
                Rpcs.Enqueue(() => { if (Alive(target)) SetStats(target, false); });
            }
            if (IsFreeplay)
                foreach (var p in Players()) GiveTasks(p);
            // En Freeplay todo es local: se aplica al instante
            while (IsFreeplay && Rpcs.Count > 0) Rpcs.Dequeue()();
            looks.Clear();
            Originals.Clear();
            nameless.Clear();
            Zombies.Clear();
            Contact.Clear();
            shown.Clear();
        }

        private static void Reset()
        {
            running = false;
            endTimer = 0f;
            Effects.ClearBlood();
            RestoreHostVision();
            prepared = false;
            frenzy = false;
            Dimmed.Clear();
            Active = false;
            Zombies.Clear();
            Contact.Clear();
            looks.Clear();
            Originals.Clear();
            shown.Clear();
            nameless.Clear();
            Rpcs.Clear();
            Batch.Clear();
            resultMessage = null;
        }

        // Barra de tareas en "Nunca" mientras el modo esté activado (delataría a los zombies)
        private static int previousTaskBar = -1;   // lo que tenía el anfitrión antes

        private static void TaskBarTick()
        {
            var manager = GameOptionsManager.Instance;
            if (manager == null || manager.CurrentGameOptions == null) return;
            var options = manager.CurrentGameOptions;
            int hidden = (int)TaskBarMode.Invisible;
            int current = options.GetInt(Int32OptionNames.TaskBarMode);

            if (Settings.Enabled && current != hidden)
            {
                previousTaskBar = current;
                options.SetInt(Int32OptionNames.TaskBarMode, hidden);
            }
            else if (!Settings.Enabled && previousTaskBar >= 0)
            {
                options.SetInt(Int32OptionNames.TaskBarMode, previousTaskBar);
                previousTaskBar = -1;
            }
            else return;

            if (GameManager.Instance != null) GameManager.Instance.LogicOptions.SyncOptions();
        }

        public static void Housekeeping(float dt)
        {
            if (!IsHost) { restoring = false; Previous.Clear(); if (Originals.Count > 0 || Rpcs.Count > 0) Reset(); return; }
            if (LobbyBehaviour.Instance != null && Originals.Count == 0 && Rpcs.Count == 0) Previous.Clear();

            if (restoring && Rpcs.Count == 0) restoring = false;
            FlushBatch();
            if (Active && LobbyBehaviour.Instance == null) ResendLooks(dt);
            rpcTimer -= dt;
            if (Rpcs.Count > 0 && rpcTimer <= 0f)
            {
                rpcTimer = Settings.RpcDelay;
                try { Rpcs.Dequeue()(); }
                catch (Exception ex) { Plugin.Logger.LogError($"Error en un envío: {ex}"); }
            }

            if (LobbyBehaviour.Instance == null) { lobbyTimer = 0f; Chat.Clear(); return; }
            TaskBarTick();   // solo en la sala: así todos lo reciben antes de empezar
            SummaryTick(dt);

            // Un mensaje cada 3,5 s para respetar el límite del chat
            chatTimer -= dt;
            if (Chat.Count > 0 && chatTimer <= 0f && PlayerControl.LocalPlayer != null)
            {
                chatTimer = 3.5f;
                PlayerControl.LocalPlayer.RpcSendChat(Chat.Dequeue());
            }

            // De vuelta en la sala: restaurar nombres y colores y anunciar el resultado
            if (Originals.Count == 0) return;
            lobbyTimer += dt;
            if (lobbyTimer < 3f) return;

            Active = false;
            Restore();
            resultMessage = null;
            campaignResult = null;
        }
    }

    // Menú IMGUI por pestañas, con rectángulos fijos (GUILayout suele fallar en IL2CPP)
    internal static class Menu
    {
        public static bool Visible;
        private static Rect win = new(20, 20, 580, 730);
        // Hueco superior para el logo (menor en pantallas bajas)
        private static float Banner => Screen.height >= 800 ? 80f : 48f;
        private static Vector2 lastMouse;
        private static bool dragging;
        private static int tab, section;
        private static bool advanced;
        private static float confirmUntil;
        private static float x, y;
        private const float W = 556f;
        private static string notice = "";
        private static float noticeUntil;
        private static readonly Color Panel = new(0.47f, 0.48f, 0.46f);    // gris ceniza
        private static readonly Color Accent = new(0.66f, 0.51f, 0.48f);  // rojo ceniciento
        private static readonly Color Muted = new(0.62f, 0.63f, 0.61f);    // gris claro

        private static void Notify(string text)
        {
            notice = text;
            noticeUntil = Time.realtimeSinceStartup + 4f;
        }

        // Arrastre y logo, una vez por cuadro y antes de dibujarlo
        public static void LateTick()
        {
            win.height = 730f + Banner;
            var mouse = new Vector2(Input.mousePosition.x, Screen.height - Input.mousePosition.y);
            var bar = new Rect(win.x, win.y, win.width - 100f, Banner + 22);   // sin el botón de idioma
            if (!Visible || !Input.GetMouseButton(0)) dragging = false;
            else if (Input.GetMouseButtonDown(0)) dragging = bar.Contains(mouse);
            else if (dragging)
            {
                win.x += mouse.x - lastMouse.x;
                win.y += mouse.y - lastMouse.y;
            }
            lastMouse = mouse;
            win.x = Mathf.Clamp(win.x, 0f, Mathf.Max(0f, Screen.width - win.width));
            win.y = Mathf.Clamp(win.y, 0f, Mathf.Max(0f, Screen.height - 40f));
            Logo.Panel(Visible, win.x + win.width / 2f, win.y + Banner / 2f, Banner * 3.9f);
        }

        public static void Draw()
        {
            string credit = L.T("Creado por {0}", "RalseiGD");
            GUI.Label(new Rect(10, Screen.height - 25, 800, 22),
                L.T("Zombie Infection v1.1 (mod no oficial, no afiliado a Innersloth)") + " · " + credit);
            if (!Visible) return;
            Theme.Apply();

            var oldBackground = GUI.backgroundColor;
            var oldContent = GUI.contentColor;
            GUI.backgroundColor = Panel;
            GUI.contentColor = Color.white;

            // Doble caja para un fondo más opaco y legible
            // Cada caja extra oscurece más el fondo
            int layers = Mathf.Clamp(Plugin.MenuOpacity.Value, 2, 8);
            var body = new Rect(win.x, win.y + Banner, win.width, win.height - Banner);
            for (int i = 1; i < layers; i++) GUI.Box(body, "");
            GUI.Box(body, L.T("MODO ZOMBIE  (F8 / Insert para cerrar)"));
            GUI.contentColor = Muted;
            GUI.Label(new Rect(win.x + 12, body.y + 2, 160, 20), credit);
            GUI.contentColor = Color.white;
            if (GUI.Button(new Rect(win.x + win.width - 92, body.y + 2, 88, 20), L.Name)) L.Next();
            x = win.x + 12;
            y = body.y + 26;

            bool enabled = Theme.Check(new Rect(x, y, 200, 22), Settings.Enabled,
                Settings.Enabled ? L.T(" Modo Zombie: ACTIVADO") : L.T(" Modo Zombie: apagado"));
            if (enabled != Settings.Enabled)
            {
                if (!enabled) { Settings.Enabled = false; Session.Stop(); Notify(L.T("Modo desactivado")); }
                else if (ShipStatus.Instance == null || Session.IsFreeplay) { Settings.Enabled = true; Notify(L.T("Modo activado")); }
                else Notify(L.T("Actívalo en la sala, antes de empezar"));
            }
            string place = ShipStatus.Instance != null ? (Session.Active ? L.T("Ronda: {0:0} s", Session.TimeLeft) : L.T("En mapa"))
                : LobbyBehaviour.Instance != null ? L.T("En la sala") : L.T("Menú principal");
            GUI.Label(new Rect(x + 220, y, 250, 22), place + " · " + L.T("Mapa: {0}", Session.MapName));
            y += 30;

            tab = Choice(tab, L.T("Jugar"), L.T("Reglas"), L.T("Objetivo"), L.T("Jugadores"), L.T("Visuales"), L.T("Opciones"));
            if (LobbyBehaviour.Instance != null && !Session.IsHost)
                Text(L.T("Solo el anfitrión puede cambiar la partida."), 22);

            if (Session.RoundLocked && tab < 4)
                Text(L.T("Apagado: cambiar las reglas a mitad de ronda sería trampa."), 22);
            GUI.enabled = !Session.RoundLocked || tab >= 4;   // visuales y opciones no son reglas

            switch (tab)
            {
                case 0: HomeTab(); break;
                case 1: RulesTab(); break;
                case 2: WinTab(); break;
                case 3: PlayersTab(); break;
                case 5: SettingsTab(); break;
                default: GraphicsTab(); break;
            }
            GUI.enabled = true;

            if (Time.realtimeSinceStartup < noticeUntil)
                GUI.Box(new Rect(win.x + 12, win.y + win.height - 30, W, 24), notice);

            GUI.backgroundColor = oldBackground;
            GUI.contentColor = oldContent;
            Theme.Restore();
        }

        // Fila de botones con uno resaltado; devuelve el elegido
        private static int Choice(int selected, params string[] labels)
        {
            float width = W / labels.Length;
            for (int i = 0; i < labels.Length; i++)
            {
                GUI.backgroundColor = selected == i ? Accent : Panel;
                if (GUI.Button(new Rect(x + width * i, y, width - 4, 28), labels[i])) selected = i;
            }
            GUI.backgroundColor = Panel;
            y += 36;
            return selected;
        }

        private static void HomeTab()
        {
            Text(L.T("Elige un estilo de partida:"), 22);
            int preset = Choice(-1, L.T("Rápida"), L.T("Clásica"), L.T("Caos"));
            if (preset >= 0)
            {
                Recommended();
                if (preset == 0) Settings.Duration = 180f;
                if (preset == 2)
                {
                    Settings.ZombieCount++;
                    Settings.ContactTime = 0.5f;
                    Settings.ZombieSpeed = 1f;
                    Settings.Curse = true;
                    Settings.Knife = true;
                }
                Session.RefreshVision();
                Notify(L.T("Configuración recomendada aplicada"));
            }
            BasicRows();

            if (LobbyBehaviour.Instance != null && Session.IsHost)
            {
                // Con el modo activo hacen falta 2: un policía y un zombie
                bool enough = !Settings.Enabled || Session.Roster().Count >= 2;
                GUI.enabled = enough && GameStartManager.Instance != null && !Session.SendingRules;
                if (Button(enough ? L.T("Forzar inicio") : L.T("Forzar inicio (mínimo 2 jugadores)")))
                {
                    GameStartManager.Instance.MinPlayers = 1;
                    GameStartManager.Instance.BeginGame();
                }
                GUI.enabled = !Session.RoundLocked;

                if (Session.SendingRules) Text(L.T("Enviando reglas..."), 28);
                else
                {
                    Text(L.T("Enviar reglas al chat"), 22);
                    int send = Choice(-1,
                        L.T("Cortas ({0} mensajes)", Session.RuleMessages(false).Count),
                        L.T("Detalladas ({0} mensajes)", Session.RuleMessages(true).Count));
                    if (send >= 0)
                    {
                        Session.SendRules(send == 1);
                        Notify(L.T("Enviando reglas: espera antes de iniciar"));
                    }
                }
            }

            if (Session.IsFreeplay && ShipStatus.Instance != null)
            {
                Text(L.T("Pruebas (Freeplay)"), 22);
                if (Button(Session.Active ? L.T("Detener prueba") : L.T("Iniciar prueba (Freeplay)")))
                {
                    if (Session.Active) Session.Stop();
                    else { Session.Stop(); Settings.Enabled = true; Session.Begin(); }
                }
                Storm.Forced = Theme.Check(new Rect(x, y, W, 22), Storm.Forced, L.T(" Forzar tormenta (Freeplay)"));
                y += 28;
                string block = Session.DrainBlock();
                bool before = GUI.enabled;
                GUI.enabled = before && block == null;
                if (Button(L.T("Extracción en 5 s (Freeplay)")))
                {
                    Visible = false;
                    Session.DrainToExtraction();
                }
                GUI.enabled = before;
                if (block != null) Text(block, 22);
                if (Button(L.T("Ver evacuación (Freeplay)")) && PlayerControl.LocalPlayer != null)
                {
                    Visible = false;   // el menú taparía la escena
                    Evacuation.Play(new List<byte> { PlayerControl.LocalPlayer.PlayerId });
                }
                if (Button(L.T("Ver victoria zombie (Freeplay)")))
                {
                    Visible = false;
                    Defeat.Play();
                }
                if (Session.LastResult != null) Text(Session.LastResult, 36);
            }
        }

        private static void BasicRows()
        {
            Settings.Duration = Mathf.Round(Slider(L.T("Duración de la ronda: {0:0} s", Settings.Duration),
                L.T("Tiempo desde que aparece el zombie."), Settings.Duration, 120f, 600f));
            Settings.HeadStart = Mathf.Round(Slider(L.T("Ventaja inicial: {0:0} s", Settings.HeadStart),
                L.T("Cuánto tienen para huir antes del primer zombie."), Settings.HeadStart, 0f, 30f));
            Settings.ZombieCount = Mathf.RoundToInt(Slider(L.T("Zombies iniciales: {0}", Settings.ZombieCount),
                L.T("Jugadores que se transforman al terminar la ventaja."), Settings.ZombieCount, 1f, 5f));
            if (LobbyBehaviour.Instance != null && Settings.ZombieCount > Session.MaxZombies)
                Text(L.T("Con estos jugadores serán {0}: nunca más de la mitad.", Session.MaxZombies), 22);
        }

        private static void RulesTab()
        {
            section = Choice(section, L.T("Contagio"), L.T("Fantasmas"), L.T("Oculto"), L.T("Armas y roles"));
            switch (section)
            {
                case 0: ZombieTab(); break;
                case 1: GhostTab(); break;
                case 2: HiddenTab(); break;
                default: WeaponsTab(); break;
            }
        }

        private static void ZombieTab()
        {
            Settings.Distance = Slider(L.T("Distancia de contagio: {0:0.0} m", Settings.Distance),
                L.T("Qué tan cerca debe estar el zombie."), Settings.Distance, 0.5f, 3f);
            Settings.ContactTime = Slider(L.T("Tiempo de contacto: {0:0.0} s", Settings.ContactTime),
                L.T("Cuánto debe durar esa cercanía."), Settings.ContactTime, 0f, 3f);

            float speed = Mathf.Round(Slider(L.T("Velocidad zombie: {0:0.00}x", Settings.ZombieSpeed),
                L.T("Por debajo de 1.00 hay frenesí al final."), Settings.ZombieSpeed, 0.75f, 1f) * 20f) / 20f;
            if (speed != Settings.ZombieSpeed) { Settings.ZombieSpeed = speed; if (Session.IsFreeplay) Session.RefreshVision(); }

            bool low = Toggle(L.T(" Zombies con menos visión"), L.T("Ven un área más pequeña."), Settings.LowVision);
            if (low != Settings.LowVision) { Settings.LowVision = low; Session.RefreshVision(); }
            if (Settings.LowVision)
                Settings.ZombieVision = Slider(L.T("Visión zombie: {0:0}%", Settings.ZombieVision * 100),
                    L.T("Cuánto ven los zombies."), Settings.ZombieVision, 0.25f, 1f);

            Settings.Revive = Toggle(L.T(" Segunda oportunidad"),
                L.T("El primer contagiado vuelve a ser policía si infecta a alguien."), Settings.Revive);

            if (Settings.Revive)
                Settings.ImmuneTime = Mathf.Round(Slider(L.T("Inmunidad al revivir: {0:0} s", Settings.ImmuneTime),
                    L.T("Tiempo sin poder ser contagiado."), Settings.ImmuneTime, 0f, 10f));
            if (Settings.ZombieSpeed < 1f)
                Settings.FrenzyTime = Mathf.Round(Slider(L.T("Frenesí final: {0:0} s", Settings.FrenzyTime),
                    L.T("Solo si los zombies van más lentos."), Settings.FrenzyTime, 0f, 120f));
        }

        private static void GhostTab()
        {
            Settings.Curse = Toggle(L.T(" Maldición del fantasma"),
                L.T("Un zombie muerto puede infectar, con incubación."), Settings.Curse);
            if (!Settings.Curse) return;
            Settings.Incubation = Mathf.Round(Slider(L.T("Incubación: {0:0} s", Settings.Incubation),
                L.T("Tiempo hasta que el maldito se transforma."), Settings.Incubation, 10f, 60f));
            Settings.CurseContact = Mathf.Round(Slider(L.T("Contacto del fantasma: {0:0.0} s", Settings.CurseContact),
                L.T("Cuánto debe seguir cerca para maldecir."), Settings.CurseContact, 0.5f, 8f) * 2f) / 2f;
            Settings.GhostRange = Slider(L.T("Alcance del fantasma: {0:0.0} m", Settings.GhostRange),
                L.T("Distancia a la que puede maldecir."), Settings.GhostRange, 1.5f, 4f);
            Settings.CursesPerGhost = Mathf.RoundToInt(Slider(L.T("Maldiciones por fantasma: {0}", Settings.CursesPerGhost),
                L.T("Cuántas veces puede infectar cada zombie muerto."), Settings.CursesPerGhost, 1f, 3f));
            if (Settings.Knife)
                Settings.KillerImmune = Toggle(L.T(" Proteger a quien mata"),
                    L.T("El fantasma no puede maldecir a quien lo mató."), Settings.KillerImmune);
        }

        private static void HiddenTab()
        {
            Settings.Hidden = Toggle(L.T(" Infección oculta"),
                L.T("El primer zombie empieza como portador secreto."), Settings.Hidden);
            Text(L.T("Sin aviso ni cuenta regresiva. El portador se ve como un policía."), 22);
            Text(L.T("Tras una espera contagia sin límite; las víctimas incuban."), 22);
            Text(L.T("Luego se transforma en un zombie normal."), 22);
            if (!Settings.Hidden) return;
            y += 10;
            Settings.CarrierTime = Mathf.Round(Slider(L.T("Tiempo como portador: {0:0} s", Settings.CarrierTime),
                L.T("Total hasta transformarse, incluida la espera."), Settings.CarrierTime, 40f, 120f));
            Settings.CarrierWait = Mathf.Round(Slider(L.T("Espera para contagiar: {0:0} s", Settings.CarrierWait),
                L.T("Al inicio el portador aún no contagia."), Settings.CarrierWait, 0f, 30f));
            Settings.HiddenIncubation = Mathf.Round(Slider(L.T("Incubación: {0:0} s", Settings.HiddenIncubation),
                L.T("Tiempo hasta que el infectado se transforma."), Settings.HiddenIncubation, 10f, 60f));
            Settings.HiddenContact = Mathf.Round(Slider(L.T("Contacto oculto: {0:0.0} s", Settings.HiddenContact),
                L.T("Cuánto debe seguir cerca para infectar."), Settings.HiddenContact, 0.5f, 8f) * 2f) / 2f;
        }

        private static void WinTab()
        {
            Campaign.Enabled = Toggle(L.T(" Modo campaña"), Campaign.Status(), Campaign.Enabled);
            bool asking = Time.realtimeSinceStartup < confirmUntil;
            if (Campaign.Enabled && Button(asking ? L.T("¿Seguro? Pulsa otra vez") : L.T("Reiniciar campaña")))
            {
                if (asking) Campaign.Restart();
                confirmUntil = asking ? 0f : Time.realtimeSinceStartup + 3f;
            }
            if (Session.AllowsCure)
            {
                Settings.CureMode = Toggle(L.T(" Modo cura (solo MIRA HQ)"),
                    L.T("Los policías ganan curando a todos los zombies."), Settings.CureMode);
                if (Settings.CureMode || Campaign.Enabled)
                {
                    Settings.CureWait = Mathf.Round(Slider(L.T("Obtener la cura: {0:0} s", Settings.CureWait),
                        L.T("Tiempo en Área Médica (modo cura)."), Settings.CureWait, 5f, 30f));
                    Settings.CureRecharge = Mathf.Round(Slider(L.T("Recarga de la cura: {0:0} s", Settings.CureRecharge),
                        L.T("Espera entre curaciones."), Settings.CureRecharge, 5f, 30f));
                }
            }
            if (Campaign.Playing) Text(L.T("La campaña decide cómo se gana en este capítulo."), 22);
            else if (Settings.CureMode && Session.MapId == 1)
                Text(L.T("Modo cura activo: estas casillas no se usan en MIRA HQ."), 22);
            Text(L.T("Cómo ganan los policías (se aplica en la próxima ronda):"), 22);
            Settings.WinByTasks = Toggle(L.T(" Tareas"), L.T("Los policías vivos completan todas las suyas."), Settings.WinByTasks);

            bool time = Toggle(L.T(" Aguantar el tiempo"), L.T("Queda al menos un policía al llegar a 0."), Settings.WinByTime);
            if (time != Settings.WinByTime) { Settings.WinByTime = time; if (time) Settings.Extraction = false; }

            if (Session.AllowsExtraction)
            {
                bool ext = Toggle(L.T(" Extracción (solo Polus)"),
                    L.T("Un policía debe estar en el Dropship al llegar a 0."), Settings.Extraction);
                if (ext != Settings.Extraction) { Settings.Extraction = ext; if (ext) Settings.WinByTime = false; }
                if (Settings.Extraction)
                    Settings.ExtractionRadius = Slider(L.T("Radio del Dropship: {0:0.0} m", Settings.ExtractionRadius),
                        L.T("Tamaño de la zona de escape."), Settings.ExtractionRadius, 2f, 8f);
            }

            if (Session.AllowsExtraction && (Campaign.Playing ? Campaign.Chapter == 1 : Settings.Extraction))
            {
                Settings.RescueCall = Toggle(L.T(" Solicitud de rescate"),
                    L.T("Un policía al azar debe quedarse 3s en Comunicaciones."), Settings.RescueCall);
                if (Settings.RescueCall)
                    Settings.RescueWindow = Mathf.Round(Slider(L.T("Plazo para pedirlo: {0:0} s", Settings.RescueWindow),
                        L.T("Termina antes de que empiece la música."), Settings.RescueWindow, 15f, 30f));
            }

            var me = PlayerControl.LocalPlayer;
            if (Settings.Extraction && Session.IsPolus && me != null)
                Text(Session.InZone(me) ? L.T("Estás DENTRO de la zona") : L.T("Estás fuera de la zona"), 22);
            if (Settings.Extraction && !Session.AllowsExtraction)
                Text(L.T("En este mapa los policías ganarán aguantando el tiempo."), 36);
        }

        private static void WeaponsTab()
        {
            Settings.Knife = Toggle(L.T(" Cuchillo"),
                L.T("Quien termina sus tareas puede matar a un zombie."), Settings.Knife);
            if (Settings.Knife)
                Settings.KnifeCount = Mathf.RoundToInt(Slider(L.T("Cuchillos por partida: {0}", Settings.KnifeCount),
                    L.T("Máximo a repartir, uno por jugador."), Settings.KnifeCount, 1f, 5f));
            Text(L.T("Roles que se reparten al comenzar la partida:"), 22);
            Role(1, L.T(" Todos tripulantes"), L.T("Sin impostores ni sabotajes. Final Victoria / Derrota."));
            Role(2, L.T(" Todos ingenieros"), L.T("Todos, zombies incluidos, pueden usar conductos."));
            Role(3, L.T(" Mitad ingenieros, mitad tripulantes"), L.T("Se sortean. Con número impar hay un tripulante más."));
            Role(0, L.T(" Normal del juego"), L.T("Con impostores. Úsalo si las otras opciones fallan."));
            if (Session.AllowsDoors) MapTab();
        }

        private static void Role(int mode, string label, string help)
        {
            bool selected = Settings.RoleMode == mode;
            if (Toggle(label, help, selected) && !selected) { Settings.RoleMode = mode; Notify(L.T("Roles: se aplican al iniciar")); }
        }

        private static void MapTab()
        {
            Settings.Doors = Toggle(L.T(" Puertas aleatorias (solo Skeld)"),
                L.T("Cierra zonas al azar durante la ronda."), Settings.Doors);
            if (Settings.Doors)
                Settings.DoorInterval = Mathf.Round(Slider(L.T("Cerrar cada {0:0} s", Settings.DoorInterval),
                    L.T("Tiempo entre un cierre y el siguiente."), Settings.DoorInterval, 15f, 90f));
            if (Settings.Doors)
                Settings.DoorCount = Mathf.RoundToInt(Slider(L.T("Zonas a la vez: {0}", Settings.DoorCount),
                    L.T("Cuántas salas se cierran en cada turno."), Settings.DoorCount, 1f, 7f));
        }

        private static void GraphicsTab()
        {
            Text(L.T("Solo cambian tu pantalla."), 26);
            Plugin.LocalEffects.Value = Toggle(L.T(" Efectos visuales"),
                L.T("Apaga o enciende todo lo de abajo, menos el panel."), Plugin.LocalEffects.Value);
            Plugin.ShowHud.Value = Toggle(L.T(" Panel en pantalla"),
                L.T("Rol, tiempo y avisos. F3 lo muestra u oculta."), Plugin.ShowHud.Value);

            bool previous = GUI.enabled;
            GUI.enabled = previous && Plugin.LocalEffects.Value;
            Text(L.T("Personajes y sangre"), 26);
            Pair(Visuals.Tags, L.T(" Etiquetas de color"), Visuals.Aura, L.T(" Aura de zombie"));
            Pair(Visuals.Blood, L.T(" Sangre"), Visuals.Trails, L.T(" Pisadas"));
            Text(L.T("Ambiente"), 26);
            Pair(Visuals.Spores, L.T(" Esporas flotantes"), Visuals.Flicker, L.T(" Desenfoque de cámara"));
            Text(L.T("Clima"), 26);
            Pair(Visuals.Storm, L.T(" Tormentas eléctricas"), Visuals.Fog, L.T(" Niebla en Polus"));
            Pair(Visuals.Breath, L.T(" Vaho al respirar"), Visuals.Snap, L.T(" Chasquido de radio"));
            Text(L.T("Pantalla"), 26);
            Pair(Visuals.Bloom, L.T(" Resplandor (bloom)"), Visuals.LensRain, L.T(" Gotas de lluvia"));
            Pair(Visuals.Visor, L.T(" Sangre en el visor"), Visuals.Lens, L.T(" Sangre en la cámara"));
            Pair(Visuals.Tint, L.T(" Tinte y pulso rojo"), Visuals.Darkness, L.T(" Bordes oscuros"));
            Pair(Visuals.Grade, L.T(" Filtro de color"), Vhs.Enabled, L.T(" Filtro VHS (grabación)"));
            Pair(Visuals.Alarm, L.T(" Alarma del último minuto"), Visuals.Hearing, L.T(" Oído fino (zombie)"));
            if (Session.IsFreeplay && Button(L.T("Probar oído fino"))) Hearing.Test();
            if (Session.IsFreeplay && Button(L.T("Probar chasquido"))) Chasquido.Test();
            GUI.enabled = previous;
        }

        // Dos interruptores por fila
        private static void Pair(BepInEx.Configuration.ConfigEntry<bool> left, string leftLabel,
            BepInEx.Configuration.ConfigEntry<bool> right, string rightLabel)
        {
            left.Value = Theme.Check(new Rect(x, y, W / 2f - 6, 22), left.Value, leftLabel);
            if (right != null) right.Value = Theme.Check(new Rect(x + W / 2f, y, W / 2f - 6, 22), right.Value, rightLabel);
            y += 28;
        }

        private static void SettingsTab()
        {
            Plugin.MenuOpacity.Value = Mathf.RoundToInt(Slider(L.T("Opacidad del fondo: {0}", Plugin.MenuOpacity.Value),
                L.T("Súbela si el texto se pierde en el mapa."), Plugin.MenuOpacity.Value, 2f, 8f));
            Plugin.Volume.Value = Mathf.RoundToInt(Slider(L.T("Volumen del mod: {0}%", Plugin.Volume.Value),
                L.T("Solo afecta a los sonidos del mod."), Plugin.Volume.Value, 0f, 100f));
            if (Session.RoundLocked)
                Text(L.T("Cargar perfiles: apagado durante la ronda."), 22);
            Plugin.HideNames.Value = Toggle(L.T(" Ocultar nombres"),
                L.T("Sin nombres hasta el final. Se aplica al iniciar."), Plugin.HideNames.Value);
            Text(L.T("Perfiles: guardan tu configuración entre sesiones."), 22);
            for (int i = 0; i < 3; i++)
            {
                string mark = Profiles.Current == i ? "> " : "";
                GUI.Label(new Rect(x, y, 140, 24), mark + L.T("Perfil {0}", i + 1) + (Profiles.Exists(i) ? "" : L.T(" (vacío)")));
                if (GUI.Button(new Rect(x + 150, y, 130, 24), L.T("Guardar"))) { Profiles.Save(i); Notify(L.T("Perfil {0} guardado", i + 1)); }
                GUI.enabled = !Session.RoundLocked && Profiles.Exists(i);
                if (GUI.Button(new Rect(x + 290, y, 130, 24), L.T("Cargar")))
                {
                    Profiles.Load(i);
                    Session.RefreshVision();
                    Notify(L.T("Perfil {0} cargado", i + 1));
                }
                GUI.enabled = true;
                y += 30;
            }
            y += 6;
            if (Button(advanced ? L.T("Ocultar opciones avanzadas") : L.T("Mostrar opciones avanzadas"))) advanced = !advanced;
            if (advanced)
            {
                Settings.BatchNames = Toggle(L.T(" Avisos agrupados"),
                    L.T("Todos reciben su aviso a la vez. Apágalo si hay expulsiones."), Settings.BatchNames);
                Text(L.T("Largo de los mensajes de reglas (usa 100 si el juego te expulsa):"), 22);
                int size = Choice(Plugin.ChatLimit.Value > 100 ? 1 : 0, "100", "120");
                Plugin.ChatLimit.Value = size == 1 ? 120 : 100;
                Settings.RpcDelay = Mathf.Round(Slider(L.T("Envíos: cada {0:0.00} s", Settings.RpcDelay),
                    L.T("0.15 es lo normal. Súbelo si expulsa con mucha gente."), Settings.RpcDelay, 0.15f, 0.5f) * 20f) / 20f;
            }
        }

        private static void PlayersTab()
        {
            GUI.Label(new Rect(x, y, 90, 20), L.T("Próximo alfa:"));
            bool random = Theme.Check(new Rect(x + 95, y, 100, 20), !Settings.AlphaByTurns, L.T(" Aleatorio"));
            if (random && Settings.AlphaByTurns) Settings.AlphaByTurns = false;
            bool turns = Theme.Check(new Rect(x + 200, y, 100, 20), Settings.AlphaByTurns, L.T(" Por turnos"));
            if (turns) Settings.AlphaByTurns = true;
            y += 24;
            Text(L.T("\"Alfa\" respeta los zombies configurados. Infectar, Curar y Maldecir: solo Freeplay."), 22);

            if (ShipStatus.Instance != null || LobbyBehaviour.Instance != null)
            {
                if (!Session.IsFreeplay)
                    Text(L.T("Infectar, Curar y Maldecir apagados: en online arruinan la partida."), 22);
                int max = Session.MaxZombies;
                Text(Session.MarkedCount >= max
                    ? L.T("Alfas {0}/{1}: límite alcanzado, desmarca uno para cambiar.", Session.MarkedCount, max)
                    : L.T("Alfas marcados: {0}/{1}.", Session.MarkedCount, max), 22);
            }

            var roster = Session.Roster();
            if (roster.Count == 0) Text(L.T("Entra a una sala o a Freeplay para ver jugadores."), 22);
            foreach (var p in roster)
            {
                bool zombie = Session.Active && Session.IsZombie(p);
                string state = !Session.Active ? "" : p.Data.IsDead ? L.T(" (fantasma)") : zombie ? L.T(" (zombie)")
                    : Session.IsIncubating(p) ? L.T(" (incubando)") : L.T(" (policía)");
                GUI.Label(new Rect(x, y, 152, 22), Session.NameOf(p) + state);

                GUI.enabled = Session.CanAct && !zombie && !p.Data.IsDead;
                if (GUI.Button(new Rect(x + 154, y, 74, 22), L.T("Infectar")))
                {
                    Session.ForceInfect(p);
                    Notify(L.T("Infectado: {0}", Session.NameOf(p)));
                }
                GUI.enabled = Session.CanAct && zombie && Session.ZombiesAlive > 1
                    || Session.CanAct && Session.IsIncubating(p);
                if (GUI.Button(new Rect(x + 231, y, 60, 22), L.T("Curar")))
                {
                    Session.ForceCure(p);
                    Notify(L.T("Curado: {0}", Session.NameOf(p)));
                }
                GUI.enabled = Session.CanAct && !zombie && !p.Data.IsDead && !Session.IsIncubating(p);
                if (GUI.Button(new Rect(x + 294, y, 88, 22), L.T("Maldecir")))
                {
                    Session.ForceCurse(p);
                    Notify(L.T("Maldecido: {0}", Session.NameOf(p)));
                }
                bool marked = Session.IsMarked(p);
                GUI.enabled = !Session.RoundLocked && (marked || Session.MarkedCount < Session.MaxZombies);
                if (Theme.Check(new Rect(x + 388, y, 88, 22), marked, L.T(" Alfa")) != marked && !Session.ToggleMark(p))
                    Notify(L.T("Máximo de alfas: {0}", Session.MaxZombies));
                GUI.enabled = !Session.RoundLocked;
                y += 24;
            }
        }

        private static void Recommended()
        {
            var all = PlayerControl.AllPlayerControls;
            int players = all == null ? 0 : all.Count;
            Settings.ZombieCount = players >= 12 ? 3 : players >= 8 ? 2 : 1;
            Settings.Distance = 1f;
            Settings.ContactTime = 1f;
            Settings.Duration = 300f;
            Settings.HeadStart = 10f;
            Settings.WinByTasks = true;
            Settings.WinByTime = true;
            Settings.Extraction = false;
            Settings.ExtractionRadius = 4f;
            Settings.LowVision = true;
            Settings.ZombieVision = 0.5f;
            Settings.ZombieSpeed = 0.9f;
            Settings.RoleMode = 1;
            Settings.Revive = players >= 4;
            Settings.Doors = true;
            Settings.DoorInterval = 30f;
            Settings.DoorCount = 2;
            Settings.RpcDelay = 0.15f;
            Settings.Curse = false;
            Settings.GhostRange = 2f;
            Settings.Hidden = false;
            Settings.Knife = false;
            Settings.CureMode = false;
            Settings.KillerImmune = true;
        }

        private static void Text(string text, float height)
        {
            GUI.Label(new Rect(x, y, W, height), text);
            y += height + 4;
        }

        private static bool Button(string label)
        {
            bool pressed = GUI.Button(new Rect(x, y, W, 28), label);
            y += 34;
            return pressed;
        }

        private static bool Toggle(string label, string help, bool value)
        {
            bool result = Theme.Check(new Rect(x, y, W, 20), value, label);
            GUI.contentColor = Muted;
            GUI.Label(new Rect(x + 22, y + 19, W - 22, 22), help);
            GUI.contentColor = Color.white;
            y += 46;
            return result;
        }

        // Ajuste con botones: más preciso que un deslizador
        private static float Slider(string label, string help, float value, float min, float max)
        {
            float range = max - min;
            float step = min == 1f ? 1f : range > 200f ? 30f : range > 100f ? 10f : range >= 25f ? 5f
                : range >= 5f ? 1f : range >= 2f ? 0.5f : 0.05f;
            GUI.Label(new Rect(x, y, W - 100, 20), label);
            GUI.contentColor = Muted;
            GUI.Label(new Rect(x, y + 19, W - 100, 22), help);
            GUI.contentColor = Color.white;
            if (GUI.Button(new Rect(x + W - 88, y + 5, 40, 30), "-")) value = Mathf.Max(min, value - step);
            if (GUI.Button(new Rect(x + W - 44, y + 5, 40, 30), "+")) value = Mathf.Min(max, value + step);
            y += 46;
            return value;
        }
    }

    // ───────────── Parches ─────────────

    // Se aplica solo si se eligen roles propios: con "Normal del juego" no se toca nada
    internal static class RolesPatch
    {
        private static bool applied;

        public static void Apply()
        {
            if (applied) return;
            applied = true;
            try
            {
                new Harmony(Plugin.Id + ".roles").Patch(
                    AccessTools.Method(typeof(RoleManager), nameof(RoleManager.SelectRoles)),
                    prefix: new HarmonyMethod(typeof(RolesPatch), nameof(Prefix)));
                Plugin.Logger.LogInfo("Parche de roles aplicado.");
            }
            catch (Exception ex) { Plugin.Logger.LogError($"Parche de roles fallido: {ex}"); }
        }

        private static bool Prefix()
        {
            if (Settings.RoleMode == 0 || !Settings.Enabled || !Session.IsHost) return true;

            var players = new List<PlayerControl>();
            var all = PlayerControl.AllPlayerControls;
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i];
                if (p != null && p.Data != null && !p.Data.Disconnected) players.Add(p);
            }

            int engineers = Settings.RoleMode == 2 ? players.Count : Settings.RoleMode == 3 ? players.Count / 2 : 0;
            var rng = new System.Random();
            while (players.Count > 0)
            {
                int j = rng.Next(players.Count);
                var role = engineers > 0 ? RoleTypes.Engineer : RoleTypes.Crewmate;
                engineers--;
                players[j].RpcSetRole(role, false);
                players.RemoveAt(j);
            }
            return false;
        }
    }

    // +25: registra la sala como modded host-only (autoridad del anfitrión en el servidor)
    [HarmonyPatch(typeof(Constants), nameof(Constants.GetBroadcastVersion))]
    internal static class BroadcastVersionPatch
    {
        private static bool logged;

        static void Postfix(ref int __result)
        {
            var client = AmongUsClient.Instance;
            if (client != null && (client.NetworkMode == NetworkModes.LocalGame ||
                                   client.NetworkMode == NetworkModes.FreePlay)) return;
            if (__result % 50 < 25) __result += 25;
            if (!logged) { logged = true; Plugin.Logger.LogInfo($"Marca +25 aplicada: versión {__result}"); }
        }
    }

    // Mantiene el sello oficial fijo arriba a la derecha, por delante de todo
    [HarmonyPatch(typeof(ModManager), nameof(ModManager.LateUpdate))]
    internal static class ModStampPatch
    {
        static void Postfix(ModManager __instance)
        {
            __instance.ShowModStamp();

            var stamp = __instance.ModStamp;
            var cam = Camera.main;
            if (stamp == null || cam == null) return;

            // Posición relativa a la cámara, recalculada en cada cuadro
            float halfHeight = cam.orthographicSize;
            float halfWidth = halfHeight * cam.aspect;
            Vector3 center = cam.transform.position;
            stamp.transform.position = new Vector3(
                center.x + halfWidth - halfHeight * 0.18f,
                center.y + halfHeight * 0.55f,          // bajo los botones del juego
                center.z + 1f);                         // muy cerca de la cámara
            stamp.sortingOrder = 32000;
        }
    }

    // Empieza a vestir a los jugadores durante la carga, antes de la presentación
    [HarmonyPatch(typeof(RoleManager), nameof(RoleManager.SelectRoles))]
    internal static class PrepareOutfitsPatch
    {
        static void Postfix() => Session.Prepare();
    }

    // Durante la ronda, quien muere queda como fantasma normal: ni Ángel Guardián ni Influencer
    [HarmonyPatch(typeof(RoleManager), nameof(RoleManager.AssignRoleOnDeath))]
    internal static class NoGhostRolesPatch
    {
        static void Prefix(ref bool __1)   // segundo parámetro: si se permiten roles especiales
        {
            if (Session.IsHost && Session.Active) __1 = false;
        }
    }

    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnGameEnd))]
    internal static class RoundEndedPatch
    {
        static void Prefix() => Session.RoundEnded();
    }

    [HarmonyPatch(typeof(IntroCutscene), nameof(IntroCutscene.OnDestroy))]
    internal static class GameStartPatch
    {
        static void Postfix() => Session.Begin();
    }

    [HarmonyPatch(typeof(LogicGameFlowNormal), nameof(LogicGameFlowNormal.CheckEndCriteria))]
    internal static class EndCriteriaPatch
    {
        static bool Prefix() => !Session.Blocking;
    }

    [HarmonyPatch(typeof(LogicGameFlowNormal), nameof(LogicGameFlowNormal.IsGameOverDueToDeath))]
    internal static class GameOverDeathPatch
    {
        static bool Prefix(ref bool __result)
        {
            if (!Session.Blocking) return true;
            __result = false;
            return false;
        }
    }

    [HarmonyPatch(typeof(GameManager), nameof(GameManager.CheckTaskCompletion))]
    internal static class TaskWinPatch
    {
        static bool Prefix(ref bool __result)
        {
            if (!Session.Blocking) return true;
            __result = false;
            return false;
        }
    }

    // El botón de matar queda anulado: se responde con un intento fallido
    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.CheckMurder))]
    internal static class MurderPatch
    {
        static bool Prefix(PlayerControl __instance, PlayerControl target)
        {
            if (!Session.Blocking) return true;
            __instance.RpcMurderPlayer(target, false);
            return false;
        }
    }

    // Durante la evacuación no se muestra la animación de muerte a pantalla completa (solo con el mod)
    [HarmonyPatch]
    internal static class PurgeOverlayPatch
    {
        static IEnumerable<System.Reflection.MethodBase> TargetMethods()
        {
            foreach (var method in AccessTools.GetDeclaredMethods(typeof(KillOverlay)))
                if (method.Name == "ShowKillAnimation") yield return method;
        }

        static bool Prefix() => !Evacuation.Running;
    }

    // Nadie puede reportar ni convocar reuniones
    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.ReportDeadBody))]
    internal static class ReportPatch
    {
        static bool Prefix() => !Session.Blocking;
    }

    // Lo mismo para el propio anfitrión
    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.CmdReportDeadBody))]
    internal static class CmdReportPatch
    {
        static bool Prefix() => !Session.Blocking;
    }

    // Diagnóstico: anota en BepInEx\LogOutput.log quién sale, por qué y en qué momento
    [HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnPlayerLeft))]
    internal static class PlayerLeftLogPatch
    {
        static void Postfix(ClientData __0, DisconnectReasons __1)
        {
            if (!Session.IsHost) return;
            Plugin.Logger.LogWarning($"Salió {(__0 != null ? __0.PlayerName : "?")}: motivo={__1}, " +
                $"ronda={Session.Active}, tiempo restante={Session.TimeLeft:0}, envíos en cola={Session.Pending}");
        }
    }
}
