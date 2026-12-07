using UnityEngine;
using UnityEngine.UI;

namespace AGL3D
{
    /// <summary>
    /// Étiquette « 4 · Évier » reliée à l'élément par une tige : verte, orange, rouge, grise si
    /// l'élément n'est pas noté, bleue pour un compteur. Toujours face à la caméra, à taille fixe
    /// à l'écran. Enfant de l'élément, elle se clique comme lui.
    /// </summary>
    [DisallowMultipleComponent]
    public class PointMarker : MonoBehaviour
    {
        public enum Kind { Element, WaterMeter, ElectricityMeter }

        [SerializeField] private RectTransform labelPanel;
        [SerializeField] private RectTransform frame;
        [SerializeField] private Image border;
        [SerializeField] private Image background;
        [SerializeField] private Image stem;
        [SerializeField] private Image icon;
        [SerializeField] private Text labelText;
        [SerializeField] private BoxCollider clickArea;
        [SerializeField] private Sprite drop;
        [SerializeField] private Sprite bolt;
        [Tooltip("Taille à l'écran : 1 = une unité du cadre pour un pixel CSS de la page.")]
        [SerializeField] private float screenScale = 1.3f;
        [Tooltip("Jusqu'à cette distance (m), l'étiquette garde sa pleine taille.")]
        [SerializeField] private float fullSizeDistance = 6f;
        [Tooltip("À partir de cette distance (m), l'étiquette est à sa taille minimale.")]
        [SerializeField] private float minSizeDistance = 14f;
        [Tooltip("Taille minimale, en part de la pleine taille.")]
        [SerializeField, Range(0.2f, 1f)] private float minSize = 0.6f;

        [Header("Apparition")]
        [Tooltip("Durée du « pop » de l'étiquette qui apparaît ou change d'état, en secondes.")]
        [SerializeField] private float popDuration = 0.4f;
        [Tooltip("Taille de départ du pop quand l'étiquette change d'état (elle part de 0 en apparaissant).")]
        [SerializeField, Range(0f, 1f)] private float changeStart = 0.75f;
        [Tooltip("Durée du halo qui s'élargit autour du cadre, en secondes.")]
        [SerializeField] private float haloDuration = 0.7f;
        [Tooltip("De combien le halo dépasse du cadre à la fin, en unités de l'étiquette.")]
        [SerializeField] private float haloGap = 18f;
        [Tooltip("Opacité du halo à son départ.")]
        [SerializeField, Range(0f, 1f)] private float haloOpacity = 0.55f;

        private struct Palette
        {
            public Color Background, Border, TextColor;
            public Palette(string background, string border, string labelText)
            {
                ColorUtility.TryParseHtmlString(background, out Background);
                ColorUtility.TryParseHtmlString(border, out Border);
                ColorUtility.TryParseHtmlString(labelText, out TextColor);
            }
        }

        private static readonly Palette Good = new Palette("#1C3A1A", "#2E5C27", "#5DBB3F");
        private static readonly Palette Worn = new Palette("#3A2310", "#6B3F17", "#F0A54A");
        private static readonly Palette Bad = new Palette("#3D1517", "#6E242A", "#F0656C");
        private static readonly Palette Meter = new Palette("#12284A", "#1F4275", "#7FB2F5");
        private static readonly Palette Unrated = new Palette("#2B2E33", "#4A4F57", "#B9BEC6");

        private Camera cam;
        private float stemHeight = -1f;

        /// <summary>Instant (Time.time) où commence l'animation d'apparition ; négatif s'il n'y en a pas.</summary>
        private float animationStart = -1f;
        /// <summary>Vrai quand l'étiquette apparaît : elle part de rien.</summary>
        private bool fromZero;
        private Image halo;
        private Color haloColor;

        /// <summary>État affiché : "bon", "usage", "mauvais", ou vide pour un élément pas encore noté.</summary>
        public string State { get; private set; }

        /// <summary>Numéro affiché, qui départage deux étiquettes au même endroit.</summary>
        public int Number { get; private set; }

        /// <summary>Taille du cadre, en unités de l'étiquette.</summary>
        public Vector2 FrameSize => frame.rect.size;

        /// <summary>Hauteur de la tige au repos, en unités de l'étiquette.</summary>
        public float StemHeight
        {
            get
            {
                if (stemHeight < 0f) stemHeight = stem.rectTransform.sizeDelta.y;
                return stemHeight;
            }
        }

        /// <summary>Pixels de l'écran pour un pixel CSS (écrans haute densité).</summary>
        public static float Density => Screen.dpi > 0f ? Mathf.Max(Screen.dpi / 96f, 1f) : 1f;

        /// <summary>
        /// Pixels de l'écran (ceux de <see cref="Screen"/>) pour une unité de l'étiquette, vue
        /// d'une caméra à cette distance.
        /// </summary>
        public float PixelsPerUnit(float distance)
        {
            float spacing = Mathf.InverseLerp(fullSizeDistance, minSizeDistance, distance);
            return Density * screenScale * Mathf.Lerp(1f, minSize, spacing);
        }

        /// <summary>
        /// Décale le cadre de <paramref name="offset"/> unités : vers le haut en allongeant la
        /// tige, sur le côté en gardant la tige à sa place, sous l'élément.
        /// </summary>
        public void Shift(Vector2 offset)
        {
            float height = StemHeight + Mathf.Max(offset.y, 0f);
            var size = stem.rectTransform.sizeDelta;
            stem.rectTransform.sizeDelta = new Vector2(size.x, height);
            frame.anchoredPosition = new Vector2(offset.x, height);
        }

