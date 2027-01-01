// Raíces de sangre: hilos finos que salen de la herida, serpentean y se ramifican poco a poco,
// sin cruzar paredes ni objetos sólidos.
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace ZombieInfectionMod
{
    internal class FlowPool
    {
        private readonly int N;                   // píxeles por lado (menos en las de una gota)
        private readonly float speed;
        private const float Squash = 0.6f;        // el suelo se ve en perspectiva
        private const float Margin = 0.04f;       // distancia que se deja hasta la pared
        private const int MaxTips = 24;           // puntas creciendo a la vez

        private class Tip { public Vector2 At; public float Angle, Turn, Width, Phase; public int Left, Length; public bool Main; }
        private readonly float flow;              // hacia dónde escurre

        public readonly Sprite Sprite;
        private readonly Texture2D texture;
        private readonly Vector2 center;
        private readonly float size;
        private readonly Color tone;
        private readonly float[] ink;
        private readonly List<Tip> tips = new();
        private float pending, time;

        public FlowPool(Vector2 center, float size, Vector2 push, Color tone, bool small = false)
        {
            N = small ? 48 : 96;
            speed = small ? 0.6f : 1f;
            ink = new float[N * N];
            this.center = center;
            this.size = size;
            this.tone = tone;

            texture = new Texture2D(N, N) { hideFlags = HideFlags.HideAndDontSave };
            texture.wrapMode = TextureWrapMode.Clamp;
            var clear = new Color(tone.r, tone.g, tone.b, 0f);
            for (int x = 0; x < N; x++)
                for (int y = 0; y < N; y++) texture.SetPixel(x, y, clear);
            Sprite = Sprite.Create(texture, new Rect(0, 0, N, N), new Vector2(0.5f, 0.5f), N);
            Sprite.hideFlags = HideFlags.HideAndDontSave;

            // Una gota central pequeña y unas pocas raíces repartidas alrededor
            var middle = new Vector2(N / 2f, N / 2f);
            Dab(middle, small ? 1.8f : 3.2f);
            int roots = small ? Random.Range(2, 5) : Random.Range(4, 7);
            flow = push != Vector2.zero ? Mathf.Atan2(push.y / Squash, push.x) : Random.Range(0f, Mathf.PI * 2f);
            int main = Random.Range(1, 3);   // uno o dos regueros largos; el resto, lenguas cortas
            for (int i = 0; i < roots; i++)
            {
                bool river = i < main;
                // Las gotas dejan la cola en la dirección en que volaban
                float away = river ? Random.Range(-0.3f, 0.3f)
                    : (Random.value < 0.5f ? -1f : 1f) * Random.Range(small ? 0.1f : 0.4f, small ? 0.35f : 2.2f);
                var from = middle + Random.insideUnitCircle * (small ? 1f : 3f);
                Sprout(from, flow + away,
                    small ? Random.Range(1.3f, 1.9f) : river ? Random.Range(1.8f, 2.4f) : Random.Range(1.7f, 2.4f),
                    small ? (river ? Random.Range(16, 23) : Random.Range(7, 13))
                        : river ? Random.Range(24, 35) : Random.Range(9, 21),
                    river);
            }
            texture.Apply();
        }

        // Otra herida encima: salen un par de raíces nuevas
        public void Feed()
        {
            var middle = new Vector2(N / 2f, N / 2f);
            for (int i = 0; i < 2; i++)
                Sprout(middle + Random.insideUnitCircle * 3f, flow + Random.Range(-1.3f, 1.3f),
                    Random.Range(1.9f, 2.7f), Random.Range(18, 44), i == 0);
            time = 0f;
        }

        public void Step(float dt)
        {
            if (tips.Count == 0) return;
            time += dt;
            // Arranca con ganas y va frenando
            pending += dt * speed * Mathf.Lerp(30f, 8f, time / 3f);
            bool changed = false;
            while (pending >= 1f && tips.Count > 0)
            {
                pending -= 1f;
                for (int i = tips.Count - 1; i >= 0; i--)
                    if (!Grow(tips[i])) tips.RemoveAt(i);
                changed = true;
            }
            if (changed) texture.Apply();
        }

        public bool Covers(Vector2 position)
        {
            int cx = Mathf.FloorToInt(((position.x - center.x) / size + 0.5f) * N);
            int cy = Mathf.FloorToInt(((position.y - center.y) / (size * Squash) + 0.5f) * N);
            // Los hilos son finos: basta con pisar cerca de uno
            for (int x = cx - 4; x <= cx + 4; x++)
                for (int y = cy - 4; y <= cy + 4; y++)
                    if (x >= 0 && y >= 0 && x < N && y < N && ink[y * N + x] > 0.5f) return true;
            return false;
        }

        public void Destroy()
        {
            Object.Destroy(Sprite);
            Object.Destroy(texture);
        }

        private void Sprout(Vector2 at, float angle, float width, int length, bool main)
        {
            if (tips.Count < MaxTips)
                tips.Add(new Tip { At = at, Angle = angle, Width = width, Left = length, Length = length,
                    Main = main, Phase = Random.Range(0f, 6.3f) });
        }

        // Avanza un píxel. Devuelve falso cuando la raíz se acaba
        private bool Grow(Tip tip)
        {
            // Curvas suaves, y los regueros tienden a volver a la pendiente
            tip.Turn = tip.Turn * 0.82f + Random.Range(-0.13f, 0.13f);
            float angle = tip.Angle + tip.Turn;
            if (tip.Main) angle += Mathf.Atan2(Mathf.Sin(flow - angle), Mathf.Cos(flow - angle)) * 0.03f;
            var next = tip.At + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            if (next.x < 3f || next.y < 3f || next.x > N - 4 || next.y > N - 4) return false;
            Vector2 from = World(tip.At), to = World(next);
            if (PhysicsHelpers.AnythingBetween(from, to + (to - from).normalized * Margin,
                Constants.ShipAndObjectsMask, false))
            {
                // Choca: prueba a seguir de lado, pegada al obstáculo
                tip.Angle += Random.value < 0.5f ? 1.2f : -1.2f;
                return --tip.Left > 0;
            }

            tip.At = next;
            tip.Angle = angle;
            // Grosor irregular, como un líquido: apenas se afina y no acaba en aguja
            float edge = Mathf.Min(Mathf.Min(next.x, N - next.x), Mathf.Min(next.y, N - next.y));
            float room = Mathf.Clamp01((edge - 3f) / 10f);
            float done = 1f - (float)tip.Left / tip.Length;
            float thick = tip.Width * room * Mathf.Lerp(1f, 0.4f, done) * (1f + 0.18f * Mathf.Sin(tip.Left * 0.55f + tip.Phase));
            Dab(next, thick);
            return --tip.Left > 0;
        }

        private Vector2 World(Vector2 pixel) =>
            center + new Vector2((pixel.x / N - 0.5f) * size, (pixel.y / N - 0.5f) * size * Squash);

        // Punto redondo de borde suave
        private void Dab(Vector2 at, float radius)
        {
            for (int x = Mathf.Max(0, (int)(at.x - radius - 1f)); x <= Mathf.Min(N - 1, (int)(at.x + radius + 1f)); x++)
                for (int y = Mathf.Max(0, (int)(at.y - radius - 1f)); y <= Mathf.Min(N - 1, (int)(at.y + radius + 1f)); y++)
                {
                    float alpha = Mathf.Clamp01(radius + 0.5f - Vector2.Distance(at, new Vector2(x + 0.5f, y + 0.5f)));
                    if (alpha <= ink[y * N + x]) continue;
                    ink[y * N + x] = alpha;
                    texture.SetPixel(x, y, new Color(tone.r, tone.g, tone.b, alpha));
                }
        }
    }
}
