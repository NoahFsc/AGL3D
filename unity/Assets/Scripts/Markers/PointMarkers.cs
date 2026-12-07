using System.Collections.Generic;
using AGL3D.Bridge;
using UnityEngine;

namespace AGL3D
{
    /// <summary>
    /// Reçoit <c>setPoints</c> et tient une étiquette <see cref="PointMarker"/> par élément,
    /// numérotée dans l'ordre de la liste. Chaque image, les étiquettes qui se chevauchent sont
    /// écartées vers le haut et celles qui sortent de l'écran y reviennent. Après
    /// <c>focusRoom</c>, seules celles de la pièce restent affichées.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-10)]
    public class PointMarkers : MonoBehaviour
    {
        [Tooltip("Prefab de l'étiquette (Assets/Markers/PointMarker).")]
        [SerializeField] private PointMarker template;

        [Tooltip("Espace laissé entre deux étiquettes écartées, en unités de l'étiquette.")]
        [SerializeField] private float gap = 4f;
        [Tooltip("Marge gardée entre une étiquette et le bord de l'écran, en pixels CSS.")]
        [SerializeField] private float margin = 6f;
        [Tooltip("Délai entre deux étiquettes qui apparaissent en même temps, en secondes .")]
        [SerializeField] private float appearanceOffset = 0.06f;

        private readonly Dictionary<string, PointMarker> markers = new Dictionary<string, PointMarker>();
        private readonly List<Placement> toPlace = new List<Placement>();
        private readonly List<Rect> places = new List<Rect>();

        /// <summary>Une étiquette visible : son point d'ancrage à l'écran et ses pixels par unité.</summary>
        private struct Placement
        {
            public PointMarker Marker;
            public Vector2 Anchor;
            public float Scale;
        }
        private WebBridge bridge;
        /// <summary>Pièce dont on montre les étiquettes ; vide pour toutes.</summary>
        private string shownRoom = string.Empty;

        /// <summary>Le passage au rouge du mode Comparer écoute les mêmes messages.</summary>
        private void Awake()
        {
            if (!TryGetComponent<DamageOverlay>(out _)) gameObject.AddComponent<DamageOverlay>();
        }

        private void Start()
        {
            bridge = WebBridge.Instance;
            if (bridge == null) return;
            bridge.SetPointsReceived += OnSetPoints;
            bridge.FocusRoomReceived += OnFocusRoom;
            bridge.InitReceived += OnInit;
        }

        private void OnDestroy()
        {
            if (bridge == null) return;
            bridge.SetPointsReceived -= OnSetPoints;
            bridge.FocusRoomReceived -= OnFocusRoom;
            bridge.InitReceived -= OnInit;
        }

        private void OnFocusRoom(FocusRoomPayload payload)
        {
            shownRoom = payload.room == "overview" ? string.Empty : payload.room ?? string.Empty;
            ApplyRoom();
        }

        private void OnInit(InitPayload payload)
        {
            if (payload.mode != "accueil") return;
            shownRoom = string.Empty;
            ApplyRoom();
        }

        /// <summary>Montre les étiquettes de la pièce affichée (toutes si aucune) et masque les autres.</summary>
        private void ApplyRoom()
        {
            foreach (var entry in markers)
            {
                if (entry.Value != null) entry.Value.gameObject.SetActive(InRoom(entry.Key));
            }
        }

        private bool InRoom(string key)
        {
            return shownRoom.Length == 0 || key.StartsWith(shownRoom + ".");
        }

        private void OnSetPoints(SetPointsPayload payload)
        {
            var notes = new HashSet<string>();
            int number = 0;
            // Les nouvelles étiquettes apparaissent en cascade.
            float delay = 0f;
            foreach (var point in payload.points ?? System.Array.Empty<PointData>())
            {
                var element = InspectableElement.Find(point.key);
                if (element == null)
                {
                    Debug.LogWarning($"[PointMarkers] Élément inconnu : \"{point.key}\".", this);
                    continue;
                }
                // Sans étiquette (porte intérieure) : l'élément reste noté, sans repère.
                if (point.sansEtiquette) continue;
                bool isNew = false;
                if (!markers.TryGetValue(point.key, out var marker) || marker == null)
                {
                    marker = Create(element);
                    markers[point.key] = marker;
                    isNew = true;
                }
                marker.gameObject.SetActive(InRoom(point.key));
                number++;
                string label = string.IsNullOrEmpty(point.label) ? point.key : point.label;
                marker.Show(number, label, point.etat, KindOf(element), isNew ? delay : 0f);
                if (isNew) delay += appearanceOffset;
                notes.Add(point.key);
            }

            var toRemove = new List<string>();
            foreach (var entry in markers)
            {
                if (!notes.Contains(entry.Key)) toRemove.Add(entry.Key);
            }
            foreach (var key in toRemove)
            {
                var element = InspectableElement.Find(key);
                if (element != null) ShowLabel(element, true);
                if (markers[key] != null) Destroy(markers[key].gameObject);
                markers.Remove(key);
            }
        }