        /// <summary>
        /// Met à jour le texte, l'icône et les couleurs. Un état vide donne une étiquette grise ;
        /// un état inconnu est ignoré. Une étiquette qui apparaît ou change d'état
        /// s'anime après <paramref name="delay"/> secondes.
        /// </summary>
        public void Show(int number, string label, string state, Kind kind, float delay = 0f)
        {
            Palette palette;
            if (kind != Kind.Element) palette = Meter;
            else if (state == "bon") palette = Good;
            else if (state == "usage") palette = Worn;
            else if (state == "mauvais") palette = Bad;
            else if (string.IsNullOrEmpty(state)) palette = Unrated;
            else
            {
                Debug.LogWarning($"[PointMarker] État inconnu : \"{state}\".", this);
                return;
            }
            bool appearing = State == null;
            bool change = !appearing && State != (state ?? string.Empty);
            State = state ?? string.Empty;
            Number = number;
            haloColor = palette.TextColor;
            if (appearing || change)
            {
                animationStart = Time.time + Mathf.Max(delay, 0f);
                fromZero = appearing;
            }

            labelText.text = $"{number} · {label}";
            labelText.color = palette.TextColor;
            background.color = palette.Background;
            border.color = palette.Border;
            stem.color = palette.TextColor;

            icon.gameObject.SetActive(kind != Kind.Element);
            icon.sprite = kind == Kind.WaterMeter ? drop : bolt;
            icon.color = palette.TextColor;
        }

        /// <summary>
        /// Tourne l'étiquette vers la caméra et garde sa taille à l'écran (plus petite de loin),
        /// puis cale la zone de clic sur le cadre, à sa place après un éventuel décalage.
        /// </summary>
        private void LateUpdate()
        {
            if (cam == null) cam = Camera.main;
            if (cam == null) return;

            labelPanel.rotation = cam.transform.rotation;
            float distance = Mathf.Max(Vector3.Dot(labelPanel.position - cam.transform.position, cam.transform.forward), 0.01f);
            float visibleHeight = cam.orthographic
                ? cam.orthographicSize * 2f
                : 2f * distance * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float pop = AnimateAppearance();
            labelPanel.localScale = Vector3.one * (visibleHeight / Mathf.Max(Screen.height, 1) * PixelsPerUnit(distance) * pop);

            Rect zone = frame.rect;
            Vector2 center = (Vector2)frame.localPosition + zone.center;
            clickArea.center = new Vector3(center.x, center.y, 0f);
            clickArea.size = new Vector3(zone.width, zone.height, 1f);
        }

        /* ------------------------------- Apparition ------------------------------- */

        /// <summary>
        /// Avance l'animation d'apparition : renvoie le facteur de taille de l'étiquette (un pop
        /// avec un léger rebond) et fait grandir puis disparaître le halo autour du cadre.
        /// </summary>
        private float AnimateAppearance()
        {
            if (animationStart < 0f) return 1f;
            float t = Time.time - animationStart;
            if (t < 0f)
            {
                // En attente de son tour : une étiquette qui apparaît reste cachée.
                ShowHalo(false);
                return fromZero ? 0f : 1f;
            }

            float pop = 1f;
            if (t < popDuration)
            {
                float from = fromZero ? 0f : changeStart;
                pop = Mathf.LerpUnclamped(from, 1f, EaseOutBack(t / popDuration));
            }

            float u = haloDuration > 0f ? t / haloDuration : 1f;
            if (u < 1f)
            {
                ShowHalo(true);
                Rect zone = frame.rect;
                var rect = halo.rectTransform;
                rect.anchoredPosition = frame.anchoredPosition + zone.center;
                rect.sizeDelta = zone.size + Vector2.one * (haloGap * 2f * Mathf.Sqrt(u));
                var color = haloColor;
                color.a = haloOpacity * (1f - u) * (1f - u);
                halo.color = color;
            }
            else
            {
                ShowHalo(false);
            }

            if (t >= Mathf.Max(popDuration, haloDuration)) animationStart = -1f;
            return pop;
        }

        /// <summary>Le halo est créé à la première animation, derrière le cadre, avec son sprite arrondi.</summary>
        private void ShowHalo(bool visible)
        {
            if (halo == null)
            {
                if (!visible) return;
                var item = new GameObject("Halo", typeof(RectTransform), typeof(Image));
                item.transform.SetParent(labelPanel, false);
                item.transform.SetAsFirstSibling();
                halo = item.GetComponent<Image>();
                halo.sprite = border.sprite;
                halo.type = Image.Type.Sliced;
                halo.pixelsPerUnitMultiplier = border.pixelsPerUnitMultiplier;
                halo.material = border.material;
                halo.raycastTarget = false;
                halo.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            }
            if (halo.gameObject.activeSelf != visible) halo.gameObject.SetActive(visible);
        }

        /// <summary>Courbe « ease-out-back » : dépasse un peu la cible avant de s'y poser.</summary>
        private static float EaseOutBack(float u)
        {
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float v = u - 1f;
            return 1f + c3 * v * v * v + c1 * v * v;
        }
    }
}
