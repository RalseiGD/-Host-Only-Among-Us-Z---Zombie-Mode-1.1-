// Chasquido de walkie-talkie al reencontrarte con otro policía y estática muy baja cuando estás solo.
// Todo se deduce en tu pantalla y sin señales nuevas. El chasquido es Chasquido.wav; la estática se genera aquí.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ZombieInfectionMod
{
    internal static class Chasquido
    {
        private const int GreenColor = 2;
        private const float Near = 2.5f;        // a esta distancia suena el clic
        private const float Away = 4f;          // debe alejarse esto para que vuelva a sonar
        private const float Again = 8f;         // espera mínima con la misma persona
        private const float Gap = 1.2f;         // espera entre dos clics cualesquiera
        private const float Alone = 7f;         // sin nadie dentro de este radio estás solo
        private const float AloneAfter = 4f;    // segundos solo antes de oír la estática
        private const float ClickVolume = 1f, HissVolume = 0.05f;

        private class Mate { public bool Near; public float Heard = -100f; }

        private static readonly Dictionary<byte, Mate> mates = new();
        private static AudioSource click, hiss;
        private static AudioClip clickClip, hissClip;
        private static bool clickTried;
        private static float lastClick = -100f, aloneFor;

        // Freeplay: oír el chasquido
        public static void Test()
        {
            var me = PlayerControl.LocalPlayer;
            if (me == null || ShipStatus.Instance == null) return;
            Click();
        }

        public static void Tick()
        {
            var me = PlayerControl.LocalPlayer;
            if (ShipStatus.Instance == null || me == null || me.Data == null ||
                !Plugin.LocalEffects.Value || !Visuals.Snap.Value) { Clear(); return; }
            if (!Hud.InRound || me.Data.IsDead || me.Data.DefaultOutfit.ColorId == GreenColor ||
                MeetingHud.Instance != null || Evacuation.Covering)
            {
                mates.Clear();
                aloneFor = 0f;
                Hiss(0f);
                return;
            }

            Vector2 here = me.GetTruePosition();
            bool company = false;
            var all = PlayerControl.AllPlayerControls;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var p = all[i];
                // Un portador oculto se ve como policía, así que suena igual y no se delata
                if (p == null || p == me || p.Data == null || p.Data.IsDead || p.Data.Disconnected ||
                    p.inVent || p.Data.DefaultOutfit.ColorId == GreenColor) continue;

                Vector2 there = p.GetTruePosition();
                float distance = Vector2.Distance(here, there);
                if (distance <= Alone) company = true;

                if (!mates.TryGetValue(p.PlayerId, out var mate))
                {
                    // Quien ya está a tu lado al empezar no suena: evita una ráfaga en la salida
                    mates[p.PlayerId] = new Mate { Near = distance <= Away };
                    continue;
                }
                if (distance > Away) mate.Near = false;
                else if (!mate.Near && distance <= Near &&
                    !PhysicsHelpers.AnythingBetween(here, there, Constants.ShipAndObjectsMask, false))
                {
                    mate.Near = true;
                    if (Time.time - mate.Heard < Again || Time.time - lastClick < Gap) continue;
                    mate.Heard = lastClick = Time.time;
                    Click();
                }
            }

            // La estática solo aparece cuando ya hay un zombie suelto
            aloneFor = !company && Hud.Active ? aloneFor + Time.deltaTime : 0f;
            Hiss(aloneFor >= AloneAfter ? HissVolume : 0f);
        }

        private static void Click()
        {
            if (!clickTried) { clickTried = true; clickClip = Load("click.wav", "ZombieClick", "Chasquido.wav"); }
            if (clickClip == null) return;
            if (click == null) click = Source("ZombieClick");
            click.volume = Mathf.Clamp01(ModVolume.Sfx) * ClickVolume * Priority.Background;
            click.PlayOneShot(clickClip);
        }

        // Entra y sale poco a poco; al apagarse del todo se detiene
        private static void Hiss(float wanted)
        {
            wanted *= Mathf.Clamp01(ModVolume.Sfx) * Priority.Background;
            if (hiss == null)
            {
                if (wanted <= 0f) return;
                if (hissClip == null) hissClip = MakeHiss();
                hiss = Source("ZombieHiss");
                hiss.clip = hissClip;
                hiss.loop = true;
                hiss.volume = 0f;
                hiss.Play();
            }
            // Al volver la compañía se corta antes de lo que tarda en entrar
            float speed = wanted > hiss.volume ? 0.03f : 0.15f;
            hiss.volume = Mathf.MoveTowards(hiss.volume, wanted, Time.deltaTime * speed);
            if (wanted <= 0f && hiss.volume <= 0f) StopHiss();
        }

        private static void StopHiss()
        {
            if (hiss != null) Object.Destroy(hiss.gameObject);
            hiss = null;
        }

        private static AudioSource Source(string name)
        {
            var source = new GameObject(name).AddComponent<AudioSource>();
            source.spatialBlend = 0f;
            return source;
        }

        // WAV de 16 bits dentro de la DLL; también lo usa el disparo de la evacuación
        internal static AudioClip Load(string resource, string clipName, string file)
        {
            using var source = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource);
            if (source == null)
            {
                Plugin.Logger.LogError($"Audio: la DLL no trae {resource}. Revisa el .csproj y {file}.");
                return null;
            }
            using var memory = new MemoryStream();
            source.CopyTo(memory);
            byte[] wav = memory.ToArray();

            int channels = 1, rate = 48000;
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
                    var clip = AudioClip.Create(clipName, samples.Length / channels, channels, rate, false);
                    clip.hideFlags = HideFlags.HideAndDontSave;
                    clip.SetData(samples, 0);
                    return clip;
                }
                chunk += 8 + size + (size & 1);
            }
            Plugin.Logger.LogError($"Audio: {file} debe ser un WAV de 16 bits.");
            return null;
        }

        // Dos segundos de estática de radio que se repiten
        private static AudioClip MakeHiss()
        {
            const int rate = 22050;
            var samples = new float[rate * 2];
            var noise = new System.Random(23);
            var band = new Band();
            for (int i = 0; i < samples.Length; i++)
                samples[i] = band.Next((float)(noise.NextDouble() * 2.0 - 1.0));
            return Clip("ZombieHiss", samples, rate);
        }

        // Deja solo las frecuencias de una radio de mano (ni graves ni agudos finos)
        private struct Band
        {
            private float low1, low2, floor;

            public float Next(float input)
            {
                low1 += 0.55f * (input - low1);
                low2 += 0.55f * (low1 - low2);
                floor += 0.13f * (low2 - floor);
                return (low2 - floor) * 1.6f;
            }
        }

        private static AudioClip Clip(string name, float[] samples, int rate)
        {
            var clip = AudioClip.Create(name, samples.Length, 1, rate, false);
            clip.hideFlags = HideFlags.HideAndDontSave;
            clip.SetData(samples, 0);
            return clip;
        }

        public static void Clear()
        {
            mates.Clear();
            StopHiss();
            aloneFor = 0f;
        }
    }
}
