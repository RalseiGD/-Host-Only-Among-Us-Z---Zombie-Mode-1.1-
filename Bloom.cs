// Resplandor (bloom): las zonas más claras de la imagen derraman luz a su alrededor. Sin shaders propios:
// usa los que Unity ya trae. Botones y texto van en otra cámara y quedan nítidos.
using System;
using UnityEngine;

namespace ZombieInfectionMod
{
    public class CameraBloom : MonoBehaviour
    {
        public CameraBloom(IntPtr ptr) : base(ptr) { }

        private const float Threshold = 0.4f;    // brillo a partir del cual algo resplandece; más bajo = más cosas
        private const float Cap = 0.18f;          // tope de luz por zona: evita que la nieve acapare el efecto
        private const float Intensity = 0.72f;    // fuerza del halo, de 0 a 1
        private const float Mix = 0.5f;          // no tocar: va ligado a la compensación de más abajo

        // Estilos: 0 clásico, 1 noche. Cada uno: color del halo,
        // tinte de toda la imagen (blanco = sin cambio) y velo que apaga los colores (el 4.º número es la fuerza)
        private static readonly (Color Glow, Color Scene, Color Haze)[] Styles =
        {
            // Clásico: frío y lúgubre
            (new(0.55f, 0.75f, 1f), new(0.83f, 0.88f, 0.93f), new(0.07f, 0.1f, 0.13f, 0.18f)),
            // Noche: azul profundo y bastante más oscuro
            (new(0.45f, 0.6f, 1f), new(0.62f, 0.68f, 0.85f), new(0.02f, 0.03f, 0.09f, 0.22f)),
        };

        // En Polus se sortea uno por partida con la semilla que manda el anfitrión, así todos ven el mismo.
        // En los demás mapas y fuera de una ronda, siempre el clásico
        private static int Style =>
            Session.IsPolus && Hud.InRound && Hud.RoundSeed != 0 ? Hud.RoundSeed % Styles.Length : 0;

        // Acerca un color (la lluvia, las gotas) al del estilo activo; sin bloom queda como estaba
        private const float WeatherTint = 0.4f;   // 0 = sin teñir, 1 = color del estilo
        public static Color Tinted(Color color)
        {
            if (failed || !Plugin.LocalEffects.Value || !Visuals.Bloom.Value) return color;
            var tinted = Color.Lerp(color, Styles[Style].Glow, WeatherTint);
            tinted.a = color.a;
            return tinted;
        }

        // Factores de mezcla de Unity
        private const int Zero = 0, One = 1, DstColor = 2, SrcColor = 3, OneMinusDstColor = 4,
            SrcAlpha = 5, OneMinusSrcAlpha = 10;

        private static Material flat, textured;
        private static bool failed;

        // Se llama en cada cuadro: pone o apaga el efecto en la cámara principal
        public static void Attach()
        {
            var cam = Camera.main;
            if (cam == null) return;
            bool wanted = !failed && Plugin.LocalEffects.Value && Visuals.Bloom.Value;
            var bloom = cam.GetComponent<CameraBloom>();
            if (bloom == null)
            {
                if (!wanted) return;
                bloom = cam.gameObject.AddComponent<CameraBloom>();
            }
            bloom.enabled = wanted;
        }

