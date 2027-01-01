// Efectos puramente locales: no envían nada, los ve cualquiera que tenga el mod.
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace ZombieInfectionMod
{
    internal static class Effects
    {
        private const int GreenColor = 2;
        private static readonly Dictionary<byte, int> Colors = new();
        // Sangre: blood.png es una rejilla de 8 columnas y 4 filas.
        // Fila 1: 3 charcos, 1 gota (sin uso) y 4 huellas. Filas 2 y 3: 14 salpicaduras.
        // Algunas también se usan en el visor.
        private const int Columns = 8, Rows = 4, Cells = 32;
        private const int PoolCells = 3, SplashCell = 8;
        // En el visor solo las desparramadas (goteos y rociados); las compactas o alargadas se ven planas
        private static readonly int[] VisorSplashes = { 8, 9, 10, 14, 16, 21 };
        private const float VisorScale = 1.6f;   // tamaño de la mancha respecto al visor
        // Lo que puede caer al suelo: solo gotas y manchas; las manos, tajos y chorreones no parecen salpicaduras
        private static readonly int[] Splashes = { 5, 10, 14, 15, 20, 21, 28, 29 };
        // Manchas según lo que pasó (celdas nuevas de blood.png)
        private static readonly int[] Prints = { 22, 23 };       // suela entera y gastada
        private static readonly int[] Sprays = { 24, 25 };       // rociado hacia la derecha: el golpe

        // Mancha pegada al visor del zombie; el dibujo se sortea en cada transformación
        private class Smear
        {
            public SpriteRenderer Renderer;
            public int Kind = -1;
        }
        private static readonly Dictionary<byte, Smear> VisorBlood = new();
        private const float PrintLife = 30f;     // segundos que duran las gotitas sueltas
        private const float FootLife = 18f;      // segundos que dura una pisada
        private const int MaxPieces = 500;       // al pasarse, se borra la más antigua
        private static Sprite[] blood;
        // Física líquida
        private const float SettleTime = 0.5f;   // rebote de una gota al caer
        private const float PoolTime = 2.8f;     // un charco espeso tarda en extenderse
        private const float MaxSwell = 0.1f;    // cuánto puede crecer al recibir gotas
        private static Sprite droplet;           // gota redonda, solo mientras va por el aire
        private static Color bloodTone;
        private static readonly List<Piece> Landings = new();

        private class Piece
        {
            public GameObject Root;           // aplasta el dibujo para que parezca estar en el suelo
            public SpriteRenderer Renderer;   // va en un hijo, para poder girarlo sin deformar la vista
            public Vector3 From, To;
            public float Age, Flight, Arc, Size;
            public float Life = 90f, Fade = 12f;   // charcos y gotas
            public FlowPool Flow;             // raíces que se van dibujando
            public Piece Roots;               // las raíces que salen de este charco
            public float Wash;                // cuánto la ha lavado la lluvia, de 0 a 1
            public bool? Exposed;             // a la intemperie (se mira una sola vez)
            public bool Pool;                 // solo los charcos se extienden y manchan los pies
            public float Born = Time.time;
            public int Owner = -1;            // jugador que dejó la huella
            public int Cell;                  // dibujo que muestra al caer
            public bool Permanent;            // el charco principal y sus raíces
            public float Opacity = 1f;        // pisadas: cada vez más tenues
            public float Stretch = 1f;        // salpicaduras: alargadas en la dirección del golpe
            public float Spin;                // giro con el que queda en el suelo
            public bool Mist;                 // rocío fino: desaparece en el aire
            public bool Landed, Minor;        // Minor: salpicadura de rebote, no genera más
            public bool Tight;                // charco junto a una pared: no crece
            public bool Feeding;              // está recibiendo sangre de otro contagio o muerte
            public float GoalSize;
            public float Swell, Ripple = -10f;   // crecimiento del charco y momento de su última onda
        }
        private static readonly List<Piece> Stains = new();

        // Rastro: quien pisa un charco deja huellas durante unos segundos
        private const float TrailTime = 3.2f, StepLength = 0.4f, FootDrop = 0.3f;
        private class Walker
        {
            public float Left;
            public Vector3 Last;
            public bool RightFoot;
        }
        private static readonly Dictionary<byte, Walker> Walkers = new();
        private static readonly Dictionary<byte, float> CleanSince = new();   // curados: los charcos anteriores ya no manchan
        private static readonly HashSet<byte> Alive = new();   // para notar el momento en que muere un zombie
        private static int livingLayer;                        // capa de los vivos: la de fantasmas no la ven todos

        // Oscurece toda la sangre: 1 = color original; más bajo = más oscura
        public const float BloodShade = 0.62f;

        public static void Preload()
        {
            if (blood == null) blood = LoadBlood();
        }

        // Salpicadura al azar, para la sangre en la lente
        public static Sprite RandomSplash()
        {
            Preload();
            return blood[Splashes[Random.Range(0, Splashes.Length)]];
        }

        private static void ClearPieces()
        {
            foreach (var piece in Stains)
                Discard(piece);
            Stains.Clear();
        }

        private static void Discard(Piece piece)
        {
            if (piece.Root != null) Object.Destroy(piece.Root);
            piece.Flow?.Destroy();
            piece.Flow = null;
        }

        public static void ClearBlood()
        {
            ClearPieces();
            Walkers.Clear();
            Alive.Clear();
            CleanSince.Clear();
            Wounds.Clear();
        }
        private static readonly Dictionary<byte, TextMeshPro> Labels = new();   // etiquetas propias del mod

        // Se llama en LateUpdate, cuando el juego ya actualizó nombres y atuendos
        public static void Tick()
        {
            CurseClock.Tick();   // antes que quienes la usan
            Extras.Tick();
            Heartbeat.Tick();
            Atmosphere.Tick();
            Evacuation.Tick();
            Defeat.Tick();
            Radio.Tick();
            Rescue.Tick();
            Vhs.Tick();
            Hud.FrameTick();
            Immersion.Tick();
            KnifePop.Tick();
            Storm.Tick();
            Gotas.Tick();   // después de la tormenta, que decide cuánto llueve
            Hearing.Tick();
            Chasquido.Tick();
            ZombieVoices.Tick();
            Hud.ReportButtonTick();
            bool enabled = Plugin.LocalEffects.Value;
            if (ShipStatus.Instance == null) { Colors.Clear(); ClearBlood(); }

            if (!enabled || !Visuals.Blood.Value) ClearPieces();
            if (!enabled || !Visuals.Blood.Value) Wounds.Clear();
            WoundTick(Time.deltaTime);
            AnimateBlood(Time.deltaTime);

            var all = PlayerControl.AllPlayerControls;
            if (all == null) return;
            for (int i = 0; i < all.Count; i++)
            {
                var p = all[i];
                if (p == null || p.Data == null || p.Data.Disconnected) continue;
                ColorTag(p, enabled && Visuals.Tags.Value);
                VisorStain(p, enabled && Visuals.Visor.Value);
                if (!enabled) continue;

                if (ShipStatus.Instance == null) continue;
                // Se deduce de lo visible: pasar a verde en plena partida es una infección
                int color = p.Data.DefaultOutfit.ColorId;
                if (Colors.TryGetValue(p.PlayerId, out int old) && old != GreenColor &&
                    color == GreenColor && !p.Data.IsDead && Hud.InRound &&
                    // El anfitrión sabe quién está infectado: un verde "de fábrica" (dummy) no sangra
                    (!Session.IsHost || Session.IsZombie(p)))
                {
                    var push = AwayFrom(p, true);
                    Splat(p, p.gameObject.layer, 1f, push);
                    Bite(p, p.gameObject.layer, push);
                }
                if (old == GreenColor && color != GreenColor) Clean(p.PlayerId);
                // El verde de antes de la ronda no se anota: así se nota el primer contagio
                if (Hud.InRound || color != GreenColor) Colors[p.PlayerId] = color;

                if (!p.Data.IsDead)
                {
                    livingLayer = p.gameObject.layer;
                    Alive.Add(p.PlayerId);
                    Track(p, Time.deltaTime);
                }
                // Zombie que acaba de morir (cuchillo): la misma sangre que un contagio
                else if (Alive.Remove(p.PlayerId) && color == GreenColor && Hud.InRound)
                {
                    var push = AwayFrom(p, false);
                    Splat(p, livingLayer, 1f, push);
                    Kill(p, livingLayer, push);
                    Evacuation.Shot(p);   // solo hace algo durante la evacuación
                }
            }
        }

        private const float NameGray = 0.7f;   // 1 = blanco; más bajo = más gris

        // El juego reescribe su texto a menudo: en vez de pelear con él, se dibuja una copia pintada
        // y la original se deja sin renderizar.
        private static void ColorTag(PlayerControl p, bool enabled)
        {
            if (p.cosmetics == null || p.cosmetics.nameText == null) return;
            var original = p.cosmetics.nameText;

            // Los avisos del anfitrión se muestran en tu idioma
            string text = L.Localize(original.text);
            bool foreign = text != original.text;
            int end = enabled && !string.IsNullOrEmpty(text) && text[0] == '[' ? text.IndexOf(']') : -1;
            string tag = end < 0 ? null : TagColors.Paint(text.Substring(0, end + 1));

            // Tu propio nombre se dibuja por delante de la niebla. Solo el tuyo: ver los demás sería ventaja
            var hud = HudManager.Instance;
            var map = MapBehaviour.Instance;
            bool front = p.AmOwner && ShipStatus.Instance != null && hud != null && hud.FullScreen != null &&
                p.CanMove && !p.inVent && (map == null || !map.IsOpen) && !Menu.Visible && !Evacuation.Covering;

            Labels.TryGetValue(p.PlayerId, out var copy);
            if (!enabled && !front && !foreign)
            {
                if (copy != null)
                {
                    copy.gameObject.SetActive(false);
                    SetHidden(original, false);
                }
                return;
            }

            var parent = front ? null : original.transform.parent;
            if (copy == null || copy.transform.parent != parent)
            {
                if (copy != null) Object.Destroy(copy.gameObject);
                copy = Object.Instantiate(original, parent);
                Labels[p.PlayerId] = copy;
            }

            // La copia imita a la original, incluido cuándo debe ocultarse
            copy.gameObject.SetActive(original.gameObject.activeSelf);
            copy.enabled = original.enabled;
            // El blanco del nombre se ve grisáceo; las etiquetas pintadas conservan su color
            var color = original.color;
            if (enabled && color.r > 0.9f && color.g > 0.9f && color.b > 0.9f)
                color = new Color(NameGray, NameGray, NameGray, color.a);
            copy.color = color;
            if (!front)
            {
                copy.transform.localPosition = original.transform.localPosition;
                copy.transform.localScale = original.transform.localScale;
            }
            // Los avisos que van detrás del primero (como [Infectado 30s]) también se pintan
            string painted = tag == null ? text : tag + System.Text.RegularExpressions.Regex.Replace(
                text.Substring(end + 1), @"\[[^\[\]]+\]", m => TagColors.Paint(m.Value) ?? m.Value);
            if (copy.text != painted) copy.text = painted;

            SetHidden(copy, false);
            if (front) BringToFront(copy, original, hud.FullScreen);
            SetHidden(original, true);
        }

        // Misma capa que los fundidos de pantalla, que se dibujan encima de las sombras
        private static void BringToFront(TextMeshPro copy, TextMeshPro original, SpriteRenderer full)
        {
            Vector3 position = original.transform.position;
            position.z = full.transform.position.z - 1f;
            copy.transform.position = position;
            copy.transform.localScale = original.transform.lossyScale;

            // Incluye las letras que faltan en la fuente, que van en objetos hijos
            var root = copy.transform;
            for (int i = -1; i < root.childCount; i++)
            {
                var part = i < 0 ? root : root.GetChild(i);
                var renderer = part.GetComponent<MeshRenderer>();
                if (renderer == null) continue;
                part.gameObject.layer = full.gameObject.layer;
                renderer.sortingLayerID = full.sortingLayerID;
                renderer.sortingOrder = full.sortingOrder + 1;
            }
        }

        private static void SetHidden(TextMeshPro label, bool hidden)
        {
            var renderer = label.GetComponent<MeshRenderer>();
            if (renderer != null) renderer.forceRenderingOff = hidden;

            // Las letras que faltan en la fuente (como la í) se dibujan en objetos hijos aparte
            var parent = label.transform;
            for (int i = 0; i < parent.childCount; i++)
            {
                var child = parent.GetChild(i);
                if (child.GetComponent<TMP_SubMesh>() == null) continue;
                var extra = child.GetComponent<MeshRenderer>();
                if (extra != null) extra.forceRenderingOff = hidden;
            }
        }

        // Un charco que se extiende bajo el personaje y gotas que saltan y caen alrededor
        private static Vector3 Feet(PlayerControl p)
        {
            Vector3 body = p.transform.position;
            return new Vector3(body.x, body.y - FootDrop, 0f);
        }

        // La capa hace que las sombras tapen la sangre igual que a los personajes
        private static void Splat(PlayerControl p, int layer, float scale, Vector2 push)
        {
            if (!Visuals.Blood.Value) return;
            Preload();
            var feet = Feet(p);

            float poolSize = Random.Range(1.35f, 1.65f) * scale;
            // Si ya hay un charco ahí, se agranda en vez de poner otro encima
            var old = PoolAt(layer, feet, poolSize);
            if (old != null) Feed(old, poolSize);
            else
            {
                Vector3 center = feet;
                bool tight = FitPool(ref center, ref poolSize);
                var pool = Spawn(layer, Random.Range(0, PoolCells), center, center, poolSize, 0f, 0f);
                pool.Pool = true;
                pool.Permanent = true;   // no se seca ni se borra hasta que termina la partida
                pool.Life = float.MaxValue;
                pool.Tight = tight;
                Place(pool);   // ya como charco, para que empiece pequeño
                pool.Roots = SproutRoots(layer, center, poolSize, push);
                pool.Roots.Permanent = true;
                pool.Roots.Life = float.MaxValue;
            }

            int drops = Random.Range(9, 14);
            for (int i = 0; i < drops; i++)
            {
                // Sin atacante caen alrededor, en un óvalo, porque el suelo se ve en perspectiva
                float angle = Random.Range(0f, Mathf.PI * 2f), reach = Random.Range(0.25f, 0.85f);
                // Con atacante, casi todas salen en abanico alejándose de él
                bool thrown = push != Vector2.zero && i % 5 != 0;
                if (thrown)
                {
                    angle = Mathf.Atan2(push.y, push.x) + Random.Range(-0.4f, 0.4f);
                    reach = Random.Range(0.35f, 1.3f) * scale;
                }
                var to = feet + new Vector3(Mathf.Cos(angle) * reach, Mathf.Sin(angle) * reach * 0.55f, 0f);
                var from = feet + new Vector3(0f, 0.35f, 0f);
                // Cuanto más lejos, más pequeñas y alargadas
                float far = Mathf.InverseLerp(0.35f, 1.3f, reach / scale);
                float size = thrown ? Mathf.Lerp(0.3f, 0.11f, far) * Random.Range(0.85f, 1.15f) : Random.Range(0.14f, 0.26f);
                to = Clip(feet, to, size * 0.4f);
                var drop = Spawn(layer, Splashes[Random.Range(0, Splashes.Length)], from, to, size,
                    Random.Range(0.25f, 0.55f), Random.Range(0.15f, 0.55f));
                if (thrown) drop.Stretch = Mathf.Lerp(1.2f, 1.9f, far);
            }
        }

        // Hilos finos que salen por debajo del charco y avanzan poco a poco
        private static Piece SproutRoots(int layer, Vector3 center, float poolSize, Vector2 push)
        {
            var roots = Spawn(layer, SplashCell, center, center, poolSize * 1.35f, 0f, 0f);
            roots.Flow = new FlowPool(center, roots.Size, push, bloodTone);
            roots.Renderer.sprite = roots.Flow.Sprite;
            roots.Renderer.transform.localRotation = Quaternion.identity;   // debe coincidir con las paredes
            roots.Renderer.flipX = false;
            return roots;
        }

        private static void DropRoots(Piece drop)
        {
            Vector2 travel = drop.To - drop.From;
            // Spawn puede borrar la pieza más antigua: aquí solo se usan datos ya copiados
            var roots = Spawn(drop.Root.layer, SplashCell, drop.To, drop.To, drop.Size * 3.5f, 0f, 0f);
            roots.Flow = new FlowPool(drop.To, roots.Size, travel.normalized, bloodTone, true);
            roots.Renderer.sprite = roots.Flow.Sprite;
            roots.Renderer.transform.localRotation = Quaternion.identity;
            roots.Renderer.flipX = false;
            Place(roots);
        }

        // Dirección contraria al zombie (o policía) más cercano; cero si no hay nadie cerca
        private static Vector2 AwayFrom(PlayerControl victim, bool zombie)
        {
            Vector2 here = victim.transform.position;
            Vector2 result = Vector2.zero;
            float nearest = 2.5f;
            var all = PlayerControl.AllPlayerControls;
            for (int i = 0; all != null && i < all.Count; i++)
            {
                var other = all[i];
                if (other == null || other.PlayerId == victim.PlayerId || other.Data == null || other.Data.IsDead ||
                    (other.Data.DefaultOutfit.ColorId == GreenColor) != zombie) continue;
                Vector2 offset = here - (Vector2)other.transform.position;
                if (offset.magnitude >= nearest) continue;
                nearest = offset.magnitude;
                result = offset.normalized;
            }
            return result;
        }

        // ── Paredes y objetos sólidos: la sangre no los atraviesa ──

        // Qué parte del tramo está despejada, de 0 a 1
        private static float Free(Vector2 from, Vector2 to)
        {
            if (!PhysicsHelpers.AnythingBetween(from, to, Constants.ShipAndObjectsMask, false)) return 1f;
            float clear = 0f, blocked = 1f;
            for (int i = 0; i < 6; i++)
            {
                float middle = (clear + blocked) / 2f;
                if (PhysicsHelpers.AnythingBetween(from, Vector2.Lerp(from, to, middle),
                    Constants.ShipAndObjectsMask, false)) blocked = middle;
                else clear = middle;
            }
            return clear;
        }

        // Acorta el recorrido para que la mancha quede antes de la pared, con su margen
        private static Vector3 Clip(Vector3 from, Vector3 to, float margin)
        {
            Vector3 offset = to - from;
            offset.z = 0f;
            float length = offset.magnitude;
            if (length < 0.001f) return to;
            Vector3 direction = offset / length;
            float reach = length + margin;
            float free = Free(from, from + direction * reach) * reach;
            return free >= reach ? to : from + direction * Mathf.Clamp(free - margin, 0f, length);
        }

        // Aparta el charco de las paredes cercanas y lo encoge si no cabe
        private static bool FitPool(ref Vector3 center, ref float size)
        {
            float wide = size * 0.3f, tall = wide * 0.6f;
            Vector3[] edges = { new(wide, 0f, 0f), new(-wide, 0f, 0f), new(0f, tall, 0f), new(0f, -tall, 0f) };

            Vector3 shift = Vector3.zero;
            foreach (var edge in edges)
                shift -= edge * (1f - Free(center, center + edge));
            bool tight = shift != Vector3.zero;
            if (tight) center = Clip(center, center + shift, 0f);

            float fit = 1f;
            foreach (var edge in edges)
                fit = Mathf.Min(fit, Free(center, center + edge));
            size *= Mathf.Max(0.35f, fit);
            return tight || fit < 1f;
        }

        // ── Charcos que se unen ──
        private const float MaxPool = 1.95f;   // tamaño máximo de un charco alimentado

        // Un charco que se tocaría con el nuevo, sin pared de por medio
        private static Piece PoolAt(int layer, Vector3 at, float size)
        {
            foreach (var pool in Stains)
            {
                if (!pool.Pool || pool.Root == null || pool.Root.layer != layer) continue;
                float reach = (pool.Size + size) * 0.25f;
                float dx = (at.x - pool.To.x) / reach, dy = (at.y - pool.To.y) / (reach * 0.6f);
                if (dx * dx + dy * dy <= 1f && Free(pool.To, at) >= 1f) return pool;
            }
            return null;
        }

        private static void Feed(Piece pool, float size)
        {
            // Se suman las áreas; el charco crece donde está, sin desplazarse
            float goal = Mathf.Min(MaxPool, Mathf.Sqrt(pool.Size * pool.Size + size * size * 0.12f));
            // Si creciendo tocaría una pared, se queda más pequeño
            Vector3 center = pool.To;
            float fitted = goal;
            pool.Tight |= FitPool(ref center, ref fitted);
            pool.GoalSize = Mathf.Max(pool.Size, fitted);
            pool.Feeding = true;
            pool.Ripple = pool.Born = Time.time;
            pool.Wash = 0f;
            if (pool.Roots != null) pool.Roots.Wash = 0f;
            if (pool.Roots?.Flow != null)
            {
                pool.Roots.Flow.Feed();
                pool.Roots.Age = Mathf.Min(pool.Roots.Age, PoolTime);
            }
        }

        // Crece poco a poco y vuelve a verse fresco
        private static void Absorb(Piece pool, float dt)
        {
            pool.Size = Mathf.MoveTowards(pool.Size, pool.GoalSize, dt * 0.5f);
            if (pool.Age > PoolTime) pool.Age = Mathf.MoveTowards(pool.Age, PoolTime, dt * 40f);
            pool.Feeding = pool.Size != pool.GoalSize || pool.Age > PoolTime + 1f;
            Place(pool);
        }

        private static Piece Spawn(int layer, int cell, Vector3 from, Vector3 to, float size, float flight, float arc)
        {
            var root = new GameObject("ZombieBlood") { layer = layer };
            var body = new GameObject("Drawing") { layer = layer };
            body.transform.SetParent(root.transform, false);
            float spin = Random.Range(0f, 360f);
            body.transform.localRotation = Quaternion.Euler(0f, 0f, spin);
            var renderer = body.AddComponent<SpriteRenderer>();
            renderer.sprite = flight > 0f ? droplet : blood[cell];
            renderer.flipX = Random.value < 0.5f;

            var piece = new Piece
            {
                Root = root, Renderer = renderer, From = from, To = to,
                Size = size, Flight = flight, Arc = arc, Cell = cell, Spin = spin
            };
            if (Stains.Count >= MaxPieces)
            {
                // Se sacrifican primero gotas y huellas; los charcos duran más
                int oldest = Mathf.Max(0, Stains.FindIndex(s => !s.Permanent));
                Discard(Stains[oldest]);
                Stains.RemoveAt(oldest);
            }
            Stains.Add(piece);
            Place(piece);
            return piece;
        }

        private static void Track(PlayerControl p, float dt)
        {
            if (!Visuals.Trails.Value) { Walkers.Remove(p.PlayerId); return; }
            if (p.inVent || !p.Visible) { Walkers.Remove(p.PlayerId); return; }
            var feet = Feet(p);
            Walkers.TryGetValue(p.PlayerId, out var walker);

            CleanSince.TryGetValue(p.PlayerId, out float since);
            if (OnPool(feet, since))
            {
                if (walker == null) Walkers[p.PlayerId] = walker = new Walker();
                walker.Left = TrailTime;
                walker.Last = feet;
                return;
            }
            if (walker == null) return;
            walker.Left -= dt;
            if (walker.Left <= 0f) { Walkers.Remove(p.PlayerId); return; }

            Vector3 step = feet - walker.Last;
            float length = step.magnitude;
            if (length < StepLength) return;
            walker.Last = feet;
            if (length > 1.5f) return;   // teletransporte: no se dibuja el salto

            // Huellas alternadas a cada lado, cada vez más débiles
            walker.RightFoot = !walker.RightFoot;
            var side = new Vector3(-step.y, step.x, 0f) / length * (walker.RightFoot ? 0.09f : -0.09f);
            float strength = walker.Left / TrailTime;
            var at = feet + side;
            var print = Spawn(livingLayer, Prints[strength > 0.5f ? 0 : 1], at, at, 0.3f, 0f, 0f);   // cada vez más gastadas
            print.Life = FootLife;
            print.Owner = p.PlayerId;
            print.Fade = 6f;
            print.Opacity = Mathf.Lerp(0.6f, 1f, strength);
            print.Renderer.transform.localRotation =
                Quaternion.Euler(0f, 0f, Mathf.Atan2(step.y, step.x) * Mathf.Rad2Deg);
            print.Renderer.flipX = false;                        // la punta mira hacia donde camina
            print.Renderer.flipY = walker.RightFoot;           // pie izquierdo y derecho
            print.Size *= Mathf.Lerp(0.8f, 1.1f, strength);
            Place(print);
        }

        // Al revivir o curarse deja de manchar: se borran sus huellas y no recoge sangre vieja
        private static void Clean(byte id)
        {
            CleanSince[id] = Time.time;
            Walkers.Remove(id);
            foreach (var piece in Stains)
                if (piece.Owner == id) piece.Age = piece.Life;   // se elimina en el siguiente cuadro
        }

        // La mancha es hija del sprite del visor: se mueve, se voltea y se oculta con él
        private static void VisorStain(PlayerControl p, bool enabled)
        {
            var outfit = p.Data.DefaultOutfit;
            bool zombie = enabled && Hud.InRound && ShipStatus.Instance != null && !p.Data.IsDead && outfit.ColorId == GreenColor;
            var image = p.cosmetics != null && p.cosmetics.visor != null ? p.cosmetics.visor.Image : null;

            VisorBlood.TryGetValue(p.PlayerId, out var smear);
            if (!zombie || outfit.VisorId != "visor_Crack" || image == null || !image.enabled || image.sprite == null)
            {
                if (smear == null) return;
                if (smear.Renderer != null) smear.Renderer.gameObject.SetActive(false);
                if (!zombie) smear.Kind = -1;   // la próxima vez toca otro dibujo
                return;
            }

            if (smear == null) VisorBlood[p.PlayerId] = smear = new Smear();
            var stain = smear.Renderer;
            if (stain == null || stain.transform.parent != image.transform)
            {
                if (stain != null) Object.Destroy(stain.gameObject);
                var go = new GameObject("VisorBlood");
                go.transform.SetParent(image.transform, false);
                smear.Renderer = stain = go.AddComponent<SpriteRenderer>();
            }
            Preload();
            if (smear.Kind < 0) smear.Kind = Random.Range(0, VisorSplashes.Length);
            stain.sprite = blood[VisorSplashes[smear.Kind]];
            stain.color = new Color(BloodShade, BloodShade, BloodShade, 1f);

            var area = image.sprite.bounds;
            float x = image.flipX ? -area.center.x : area.center.x;
            stain.transform.localPosition = new Vector3(x, area.center.y, -0.0001f);   // apenas delante del visor
            stain.transform.localScale = new Vector3(area.size.x * VisorScale, area.size.y * VisorScale, 1f);
            stain.gameObject.layer = image.gameObject.layer;
            stain.sortingLayerID = image.sortingLayerID;
            stain.sortingOrder = image.sortingOrder;
            stain.flipX = image.flipX;
            stain.gameObject.SetActive(true);
        }

        // Los charcos son óvalos; la mancha ocupa cerca de un cuarto del ancho del dibujo
        private static bool OnPool(Vector3 feet, float since)
        {
            foreach (var piece in Stains)
            {
                if (!piece.Pool || piece.Root == null || piece.Born < since || piece.Wash > 0.6f) continue;
                float radius = piece.Size * (1f + piece.Swell) * 0.25f;
                float dx = (feet.x - piece.To.x) / radius, dy = (feet.y - piece.To.y) / (radius * 0.6f);
                if (dx * dx + dy * dy <= 1f) return true;
            }
            return false;
        }

        // La lluvia diluye la sangre que está al aire libre. Lo fino se va antes que los charcos
        private static void RainOn(Piece piece, float dt)
        {
            if (piece.Permanent) return;   // la lluvia tampoco lo borra
            float rain = Storm.RainNow;
            if (rain <= 0f || (piece.Flight > 0f && piece.Age < piece.Flight)) return;
            piece.Exposed ??= Storm.Exposed(piece.To);
            if (piece.Exposed != true) return;

            // Segundos bajo lluvia fuerte hasta desaparecer
            float time = piece.Pool ? 28f : piece.Flow != null ? 14f : piece.Size < 0.35f ? 10f : 18f;
            piece.Wash += dt * rain / time;
            if (piece.Wash >= 1f) piece.Age = piece.Life;
        }

        private static void AnimateBlood(float dt)
        {
            for (int i = Stains.Count - 1; i >= 0; i--)
            {
                var piece = Stains[i];
                if (piece.Root != null)
                {
                    piece.Age += dt;
                    piece.Flow?.Step(dt);
                    RainOn(piece, dt);
                    if (piece.Feeding) Absorb(piece, dt);
                    if (piece.Age < piece.Life)
                    {
                        if (piece.Flight > 0f && !piece.Landed && piece.Age >= piece.Flight) Landings.Add(piece);
                        // La sangre quieta se repasa solo de vez en cuando, para no gastar en cada cuadro
                        bool moving = piece.Age < piece.Flight + SettleTime || piece.Age > piece.Life - piece.Fade ||
                            (piece.Pool && (piece.Age < PoolTime || Time.time - piece.Ripple < 1f));
                        if (moving || (Time.frameCount + i) % (piece.Wash > 0f ? 3 : 30) == 0) Place(piece);
                        continue;
                    }
                    Discard(piece);
                }
                Stains.RemoveAt(i);
            }
            // Fuera del bucle: los impactos crean piezas nuevas
            foreach (var piece in Landings) Land(piece);
            Landings.Clear();
        }

        // Al caer, la gota toma la forma de mancha, alimenta el charco y rebota en gotitas
        private static void Land(Piece piece)
        {
            if (piece.Root == null || piece.Mist) return;
            piece.Landed = true;
            piece.Renderer.sprite = blood[piece.Cell];
            piece.Renderer.transform.localRotation = Quaternion.Euler(0f, 0f, piece.Spin);
            piece.Renderer.transform.localScale = Vector3.one;
            if (piece.Stretch > 1f)
            {
                piece.Renderer.transform.localRotation = Quaternion.Euler(0f, 0f, Heading(piece.To - piece.From));
                piece.Renderer.transform.localScale = new Vector3(piece.Stretch, 1f / Mathf.Sqrt(piece.Stretch), 1f);
            }
            Place(piece);
            // De las gotas que volaban también salen raíces, siguiendo su trayectoria
            if (!piece.Minor && piece.Size >= 0.14f) DropRoots(piece);

            foreach (var pool in Stains)
            {
                if (!pool.Pool || pool.Tight || pool.Root == null) continue;
                float radius = pool.Size * (1f + pool.Swell) * 0.3f;
                float dx = (piece.To.x - pool.To.x) / radius, dy = (piece.To.y - pool.To.y) / (radius * 0.6f);
                if (dx * dx + dy * dy > 1f) continue;
                pool.Swell = Mathf.Min(MaxSwell, pool.Swell + piece.Size * 0.05f);
                pool.Ripple = Time.time;
                break;
            }

            if (piece.Minor || piece.Size < 0.16f) return;
            Vector3 travel = piece.To - piece.From;
            travel.z = 0f;
            int count = Random.Range(1, 3);
            for (int i = 0; i < count; i++)
            {
                var jitter = new Vector3(Random.Range(-0.12f, 0.12f), Random.Range(-0.07f, 0.07f), 0f);
                var to = Clip(piece.To, piece.To + travel.normalized * Random.Range(0.08f, 0.22f) + jitter, 0.05f);
                var small = Spawn(piece.Root.layer, Splashes[Random.Range(0, Splashes.Length)], piece.To, to,
                    piece.Size * Random.Range(0.35f, 0.55f), Random.Range(0.14f, 0.24f), Random.Range(0.06f, 0.16f));
                small.Minor = true;
                small.Life = PrintLife;
                small.Fade = 8f;
            }
        }

        // ── Manchas según el momento ──
        private const float SquashY = 0.6f;   // el suelo se ve en perspectiva

        private static float Heading(Vector3 direction) =>
            Mathf.Atan2(direction.y / SquashY, direction.x) * Mathf.Rad2Deg;

        // Mancha ya en el suelo, orientada a propósito
        private static Piece Stamp(int layer, int[] cells, Vector3 at, float size, float angle)
        {
            var piece = Spawn(layer, cells[Random.Range(0, cells.Length)], at, at, size, 0f, 0f);
            piece.Spin = angle;
            piece.Renderer.transform.localRotation = Quaternion.Euler(0f, 0f, angle);
            piece.Renderer.flipX = false;
            return piece;
        }

        // Rocío de partículas que salen de la herida y se deshacen antes de tocar el suelo
        private static void Mist(int layer, Vector3 from, Vector2 push, int count, float force)
        {
            for (int i = 0; i < count; i++)
            {
                float angle = push == Vector2.zero ? Random.Range(0f, Mathf.PI * 2f)
                    : Mathf.Atan2(push.y, push.x) + Random.Range(-0.7f, 0.7f);
                float reach = Random.Range(0.15f, 0.9f) * force;
                var to = from + new Vector3(Mathf.Cos(angle) * reach, Mathf.Sin(angle) * reach * SquashY - 0.2f, 0f);
                to = Clip(from, to, 0.03f);
                float flight = Random.Range(0.18f, 0.5f);
                var speck = Spawn(layer, Splashes[0], from, to, Random.Range(0.05f, 0.13f),
                    flight, Random.Range(0.05f, 0.45f));
                speck.Mist = true;
                speck.Life = flight;
                speck.Fade = flight * 0.5f;
            }
        }

        // Contagio: rociado en el suelo alejándose del zombie y rocío en el aire
        private static void Bite(PlayerControl p, int layer, Vector2 push)
        {
            if (!Visuals.Blood.Value) return;
            var feet = Feet(p);
            var direction = push == Vector2.zero ? Random.insideUnitCircle.normalized : push;
            var at = Clip(feet, feet + new Vector3(direction.x * 0.55f, direction.y * 0.33f, 0f), 0.3f);
            var spray = Stamp(layer, Sprays, at, Random.Range(1f, 1.3f), Heading(direction));
            spray.Life = PrintLife * 2f;
            Mist(layer, feet + new Vector3(0f, 0.45f, 0f), push, 18, 1f);
        }

        // Muerte a cuchillo: la misma mancha que un contagio, más unos chorros que van perdiendo fuerza
        private static void Kill(PlayerControl p, int layer, Vector2 push)
        {
            if (!Visuals.Blood.Value) return;
            Bite(p, layer, push);
            Wounds.Add(new Wound { At = Feet(p), Layer = layer, Push = push });
        }

        private class Wound
        {
            public Vector3 At;
            public int Layer, Beats;
            public Vector2 Push;
            public float Next = 0.35f;
        }
        private static readonly List<Wound> Wounds = new();
        private const int WoundBeats = 5;

        private static void WoundTick(float dt)
        {
            for (int i = Wounds.Count - 1; i >= 0; i--)
            {
                var wound = Wounds[i];
                wound.Next -= dt;
                if (wound.Next > 0f) continue;
                float strength = 1f - wound.Beats / (float)WoundBeats;
                wound.Next = 0.3f + 0.12f * wound.Beats;   // el pulso se apaga
                Mist(wound.Layer, wound.At + new Vector3(0f, 0.2f, 0f), wound.Push,
                    Mathf.RoundToInt(10f * strength), strength);
                if (++wound.Beats >= WoundBeats) Wounds.RemoveAt(i);
            }
        }

        private static void Place(Piece piece)
        {
            bool flying = piece.Flight > 0f && piece.Age < piece.Flight;
            float t = flying ? piece.Age / piece.Flight : 1f;
            // Sin arco es un goteo: cae acelerando, como con gravedad
            Vector3 pos = Vector3.Lerp(piece.From, piece.To, piece.Arc > 0f ? t : t * t);
            pos.y += piece.Arc * 4f * t * (1f - t);   // parábola
            // En el suelo queda detrás del personaje; en el aire, por delante
            // Las raíces van debajo de las demás manchas, para no taparlas
            pos.z = piece.To.y / 1000f + (flying ? -0.004f : piece.Flow != null ? 0.003f : 0.002f);
            piece.Root.transform.position = pos;

            float size = piece.Size, wide = 1f, tall = flying ? 1f : 0.6f;
            if (flying)
            {
                // La gota se estira en la dirección en que se mueve, más cuanto más rápido va
                Vector3 move = piece.To - piece.From;
                if (piece.Arc > 0f) move.y += piece.Arc * 4f * (1f - 2f * t);
                else move *= 2f * t;
                float stretch = 1f + Mathf.Clamp(new Vector2(move.x, move.y).magnitude * 0.4f, 0f, 0.6f);
                var drawing = piece.Renderer.transform;
                drawing.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(move.y, move.x) * Mathf.Rad2Deg);
                drawing.localScale = new Vector3(stretch, 1f / Mathf.Sqrt(stretch), 1f);
            }
            else if (piece.Pool)
            {
                // Se extiende rápido, va frenando y ondula mientras está fresco o le cae algo
                float left = 1f - Mathf.Clamp01(piece.Age / PoolTime);
                size *= Mathf.Lerp(0.3f, 1f, 1f - left * left * left) * (1f + piece.Swell);
                float hit = Mathf.Clamp01(1f - (Time.time - piece.Ripple));
                float wave = Mathf.Sin(piece.Age * 6f) * (0.012f * left + 0.008f * hit);   // apenas se nota
                wide += wave;
                tall *= 1f - wave;
            }
            else if (piece.Flight > 0f)
            {
                // Impacto: se aplasta, rebota y se asienta
                float since = piece.Age - piece.Flight;
                if (since < SettleTime)
                {
                    float wobble = Mathf.Exp(-8f * since) * Mathf.Cos(26f * since) * 0.18f;
                    size *= Mathf.Lerp(0.8f, 1f, since / SettleTime);
                    wide += wobble;
                    tall *= 1f - wobble;
                }
            }
            // Al diluirse se esparce un poco (las raíces no, para no invadir paredes)
            if (piece.Flow == null && !piece.Tight) size *= 1f + 0.12f * piece.Wash;
            piece.Root.transform.localScale = new Vector3(size * wide, size * tall, 1f);

            // Todas del mismo rojo, para que al superponerse se fundan; solo se desvanecen al final
            float alpha = Mathf.Clamp01((piece.Life - piece.Age) / piece.Fade);
            alpha *= 1f - Mathf.SmoothStep(0f, 1f, piece.Wash);
            alpha *= piece.Opacity;
            piece.Renderer.color = new Color(BloodShade, BloodShade, BloodShade, alpha);
        }

        // Gota redonda, del mismo rojo que los dibujos
        private static Sprite MakeDroplet(Color tone)
        {
            const int Size = 32;
            var texture = new Texture2D(Size, Size) { hideFlags = HideFlags.HideAndDontSave };
            texture.wrapMode = TextureWrapMode.Clamp;
            for (int x = 0; x < Size; x++)
                for (int y = 0; y < Size; y++)
                {
                    float dx = (x - 15.5f) / 15.5f, dy = (y - 15.5f) / 15.5f;
                    var color = tone;   // sin brillo: el mismo rojo que las manchas
                    color.a = Mathf.Clamp01((1f - Mathf.Sqrt(dx * dx + dy * dy)) * 6f);
                    texture.SetPixel(x, y, color);
                }
            texture.Apply();
            // En el aire se ve pequeña, acorde con la mancha que deja
            var sprite = Sprite.Create(texture, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), Size * 2.8f);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        // Color medio de blood.png, para que la gota combine
        private static Color BloodTone(Texture2D texture)
        {
            float r = 0f, g = 0f, b = 0f;
            int count = 0;
            for (int x = 0; x < texture.width; x += 6)
                for (int y = 0; y < texture.height; y += 6)
                {
                    var c = texture.GetPixel(x, y);
                    if (c.a < 0.8f) continue;
                    r += c.r; g += c.g; b += c.b;
                    count++;
                }
            return count == 0 ? new Color(0.55f, 0.02f, 0.02f) : new Color(r / count, g / count, b / count);
        }

        // Charco plano e irregular: cuerpo descentrado, lenguas que se escapan y salpicado fino alrededor
        private static Sprite MakePool(int variant, Color tone)
        {
            const int side = 256;
            var random = new System.Random(41 + variant * 17);
            float Next(float min, float max) => min + (float)random.NextDouble() * (max - min);
            Vector2 Around(float far) { float a = Next(0f, 6.28f); return new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * far; }

            // Trazos de grosor variable (inicio, fin y radio en cada extremo); un punto es un trazo sin largo
            var strokes = new List<(Vector2 A, Vector2 B, float Ra, float Rb)>();
            void Dot(Vector2 at, float radius) => strokes.Add((at, at, radius, radius));
            Dot(Vector2.zero, side * 0.17f);
            for (int i = 0; i < 6; i++) Dot(Around(side * Next(0.08f, 0.2f)), side * Next(0.05f, 0.12f));
            for (int i = 0; i < 3; i++)   // lenguas, con una gota en la punta
            {
                var end = Around(side * Next(0.3f, 0.4f));
                float tip = side * Next(0.012f, 0.022f);
                strokes.Add((end * 0.3f, end, side * Next(0.045f, 0.07f), tip));
                Dot(end, tip * 1.5f);
            }
            int body = strokes.Count;
            for (int i = 0; i < 28; i++) Dot(Around(side * Next(0.27f, 0.46f)), side * Next(0.004f, 0.016f));

            var texture = new Texture2D(side, side) { hideFlags = HideFlags.HideAndDontSave };
            texture.wrapMode = TextureWrapMode.Clamp;
            float shift = variant * 13.7f;
            for (int x = 0; x < side; x++)
                for (int y = 0; y < side; y++)
                {
                    var at = new Vector2(x - side / 2f, y - side / 2f);
                    // Se deforma el espacio con ruido a dos escalas: así el borde nunca es un círculo
                    var warped = at + new Vector2(
                        (Mathf.PerlinNoise(x * 0.035f + shift, y * 0.035f) - 0.5f) * 26f +
                        (Mathf.PerlinNoise(x * 0.11f, y * 0.11f + shift) - 0.5f) * 9f,
                        (Mathf.PerlinNoise(x * 0.035f, y * 0.035f + shift + 5f) - 0.5f) * 26f +
                        (Mathf.PerlinNoise(x * 0.11f + shift + 9f, y * 0.11f) - 0.5f) * 9f);
                    float inside = -side;
                    for (int i = 0; i < strokes.Count; i++)
                    {
                        var k = strokes[i];
                        var point = i < body ? warped : at;   // las gotitas sueltas quedan redondas
                        var along = k.B - k.A;
                        float t = along.sqrMagnitude > 0f
                            ? Mathf.Clamp01(Vector2.Dot(point - k.A, along) / along.sqrMagnitude) : 0f;
                        inside = Mathf.Max(inside, Mathf.Lerp(k.Ra, k.Rb, t) - (point - k.A - along * t).magnitude);
                    }
                    // El margen del dibujo queda siempre vacío, para que nada se vea cortado
                    float alpha = x < 2 || y < 2 || x > side - 3 || y > side - 3 ? 0f : Mathf.Clamp01(inside + 0.5f);
                    texture.SetPixel(x, y, new Color(tone.r, tone.g, tone.b, alpha));
                }
            texture.Apply();
            var sprite = Sprite.Create(texture, new Rect(0, 0, side, side), new Vector2(0.5f, 0.5f), side);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

        // Dibujos propios (blood.png), incluidos dentro de la DLL
        private static Sprite[] LoadBlood()
        {
            byte[] png;
            using (var source = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("blood.png"))
            using (var memory = new System.IO.MemoryStream())
            {
                source.CopyTo(memory);
                png = memory.ToArray();
            }

            var texture = new Texture2D(2, 2) { hideFlags = HideFlags.HideAndDontSave };
            ImageConversion.LoadImage(texture, png);
            texture.wrapMode = TextureWrapMode.Clamp;

            bloodTone = BloodTone(texture);
            droplet = MakeDroplet(bloodTone);

            // Cada dibujo mide 1 unidad; el tamaño final se da con la escala
            float side = texture.width / (float)Columns;
            var sprites = new Sprite[Cells];
            for (int i = 0; i < Cells; i++)
            {
                // Unity cuenta las filas desde abajo
                var cell = new Rect(i % Columns * side, (Rows - 1 - i / Columns) * side, side, side);
                sprites[i] = Sprite.Create(texture, cell, new Vector2(0.5f, 0.5f), side);
                sprites[i].hideFlags = HideFlags.HideAndDontSave;
            }
            // Los charcos no salen del PNG: sus dibujos de estrella parecían bichos
            for (int i = 0; i < PoolCells; i++) sprites[i] = MakePool(i, bloodTone);
            return sprites;
        }
    }
}
