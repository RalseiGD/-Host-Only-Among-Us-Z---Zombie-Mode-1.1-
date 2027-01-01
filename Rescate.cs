// Solicitud de rescate en Comunicaciones: señal para invitados con el mod, aros de radio y sonido.
// Las reglas (a quién se elige, plazo y castigo) las decide el anfitrión en Session.
using AmongUs.Data;
using System;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace ZombieInfectionMod
{
    internal static class Rescue
    {
        public const float Deadline = 70f;   // segundos restantes al cerrar: la música empieza a los 65
        public const float Hold = 3f;        // permanencia seguida en Comunicaciones
        public const float Penalty = 60f;    // lo que sube el cronómetro si nadie cumple

        public const int Pending = 1, Success = 2, Failed = 3;

        private const string Start = "<size=0>☎", End = "</size>";
        private const int Waves = 3;
        private const float EndLength = 1.6f;   // duración del efecto final

        private static int state, seen;
        private static byte caller;
        private static float endTime;
        private static string heard;
        private static Sprite ring;
        private static readonly SpriteRenderer[] waves = new SpriteRenderer[Waves];
        private static AudioClip reply;
        private static AudioSource radio;

        public static string Signal(int newState, byte id) => $"{Start}{newState};{id}{End}";

        public static bool InComms(PlayerControl p)
        {
            var ship = ShipStatus.Instance;
            if (ship == null || p == null || p.inVent) return false;
            var rooms = ship.AllRooms;
            Vector2 position = p.GetTruePosition();
            for (int i = 0; rooms != null && i < rooms.Length; i++)
            {
                var room = rooms[i];
                if (room != null && room.RoomId == SystemTypes.Comms && room.roomArea != null &&
                    room.roomArea.OverlapPoint(position)) return true;
            }
            return false;
        }

        // Cambio de estado: lo llama el anfitrión, o la lectura de la señal en un invitado
        public static void Set(int newState, byte id)
        {
            var me = PlayerControl.LocalPlayer;
            bool mine = me != null && me.PlayerId == id;
            state = newState;
            if (newState == Pending)
            {
                caller = id;
                if (mine) Hud.Notice(L.T("¡Pide el rescate en Comunicaciones!"));
                return;
            }
            caller = id;
            endTime = 0f;
            if (newState == Success)
            {
                Hud.Notice(L.T("¡Rescate solicitado!"));
                Reply();
            }
            else
            {
                Hud.Notice(L.T("Nadie pidió el rescate"));
                Hud.AnimatePenalty(Penalty);
            }
        }

        public static void Tick()
        {
            if (ShipStatus.Instance == null) { Clear(); heard = null; return; }
            if (Session.IsHost) { if (!Session.Active && state == Pending) Clear(); }
            else Listen();

            if (state != seen) { Hide(); seen = state; }
            if (state == 0) return;
            var me = PlayerControl.LocalPlayer;
            if (me == null || !Plugin.LocalEffects.Value) { Hide(); return; }

            var player = Find(caller);
            if (state != Pending) Ending(me, player);   // mientras se pide, basta con el aviso del nombre
        }

        // Respuesta recibida (verde) o señal perdida (rojo): unos aros que se abren una vez
        private static void Ending(PlayerControl me, PlayerControl player)
        {
            endTime += Time.deltaTime;
            if (endTime >= EndLength) { state = seen = 0; Hide(); return; }
            Vector2 at;
            if (player != null) at = player.transform.position;
            else if (!CommsCenter(out at)) return;
            var color = state == Success ? new Color(0.4f, 1f, 0.6f) : new Color(1f, 0.3f, 0.25f);
            for (int i = 0; i < Waves; i++)
            {
                float t = Mathf.Clamp01((endTime - i * 0.2f) / 1.1f);
                color.a = t > 0f ? 0.4f * (1f - t) : 0f;
                Place(ref waves[i], Ring, me, at, 0.5f + 6f * t, color);
            }
        }

        private static void Place(ref SpriteRenderer r, Sprite sprite, PlayerControl me, Vector2 at, float size, Color color)
        {
            if (r == null)
            {
                var go = new GameObject("ZombieRadio") { layer = me.gameObject.layer };
                r = go.AddComponent<SpriteRenderer>();
                r.sprite = sprite;
            }
            r.transform.position = new Vector3(at.x, at.y, -3f);
            r.transform.localScale = new Vector3(size, size, 1f);
            r.color = color;
        }

        private static bool CommsCenter(out Vector2 center)
        {
            var rooms = ShipStatus.Instance.AllRooms;
            for (int i = 0; rooms != null && i < rooms.Length; i++)
                if (rooms[i] != null && rooms[i].RoomId == SystemTypes.Comms && rooms[i].roomArea != null)
                {
                    center = rooms[i].roomArea.bounds.center;
                    return true;
                }
            center = Vector2.zero;
            return false;
        }

        private static PlayerControl Find(byte id)
        {
            var all = PlayerControl.AllPlayerControls;
            for (int i = 0; all != null && i < all.Count; i++)
                if (all[i] != null && all[i].Data != null && all[i].PlayerId == id) return all[i];
            return null;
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
                if (parts.Length != 2 || !int.TryParse(parts[0], out int newState) ||
                    !byte.TryParse(parts[1], out byte id)) return;
                // Solo ajusta el reloj: no se repite el anuncio de la ronda
                if (newState == Failed) Hud.AddTime(Penalty);
                Set(newState, id);
                return;
            }
        }

        private static Sprite Ring => ring != null ? ring : ring = MakeSprite(128, r => Mathf.Exp(-(r - 0.9f) * (r - 0.9f) / 0.0018f));

        // Sprite blanco de 1x1 unidades; "alpha" recibe la distancia al centro (1 = borde)
        private static Sprite MakeSprite(int size, Func<float, float> alpha)
        {
            var texture = new Texture2D(size, size) { hideFlags = HideFlags.HideAndDontSave };
            texture.wrapMode = TextureWrapMode.Clamp;
            float half = (size - 1) / 2f;
            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                {
                    float dx = (x - half) / half, dy = (y - half) / half;
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha(Mathf.Sqrt(dx * dx + dy * dy))));
                }
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        // Respuesta por radio generada aquí, sin archivos: estática y dos tonos
        private static void Reply()
        {
            if (!Plugin.LocalEffects.Value) return;
            if (reply == null)
            {
                const int rate = 22050;
                var samples = new float[(int)(rate * 0.9f)];
                var noise = new System.Random(7);
                for (int i = 0; i < samples.Length; i++)
                {
                    float t = i / (float)rate;
                    float hiss = (float)(noise.NextDouble() * 2.0 - 1.0);
                    bool first = t > 0.25f && t < 0.42f, second = t > 0.5f && t < 0.72f;
                    float tone = first || second ? Mathf.Sin(2f * Mathf.PI * (first ? 880f : 1175f) * t) : 0f;
                    samples[i] = tone * 0.4f + hiss * (t < 0.2f || t > 0.78f ? 0.18f : 0.03f);
                }
                reply = AudioClip.Create("ZombieRadioReply", samples.Length, 1, rate, false);
                reply.hideFlags = HideFlags.HideAndDontSave;
                reply.SetData(samples, 0);
            }
            if (radio == null)
            {
                var go = new GameObject("ZombieRadioAudio");
                radio = go.AddComponent<AudioSource>();
                radio.spatialBlend = 0f;
            }
            radio.clip = reply;
            radio.volume = Mathf.Clamp01(ModVolume.Sfx) * 0.32f;
            Priority.Duck(0.9f);
            radio.Play();
        }

        private static void Hide()
        {
            foreach (var r in waves) if (r != null) Object.Destroy(r.gameObject);
            Array.Clear(waves, 0, waves.Length);
        }

        public static void Clear()
        {
            state = seen = 0;
            Hide();
        }
    }
}
