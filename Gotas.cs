// Gotas de lluvia en la lente: aparecen solo a la intemperie, y se secan solas.
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;
using Random = UnityEngine.Random;

namespace ZombieInfectionMod
{
    internal static class Gotas
    {
        private const int MaxDrops = 18;         // gotas a la vez
        private const float PerSecond = 4f;      // cuántas caen con lluvia fuerte
        private const float DryIndoors = 3f;     // bajo techo se secan así de veces más rápido
        private const float Opacity = 0.6f;
        private const float Shine = 0.6f;        // cuánto se iluminan al caminar, de 0 a 1
        private const float Waves = 2.2f;        // cuántas veces cambia el reflejo al avanzar
        private static readonly Color Rest = new(0.55f, 0.68f, 0.8f), Lit = new(0.9f, 0.96f, 1f);

        private class Drop
        {
            public SpriteRenderer Renderer;
            public Vector2 Spot;                 // en fracciones de pantalla, desde el centro
            public float Size, Age, Life;
        }

        private static readonly List<Drop> drops = new();
        private static Sprite sprite;
        private static float pending, walking;
        private static Vector2 lastPosition;

        public static void Tick()
        {
            var cam = Camera.main;
            var hud = HudManager.Instance;
            var me = PlayerControl.LocalPlayer;
            if (ShipStatus.Instance == null || cam == null || hud == null || hud.FullScreen == null ||
                me == null || me.Data == null || !Plugin.LocalEffects.Value || !Visuals.LensRain.Value ||
                MeetingHud.Instance != null || Evacuation.Covering) { Clear(); return; }

            float dt = Time.deltaTime;
            float rain = Storm.RainNow;
            bool outside = !me.Data.IsDead && !me.inVent && Storm.Exposed(me.GetTruePosition());
            if (outside && rain > 0f)
            {
                pending += dt * PerSecond * Mathf.Clamp01(rain);
                while (pending >= 1f)
                {
                    pending -= 1f;
                    if (drops.Count < MaxDrops) drops.Add(New());
                }
            }
            else pending = 0f;

            // Cuánto te mueves, suavizado; un salto grande (conductos) no cuenta
            Vector2 position = me.GetTruePosition();
            float moved = Vector2.Distance(position, lastPosition);
            lastPosition = position;
            walking = Mathf.MoveTowards(walking, moved > 0.001f && moved < 1f ? 1f : 0f, dt * 3f);

            var full = hud.FullScreen;
            float height = cam.orthographicSize * 2f, width = height * cam.aspect;
            Vector2 center = cam.transform.position;
            for (int i = drops.Count - 1; i >= 0; i--)
            {
                var drop = drops[i];
                drop.Age += outside ? dt : dt * DryIndoors;
                if (drop.Age >= drop.Life)
                {
                    Destroy(drop);
                    drops.RemoveAt(i);
                    continue;
                }
                if (drop.Renderer == null) drop.Renderer = Make(full);

                float t = drop.Age / drop.Life;
                float size = height * drop.Size * (1f - 0.25f * t);   // se encoge al secarse
                drop.Renderer.transform.position = new Vector3(center.x + drop.Spot.x * width,
                    center.y + drop.Spot.y * height, full.transform.position.z - 39f);
                drop.Renderer.transform.localScale = new Vector3(size, size, 1f);
                float alpha = Mathf.Clamp01(drop.Age / 0.12f) * (1f - Mathf.SmoothStep(0.45f, 1f, t));
                // El reflejo depende de tus coordenadas y del sitio de la gota: al caminar recorre la lente
                float wave = 0.5f + 0.5f * Mathf.Sin((position.x + position.y * 0.7f) * Waves +
                    drop.Spot.x * 6f + drop.Spot.y * 4f);
                float light = Shine * walking * wave * wave;
                var color = CameraBloom.Tinted(Color.Lerp(Rest, Lit, light));
                color.a = Mathf.Clamp01(Opacity * (1f + light * 0.5f)) * alpha;
                drop.Renderer.color = color;
            }
        }

        // Todas casi del mismo tamaño y forma
        private static Drop New() => new()
        {
            Spot = new Vector2(Random.Range(-0.49f, 0.49f), Random.Range(-0.45f, 0.48f)),
            Size = Random.Range(0.022f, 0.028f),
            Life = Random.Range(3f, 4f)
        };

        private static SpriteRenderer Make(SpriteRenderer full)
        {
            if (sprite == null) sprite = MakeSprite();
            var go = new GameObject("ZombieRainDrop") { layer = full.gameObject.layer };
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = Color.clear;
            renderer.transform.SetParent(full.transform.parent, false);
            renderer.sortingLayerID = full.sortingLayerID;
            renderer.sortingOrder = full.sortingOrder + 39;
            return renderer;
        }

        // Gota de agua sin contorno: blanca y translúcida (el color se le da al dibujarla)
        private static Sprite MakeSprite()
        {
            const int size = 64;
            var texture = new Texture2D(size, size) { hideFlags = HideFlags.HideAndDontSave };
            texture.wrapMode = TextureWrapMode.Clamp;
            float half = (size - 1) / 2f;
            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                {
                    float dx = (x - half) / half, dy = (y - half) / half;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    float body = Mathf.SmoothStep(0f, 1f, (1f - r) / 0.35f);   // borde suave
                    var color = new Color(1f, 1f, 1f, body * (0.35f + 0.2f * Mathf.Clamp01(-dy)));
                    texture.SetPixel(x, y, color);
                }
            texture.Apply();
            var result = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
            result.hideFlags = HideFlags.HideAndDontSave;
            return result;
        }

        private static void Destroy(Drop drop)
        {
            if (drop.Renderer != null) Object.Destroy(drop.Renderer.gameObject);
        }

        public static void Clear()
        {
            foreach (var drop in drops) Destroy(drop);
            drops.Clear();
            pending = 0f;
        }
    }
}
