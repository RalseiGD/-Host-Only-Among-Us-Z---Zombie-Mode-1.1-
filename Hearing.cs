// Oído fino del zombie: ondas rojizas que apuntan hacia pasos cercanos y puertas.
// Todo se deduce en tu pantalla, así que funciona también para invitados con el mod.
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace ZombieInfectionMod
{
    internal static class Hearing
    {
        private const int GreenColor = 2;
        private const float StepRange = 7f;      // distancia a la que se oyen los pasos
        private const float DoorRange = 14f;     // las puertas suenan más fuerte
        private const float Sample = 0.2f;       // cada cuánto se mira quién se mueve
        private const float StepEvery = 0.7f;    // tiempo mínimo entre pulsos de una misma persona
        private const float PulseLength = 1.3f;     // aparece rápido y se desvanece despacio
        private const int Rings = 3;             // arcos de cada onda

        private class Pulse { public Vector2 Source; public float Age; public bool Door; public readonly SpriteRenderer[] Arcs = new SpriteRenderer[Rings]; }

        private static readonly List<Pulse> pulses = new();
        private static readonly Dictionary<byte, Vector2> last = new();
        private static readonly Dictionary<byte, float> heard = new();
        private static readonly List<DeconSystem> decons = new();
        private static readonly List<int> states = new();
        private static readonly Dictionary<int, bool> doors = new();   // puertas normales: abierta o no
        private static ShipStatus ship;
        private static float nextSample, testLeft, testNext;
        private static Vector2 testAt;
        private static readonly Sprite[] arcs = new Sprite[Rings];

        // Freeplay: un sonido falso en un punto al azar (los dummies no caminan)
        public static void Test()
        {
            var me = PlayerControl.LocalPlayer;
            if (me == null || ShipStatus.Instance == null) return;
            testAt = me.GetTruePosition() + Random.insideUnitCircle.normalized * Random.Range(3f, StepRange);
            testLeft = 6f;
            testNext = 0f;
        }

        public static void Tick()
        {
            var me = PlayerControl.LocalPlayer;
            if (ShipStatus.Instance == null || me == null || me.Data == null ||
                !Plugin.LocalEffects.Value || !Visuals.Hearing.Value) { Clear(); return; }
            if (ship != ShipStatus.Instance) Load();

            bool zombie = Hud.InRound && !me.Data.IsDead && me.Data.DefaultOutfit.ColorId == GreenColor;
            Vector2 ear = me.GetTruePosition();
            Doors(zombie, ear);
            SabotageDoors(zombie, ear);
            if (zombie) Steps(me, ear);
            else last.Clear();

            if (testLeft > 0f && Session.IsFreeplay)
            {
                testLeft -= Time.deltaTime;
                testNext -= Time.deltaTime;
                if (testNext <= 0f) { testNext = StepEvery; Add(testAt); }
            }
            Draw(me);
        }

        private static void Load()
        {
            Clear();
            ship = ShipStatus.Instance;
            var found = Object.FindObjectsOfType<DeconSystem>();
            for (int i = 0; i < found.Length; i++)
            {
                decons.Add(found[i]);
                states.Add((int)found[i].CurState);
            }
        }

        // Se avisa cuando el estado cambia a uno que abre una puerta (1 = entrar, 4 = salir, 8 = hacia arriba)
        private static void Doors(bool listening, Vector2 ear)
        {
            for (int i = 0; i < decons.Count; i++)
            {
                var decon = decons[i];
                if (decon == null) continue;
                int state = (int)decon.CurState;
                if (state == states[i]) continue;
                states[i] = state;
                bool enter = (state & 1) != 0, exit = (state & 4) != 0, up = (state & 8) != 0;
                if (!listening || (!enter && !exit)) continue;
                var door = enter == up ? decon.LowerDoor : decon.UpperDoor;
                if (door == null) continue;
                Vector2 at = door.transform.position;
                if (Vector2.Distance(ear, at) <= DoorRange) Add(at, true);
            }
        }

        // Puertas normales (las que se cierran por sabotaje): se oyen al cerrarse y al abrirse
        private static void SabotageDoors(bool listening, Vector2 ear)
        {
            var all = ShipStatus.Instance.AllDoors;
            for (int i = 0; all != null && i < all.Length; i++)
            {
                var door = all[i];
                if (door == null) continue;
                bool open = door.IsOpen;
                bool known = doors.TryGetValue(i, out bool before);
                doors[i] = open;
                if (!listening || !known || before == open) continue;
                Vector2 at = door.transform.position;
                if (Vector2.Distance(ear, at) <= DoorRange) Add(at, true);
            }
        }

        private static void Steps(PlayerControl me, Vector2 ear)
        {
            if (Time.time < nextSample) return;
            nextSample = Time.time + Sample;
            var all = PlayerControl.AllPlayerControls;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var p = all[i];
                if (p == null || p == me || p.Data == null || p.Data.IsDead || p.Data.Disconnected || p.inVent ||
                    p.Data.DefaultOutfit.ColorId == GreenColor) continue;
                Vector2 now = p.GetTruePosition();
                bool known = last.TryGetValue(p.PlayerId, out var before);
                last[p.PlayerId] = now;
                if (!known) continue;
                float moved = Vector2.Distance(before, now);
                if (moved < 0.15f || moved > 2f) continue;   // quieto, o teletransportado
                if (Vector2.Distance(ear, now) > StepRange) continue;
                if (heard.TryGetValue(p.PlayerId, out float when) && Time.time - when < StepEvery) continue;
                heard[p.PlayerId] = Time.time;
                Add(now);
            }
        }

        private static void Add(Vector2 source, bool door = false) => pulses.Add(new Pulse { Source = source, Door = door });

        // Tres arcos pequeños que salen uno tras otro a un lado del zombie, hacia el sonido
        private static void Draw(PlayerControl me)
        {
            for (int i = pulses.Count - 1; i >= 0; i--)
            {
                var pulse = pulses[i];
                pulse.Age += Time.deltaTime;
                float t = pulse.Age / PulseLength;
                Vector2 way = pulse.Source - me.GetTruePosition();
                if (t >= 1f) { Remove(i); continue; }
                // Si la fuente queda encima, se apaga poco a poco en vez de cortarse
                float apart = Mathf.Clamp01((way.magnitude - 0.4f) / 0.8f);

                var direction = way.normalized;
                float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
                float near = 1f - Mathf.Clamp01(way.magnitude / DoorRange);   // más cerca = más intenso
                Vector3 center = me.transform.position;
                for (int k = 0; k < Rings; k++)
                {
                    if (pulse.Arcs[k] == null)
                    {
                        var go = new GameObject("ZombieEar") { layer = me.gameObject.layer };
                        pulse.Arcs[k] = go.AddComponent<SpriteRenderer>();
                        pulse.Arcs[k].sprite = Arc(k);
                    }
                    float local = Mathf.Clamp01((t - k * 0.1f) / 0.8f);
                    // Entra enseguida y sale con una cola larga
                    float fade = Mathf.SmoothStep(0f, 1f, local / 0.18f) * (1f - Mathf.SmoothStep(0f, 1f, (local - 0.18f) / 0.82f));
                    float radius = 0.16f + 0.11f * k + 0.05f * local;   // ondas pequeñas
                    float size = 2f * radius / 0.8f;                          // el arco está al 80 % del sprite
                    var transform = pulse.Arcs[k].transform;
                    // Nacen apartadas del personaje, no alrededor de él
                    transform.position = new Vector3(center.x + direction.x * 1.25f, center.y + direction.y * 1.25f, -6f);
                    // Un leve vaivén, distinto en cada arco
                    transform.rotation = Quaternion.Euler(0f, 0f, angle + Mathf.Sin(pulse.Age * 6f + k * 2f) * 5f);
                    transform.localScale = new Vector3(size, size, 1f);
                    // Mismo color para pasos y puertas
                    var color = new Color(0.42f, 0.12f, 0.06f);   // rojo óxido
                    color.a = fade * apart * Mathf.Lerp(0.65f, 1f, near) * (1f - 0.2f * k);
                    pulse.Arcs[k].color = color;
                }
            }
        }

        private static void Remove(int i)
        {
            foreach (var renderer in pulses[i].Arcs)
                if (renderer != null) Object.Destroy(renderer.gameObject);
            pulses.RemoveAt(i);
        }

        public static void Clear()
        {
            for (int i = pulses.Count - 1; i >= 0; i--) Remove(i);
            last.Clear();
            heard.Clear();
            decons.Clear();
            states.Clear();
            doors.Clear();
            ship = null;
            testLeft = 0f;
        }

        // Arco blanco (se tiñe al dibujar) mirando a la derecha: ondulado, de bordes suaves y
        // más fino en las puntas. Cada uno de los tres ondula distinto
        private static Sprite Arc(int variant)
        {
            if (arcs[variant] != null) return arcs[variant];
            const int size = 128;
            const float spread = 55f * Mathf.Deg2Rad;   // abertura a cada lado
            var texture = new Texture2D(size, size) { hideFlags = HideFlags.HideAndDontSave };
            texture.wrapMode = TextureWrapMode.Clamp;
            float half = (size - 1) / 2f, phase = variant * 2.1f;
            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                {
                    float dx = (x - half) / half, dy = (y - half) / half;
                    float a = Mathf.Clamp(Mathf.Atan2(dy, dx), -spread, spread);   // el punto del arco más cercano
                    float curve = 0.8f + 0.04f * Mathf.Sin(a * 5f + phase) + 0.02f * Mathf.Sin(a * 9f - phase);
                    float width = 0.11f * (0.4f + 0.6f * Mathf.Cos(a / spread * Mathf.PI / 2f));
                    float off = Vector2.Distance(new Vector2(dx, dy), new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * curve);
                    float alpha = Mathf.SmoothStep(0f, 1f, (width - off) / (width * 0.8f));
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return arcs[variant] = sprite;
        }
    }
}
