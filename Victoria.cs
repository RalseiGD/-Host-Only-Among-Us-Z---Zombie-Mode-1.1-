// Escena de victoria zombie: rugido, pantalla que se tiñe de rojo, corte a negro y mensaje.
// La ve y la oye quien tenga el mod; el anfitrión espera a que termine antes de cerrar la partida.
using System;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ZombieInfectionMod
{
    internal static class Defeat
    {
        public const float Length = 4.5f;   // lo que espera el anfitrión antes de cerrar la partida
        public const string Signal = "<size=0>☠</size>";
        private const float RedFor = 1.2f, BlackAt = 2.6f, TextAt = 3f;

        private static float time = -1f;
        private static bool seen;
        private static Sprite white;
        private static SpriteRenderer veil;

        public static bool Covering => time >= BlackAt;

        public static void Play()
        {
            Clear();
            seen = true;
            if (!Plugin.LocalEffects.Value) { Hud.Notice(L.T("LOS ZOMBIES GANAN")); return; }
            time = 0f;
            Sounds.Roar();
        }

        public static void Tick()
        {
            if (ShipStatus.Instance == null) { Clear(); seen = false; return; }
            if (!Session.IsHost && !seen) Listen();
            if (time < 0f) return;
            time += Time.deltaTime;
            // Se mantiene hasta que llega la pantalla final (ahí desaparece la nave). En Freeplay se quita sola
            if (time >= (Session.IsFreeplay ? Length + 0.6f : Length + 8f)) { Clear(); return; }
            Veil();
        }

        private static void Veil()
        {
            var cam = Camera.main;
            var hud = HudManager.Instance;
            if (cam == null || hud == null || hud.FullScreen == null) return;
            var full = hud.FullScreen;
            if (veil == null)
            {
                if (white == null)
                {
                    var texture = new Texture2D(4, 4) { hideFlags = HideFlags.HideAndDontSave };
                    for (int x = 0; x < 4; x++)
                        for (int y = 0; y < 4; y++) texture.SetPixel(x, y, Color.white);
                    texture.Apply();
                    white = Sprite.Create(texture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4);
                    white.hideFlags = HideFlags.HideAndDontSave;
                }
                var go = new GameObject("ZombieVictory") { layer = full.gameObject.layer };
                veil = go.AddComponent<SpriteRenderer>();
                veil.sprite = white;
                veil.sortingLayerID = full.sortingLayerID;
                veil.sortingOrder = full.sortingOrder + 60;
                veil.transform.SetParent(cam.transform, false);
            }
            float height = cam.orthographicSize * 2f;
            veil.transform.localPosition = new Vector3(0f, 0f, cam.nearClipPlane + 0.6f);
            veil.transform.localScale = new Vector3(height * cam.aspect * 1.1f, height * 1.1f, 1f);

            float red = Mathf.Clamp01(time / RedFor);
            float black = Mathf.Clamp01((time - BlackAt) / 0.4f);
            var color = Color.Lerp(new Color(0.35f, 0.02f, 0.02f), Color.black, black);
            color.a = Mathf.Lerp(0.6f * red, 1f, black);
            veil.color = color;
        }

        // Se llama desde OnGUI
        public static void Draw()
        {
            if (time < TextAt || Menu.Visible) return;
            int font = Mathf.Max(18, Screen.height / 24);
            var oldBackground = GUI.backgroundColor;
            GUI.backgroundColor = Color.clear;
            GUI.Box(new Rect(0f, Screen.height / 2f - font * 0.6f - 3f, Screen.width, font * 2f),
                $"<size={font}><b><color=#c9615a>{L.T("LOS ZOMBIES GANAN")}</color></b></size>");
            GUI.backgroundColor = oldBackground;
        }

        // Invitado: lee la señal en el nombre del anfitrión
        private static void Listen()
        {
            var all = PlayerControl.AllPlayerControls;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var p = all[i];
                if (p == null || p.Data == null || p.OwnerId != AmongUsClient.Instance.HostId) continue;
                if ((p.Data.PlayerName ?? "").Contains(Signal)) Play();
                return;
            }
        }

        public static void Clear()
        {
            time = -1f;
            if (veil != null) Object.Destroy(veil.gameObject);
            veil = null;
        }
    }
}