        private void OnRenderImage(RenderTexture source, RenderTexture destination)
        {
            if (failed) { Graphics.Blit(source, destination); return; }

            RenderTexture quarter = null, eighth = null, tiny = null, soft = null, softer = null, full = null;
            var previous = RenderTexture.active;
            try
            {
                Prepare();
                var style = Styles[Style];
                int w = source.width, h = source.height;
                quarter = Temp(w / 4, h / 4, RenderTextureFormat.ARGB32);
                Graphics.Blit(source, quarter);

                // Deja solo lo que pasa del umbral y le pone un tope: la nieve brilla como mucho
                // lo mismo que otras superficies claras
                RenderTexture.active = quarter;
                Subtract(Threshold);
                Invert();
                Subtract(1f - Cap);
                Invert();
                Subtract(1f - Cap);
                Fill(Color.white, DstColor, One);              // el doble, para que se note
                Fill(style.Glow * Intensity, Zero, SrcColor);  // color del halo y su fuerza
                Fill(new Color(0f, 0f, 0f, 1f), One, One);     // opaco, sin tocar el color

                // Se difumina reduciendo y volviendo a ampliar
                eighth = Temp(w / 8, h / 8, RenderTextureFormat.ARGB32);
                tiny = Temp(w / 16, h / 16, RenderTextureFormat.ARGB32);
                Graphics.Blit(quarter, eighth);
                Graphics.Blit(eighth, tiny);
                soft = Temp(w / 8, h / 8, RenderTextureFormat.ARGB32);
                softer = Temp(w / 4, h / 4, RenderTextureFormat.ARGB32);
                Graphics.Blit(tiny, soft);
                Graphics.Blit(soft, softer);

                // Se suma la luz en una copia de alta precisión, para que no se recorte a mitad de camino
                full = Temp(w, h, RenderTextureFormat.ARGBHalf);
                Graphics.Blit(source, full);
                RenderTexture.active = full;
                // Cada capa atenúa la imagen; se compensa antes (x2 por capa)
                for (int i = 0; i < 3; i++) Fill(Color.white, DstColor, One);
                Layer(quarter);   // halo cercano
                Layer(eighth);
                Layer(softer);    // halo amplio
                Fill(style.Scene, Zero, SrcColor);
                Fill(style.Haze, SrcAlpha, OneMinusSrcAlpha);

                Graphics.Blit(full, destination);
            }
            catch (Exception ex)
            {
                failed = true;
                Plugin.Logger.LogError($"Bloom desactivado: {ex}");
                Graphics.Blit(source, destination);
            }
            finally
            {
                RenderTexture.active = previous;
                Release(quarter);
                Release(eighth);
                Release(tiny);
                Release(soft);
                Release(softer);
                Release(full);
            }
        }

        private static void Prepare()
        {
            if (flat == null) flat = Make("Hidden/Internal-Colored");
            if (textured == null)
            {
                textured = Make("Sprites/Default");
                textured.SetColor("_Color", Color.white);
                textured.SetColor("_RendererColor", Color.white);
                textured.SetVector("_Flip", new Vector4(1f, 1f, 1f, 1f));
            }
        }

        private static Material Make(string name)
        {
            var shader = Shader.Find(name);
            if (shader == null) throw new Exception($"el juego no incluye el shader {name}");
            return new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        }

        private static RenderTexture Temp(int width, int height, RenderTextureFormat format)
        {
            var texture = RenderTexture.GetTemporary(Mathf.Max(1, width), Mathf.Max(1, height), 0, format);
            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            return texture;
        }

        private static void Release(RenderTexture texture)
        {
            if (texture != null) RenderTexture.ReleaseTemporary(texture);
        }

        private static void Fill(Color color, int source, int destination)
        {
            flat.SetInt("_SrcBlend", source);
            flat.SetInt("_DstBlend", destination);
            flat.SetInt("_Cull", 0);
            flat.SetInt("_ZWrite", 0);
            Quad(flat, color);
        }

        private static void Invert() => Fill(Color.white, OneMinusDstColor, Zero);

        // Resta un valor a la imagen (sin bajar de cero): invertir, sumar y volver a invertir
        private static void Subtract(float value)
        {
            Invert();
            Fill(new Color(value, value, value, 0f), One, One);
            Invert();
        }

        private static void Layer(Texture texture)
        {
            textured.mainTexture = texture;
            Quad(textured, new Color(1f, 1f, 1f, Mix));
        }

        // Rectángulo que cubre toda la imagen
        private static void Quad(Material material, Color color)
        {
            GL.PushMatrix();
            material.SetPass(0);
            GL.LoadOrtho();
            GL.Begin(GL.QUADS);
            GL.Color(color);
            GL.TexCoord2(0f, 0f); GL.Vertex3(0f, 0f, 0f);
            GL.TexCoord2(0f, 1f); GL.Vertex3(0f, 1f, 0f);
            GL.TexCoord2(1f, 1f); GL.Vertex3(1f, 1f, 0f);
            GL.TexCoord2(1f, 0f); GL.Vertex3(1f, 0f, 0f);
            GL.End();
            GL.PopMatrix();
        }
    }
}
