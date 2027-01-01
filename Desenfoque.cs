// Desenfoque pulsante, como una cámara que pierde y recupera el foco. Sin shaders propios:
// se reduce la imagen del juego y se vuelve a ampliar. La interfaz (botones, texto) queda nítida.
using System;
using HarmonyLib;
using UnityEngine;
using Random = UnityEngine.Random;

namespace ZombieInfectionMod
{
    public class FocusBlur : MonoBehaviour
    {
        public FocusBlur(IntPtr ptr) : base(ptr) { }

        private const float Length = 1.6f;     // dos pulsos de foco
        private const float Strength = 1.2f;   // cuánto se reduce la imagen en el punto máximo

        private float next, left, amount;
        private static float requested = -1f;   // momento de una muerte que aún no se ha desenfocado

        // Un pulso inmediato, igual que los de siempre
        public static void Pulse() => requested = Time.time;

        private void Update()
        {
            bool on = Plugin.LocalEffects.Value && Visuals.Flicker.Value && Hud.InRound &&
                ShipStatus.Instance != null && MeetingHud.Instance == null;
            if (!on) { next = left = amount = 0f; requested = -1f; return; }

            // Si mueres, la animación de muerte taparía el efecto: se espera a que termine
            var hud = HudManager.Instance;
            if (requested >= 0f && Time.time - requested >= 0.15f &&
                (hud == null || hud.KillOverlay == null || !hud.KillOverlay.IsOpen))
            {
                requested = -1f;
                left = Length;
                next = Time.time + Random.Range(12f, 28f);
            }

            if (Time.time >= next)
            {
                if (next > 0f) left = Length;
                next = Time.time + Random.Range(12f, 28f);
            }
            left = Mathf.Max(0f, left - Time.deltaTime);
            float t = 1f - left / Length;
            // El segundo pulso es más débil, como el enfoque automático al asentarse
            amount = left > 0f ? Mathf.Abs(Mathf.Sin(t * Mathf.PI * 2f)) * (1f - 0.4f * t) : 0f;
        }

        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (amount <= 0.01f) { Graphics.Blit(source, destination); return; }

            float factor = 1f + Strength * amount;
            // En dos pasos para que no se vea pixelado
            var half = Smaller(source, Mathf.Sqrt(factor));
            var small = Smaller(source, factor);
            var back = Smaller(source, Mathf.Sqrt(factor));
            Graphics.Blit(source, half);
            Graphics.Blit(half, small);
            Graphics.Blit(small, back);
            Graphics.Blit(back, destination);
            RenderTexture.ReleaseTemporary(half);
            RenderTexture.ReleaseTemporary(small);
            RenderTexture.ReleaseTemporary(back);
        }

        private static RenderTexture Smaller(RenderTexture source, float factor)
        {
            var texture = RenderTexture.GetTemporary(Mathf.Max(1, (int)(source.width / factor)),
                Mathf.Max(1, (int)(source.height / factor)), 0, source.format);
            texture.filterMode = FilterMode.Bilinear;
            return texture;
        }
    }

    // Se ejecuta en todos los clientes con el mod: desenfoca si tú mueres o si tú matas
    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.MurderPlayer))]
    internal static class KillBlurPatch
    {
        static void Postfix(PlayerControl __instance, PlayerControl __0, MurderResultFlags __1)
        {
            if ((__1 & MurderResultFlags.Succeeded) == 0 || __0 == null) return;   // los intentos fallidos no cuentan
            if (__instance.AmOwner || __0.AmOwner) FocusBlur.Pulse();
        }
    }
}