        private void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null || markers.Count == 0) return;

            toPlace.Clear();
            foreach (var marker in markers.Values)
            {
                if (marker == null || !marker.isActiveAndEnabled) continue;
                Vector3 screen = cam.WorldToScreenPoint(marker.transform.position);
                if (screen.z <= 0f) continue;
                float distance = Vector3.Dot(marker.transform.position - cam.transform.position, cam.transform.forward);
                toPlace.Add(new Placement
                {
                    Marker = marker,
                    Anchor = screen,
                    Scale = marker.PixelsPerUnit(Mathf.Max(distance, 0.01f)),
                });
            }

            // De bas en haut : une étiquette ne monte que pour éviter celles déjà placées sous elle.
            toPlace.Sort((a, b) => a.Anchor.y != b.Anchor.y ? a.Anchor.y.CompareTo(b.Anchor.y) : a.Marker.Number.CompareTo(b.Marker.Number));
            places.Clear();
            foreach (var p in toPlace) places.Add(Place(p));
        }

        /// <summary>Choisit la place du cadre à l'écran, l'applique à l'étiquette et la renvoie.</summary>
        private Rect Place(Placement p)
        {
            float k = p.Scale;
            Vector2 size = p.Marker.FrameSize * k;
            float xCenter = p.Anchor.x - size.x / 2f;
            float yRest = p.Anchor.y + p.Marker.StemHeight * k;

            // Rentre dans l'écran, sauf pour un élément loin hors champ, qui emporte son étiquette.
            float pixelMarge = margin * PointMarker.Density;
            float x = Mathf.Clamp(xCenter, pixelMarge, Screen.width - pixelMarge - size.x);
            float overflow = Mathf.Max(-p.Anchor.x, p.Anchor.x - Screen.width, 0f);
            float slack = Mathf.Max(size.x / 2f - 10f * k, 0f) + Mathf.Max(size.x - overflow, 0f);
            x = Mathf.Clamp(x, xCenter - slack, xCenter + slack);

            var zone = new Rect(x, yRest, size.x, size.y);
            float space = gap * k;
            // Chaque passage monte au-dessus d'au moins une étiquette : places.Count passages suffisent.
            for (int passage = 0; passage <= places.Count; passage++)
            {
                bool rising = false;
                foreach (var other in places)
                {
                    if (zone.xMin < other.xMax + space && other.xMin < zone.xMax + space
                        && zone.yMin < other.yMax + space && other.yMin < zone.yMax + space)
                    {
                        zone.y = other.yMax + space;
                        rising = true;
                    }
                }
                if (!rising) break;
            }

            p.Marker.Shift(new Vector2((zone.x - xCenter) / k, (zone.y - yRest) / k));
            return zone;
        }

        /// <summary>
        /// Les compteurs d'un logement construit se reconnaissent à la catégorie de leur type au
        /// catalogue, ceux de la démo à leur clé (salon.compteur-eau, salon.compteur-electricite).
        /// </summary>
        private static PointMarker.Kind KindOf(InspectableElement element)
        {
            if (element.TryGetComponent(out PlanObject planObject))
            {
                if (!planObject.IsMeter) return PointMarker.Kind.Element;
                return planObject.Unit == "kWh" ? PointMarker.Kind.ElectricityMeter : PointMarker.Kind.WaterMeter;
            }
            string key = element.Key;
            if (key.EndsWith(".compteur-eau")) return PointMarker.Kind.WaterMeter;
            if (key.EndsWith(".compteur-electricite")) return PointMarker.Kind.ElectricityMeter;
            return PointMarker.Kind.Element;
        }

        /// <summary>
        /// Pose l'étiquette au sommet de l'élément, en enfant, avec l'échelle inverse pour qu'un
        /// élément étiré ne la déforme pas.
        /// </summary>
        private PointMarker Create(InspectableElement element)
        {
            var marker = Instantiate(template, element.transform);
            marker.name = "Repere";
            Bounds limits = Limits(element);
            marker.transform.position = new Vector3(limits.center.x, limits.max.y, limits.center.z);
            marker.transform.localRotation = Quaternion.identity;
            Vector3 scale = element.transform.lossyScale;
            marker.transform.localScale = new Vector3(
                1f / Mathf.Max(scale.x, 0.0001f),
                1f / Mathf.Max(scale.y, 0.0001f),
                1f / Mathf.Max(scale.z, 0.0001f));
            ShowLabel(element, false);
            return marker;
        }

        private static void ShowLabel(InspectableElement element, bool visible)
        {
            var label = element.transform.Find("Label");
            if (label != null) label.gameObject.SetActive(visible);
        }

        private static Bounds Limits(InspectableElement element)
        {
            var collider = element.GetComponent<Collider>();
            if (collider != null) return collider.bounds;
            var rend = element.GetComponent<Renderer>();
            return rend != null ? rend.bounds : new Bounds(element.transform.position, Vector3.zero);
        }
    }
}
