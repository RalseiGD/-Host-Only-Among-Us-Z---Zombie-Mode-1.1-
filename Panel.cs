// Estilo de las ventanas del mod: botones, cajas y casillas.
using System;
using System.Runtime.CompilerServices;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ZombieInfectionMod
{
    // Botones y cajas con esquinas cortadas, como placas viejas. Se ponen al dibujar el mod y se quitan después,
    // para no cambiar el resto de la interfaz
    internal static class Theme
    {
        private const int Size = 24, Cut = 5;
        private static Texture2D box, button, hover, pressed;
        private static Texture2D oldBox, oldButton, oldHover, oldPressed;

        private static bool failed;   // si el estilo falla, se usa el de Unity y las opciones se siguen viendo

        private static void Fail(Exception ex)
        {
            failed = true;
            Plugin.Logger.LogError($"Estilo del menú desactivado: {ex}");
        }

        public static void Apply()
        {
            if (failed) return;
            try { ApplyStyle(); }
            catch (Exception ex) { Fail(ex); }
        }

        public static bool Check(Rect rect, bool value, string label)
        {
            if (!failed)
            {
                try { return DrawCheck(rect, value, label); }
                catch (Exception ex) { Fail(ex); }
            }
            return GUI.Toggle(rect, value, label);
        }

        // Métodos aparte: así el error se puede atrapar aunque al juego le falte una función de Unity
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ApplyStyle()
        {
            if (box == null) box = Rounded(0.2f, 0.94f);
            if (button == null) button = Rounded(0.55f, 1f);
            if (hover == null) hover = Rounded(0.72f, 1f);
            if (pressed == null) pressed = Rounded(0.42f, 1f);

            var b = GUI.skin.button;
            var p = GUI.skin.box;
            oldBox = p.normal.background;
            oldButton = b.normal.background;
            oldHover = b.hover.background;
            oldPressed = b.active.background;
            p.normal.background = box;
            b.normal.background = button;
            b.hover.background = hover;
            b.active.background = pressed;
        }

        private static Texture2D checkOff, checkOn;

        // Casilla propia: la de Unity desentona con el resto del estilo
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool DrawCheck(Rect rect, bool value, string label)
        {
            if (checkOff == null) checkOff = CheckBox(false);
            if (checkOn == null) checkOn = CheckBox(true);

            // Se dibuja con una caja (sin GUI.DrawTexture): la textura mide lo mismo que la casilla
            var style = GUI.skin.box;
            var keep = style.normal.background;
            var tint = GUI.backgroundColor;
            style.normal.background = value ? checkOn : checkOff;
            GUI.backgroundColor = Color.white;
            GUI.Box(new Rect(rect.x, rect.y + 1f, 18f, 18f), "");
            style.normal.background = keep;
            GUI.backgroundColor = tint;
            GUI.Label(new Rect(rect.x + 24f, rect.y, rect.width - 24f, rect.height), label.TrimStart());
            // Botón invisible: se puede pulsar la casilla o su texto
            return GUI.Button(rect, "", GUI.skin.label) ? !value : value;
        }

        // Apagada: hueco oscuro con borde. Marcada: color de acento con una palomita
        private static Texture2D CheckBox(bool on)
        {
            const int size = 18;
            var texture = new Texture2D(size, size) { hideFlags = HideFlags.HideAndDontSave };
            texture.wrapMode = TextureWrapMode.Clamp;
            for (int x = 0; x < size; x++)
                for (int y = 0; y < size; y++)
                {
                    var at = new Vector2(x + 0.5f, y + 0.5f) * 2f;   // medidas sobre 36
                    float dx = Mathf.Max(0f, Mathf.Abs(at.x - 18f) - 9f);
                    float dy = Mathf.Max(0f, Mathf.Abs(at.y - 18f) - 9f);
                    float edge = 8.5f - Mathf.Sqrt(dx * dx + dy * dy);   // distancia hacia dentro del borde
                    Color color;
                    if (on)
                    {
                        color = new Color(0.27f, 0.2f, 0.19f);
                        // La textura empieza por abajo
                        float tick = Mathf.Min(Line(at, new Vector2(9f, 19f), new Vector2(15f, 12f)),
                            Line(at, new Vector2(15f, 12f), new Vector2(27f, 25f)));
                        color = Color.Lerp(color, new Color(0.72f, 0.72f, 0.69f), Mathf.Clamp01(3f - tick));
                    }
                    else color = edge < 3f ? new Color(0.39f, 0.4f, 0.38f) : new Color(0.08f, 0.085f, 0.08f);
                    color.a = Mathf.Clamp01(edge / 2f);
                    texture.SetPixel(x, y, color);
                }
            texture.Apply();
            return texture;
        }

        private static float Line(Vector2 p, Vector2 a, Vector2 b)
        {
            var along = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, along) / along.sqrMagnitude);
            return Vector2.Distance(p, a + along * t);
        }

        public static void Restore()
        {
            if (failed) return;
            GUI.skin.box.normal.background = oldBox;
            GUI.skin.button.normal.background = oldButton;
            GUI.skin.button.hover.background = oldHover;
            GUI.skin.button.active.background = oldPressed;
        }

        private static Texture2D Rounded(float shade, float alpha)
        {
            var texture = new Texture2D(Size, Size) { hideFlags = HideFlags.HideAndDontSave };
            texture.wrapMode = TextureWrapMode.Clamp;
            var grime = new System.Random(11);
            for (int x = 0; x < Size; x++)
                for (int y = 0; y < Size; y++)
                {
                    int side = Mathf.Min(x, Size - 1 - x), end = Mathf.Min(y, Size - 1 - y);
                    // Dos esquinas muy cortadas y dos apenas: no se ve perfecto
                    int cut = (x < Size / 2) == (y >= Size / 2) ? Cut : 2;
                    float inside = side + end >= cut ? 1f : 0f;
                    bool rim = side < 2 || end < 2 || side + end < cut + 2;
                    float tone = rim ? shade + 0.14f : shade * (0.97f + 0.06f * (float)grime.NextDouble());
                    // Más oscuro abajo, como suciedad acumulada
                    if (!rim && y < Size / 3) tone *= 0.93f;
                    texture.SetPixel(x, y, new Color(tone, tone, tone, alpha * inside));
                }
            texture.Apply();
            return texture;
        }
    }
}
