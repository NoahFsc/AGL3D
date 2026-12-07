using System.Collections.Generic;
using AGL3D.Bridge;
using UnityEngine;

namespace AGL3D
{
    /// <summary>
    /// Mode Comparer : les éléments marqués <c>degrade</c> passent au rouge l'un après l'autre,
    /// sous un voile transparent posé sur leur maillage. Le voile n'a pas de collider et
    /// s'ajoute à la surbrillance du survol sans la masquer.
    /// </summary>
    [DisallowMultipleComponent]
    public class DamageOverlay : MonoBehaviour
    {
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [SerializeField] private Color red = new Color(0.87f, 0.2f, 0.22f);
        [Tooltip("Opacité du voile une fois l'élément passé au rouge.")]
        [SerializeField, Range(0f, 1f)] private float opacity = 0.85f;
        [Tooltip("Durée du passage au rouge d'un élément, en secondes.")]
        [SerializeField] private float duration = 1.2f;
        [Tooltip("Délai entre deux éléments qui passent au rouge, en secondes.")]
        [SerializeField] private float offset = 0.35f;
        [Tooltip("Durée de l'effacement du voile, en secondes.")]
        [SerializeField] private float fadeOutDuration = 0.3f;

        /// <summary>Voile d'un élément : ses renderers et l'avancement de son fondu.</summary>
        private class Overlay
        {
            public readonly List<Renderer> Renderers = new List<Renderer>();
            /// <summary>De 0 (invisible) à 1 (rouge complet).</summary>
            public float Value;
            public bool Red;
            /// <summary>Instant (Time.time) où le passage au rouge commence.</summary>
            public float StartTime;
        }

        private readonly Dictionary<string, Overlay> overlays = new Dictionary<string, Overlay>();
        private readonly List<string> toRemove = new List<string>();
        private MaterialPropertyBlock block;
        private Material material;
        private WebBridge bridge;

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            material = Resources.Load<Material>("DamageOverlay");
            if (material == null) Debug.LogWarning("[DamageOverlay] Matériau DamageOverlay introuvable.", this);
        }

        private void Start()
        {
            bridge = WebBridge.Instance;
            if (bridge == null) return;
            bridge.InitReceived += OnInit;
            bridge.SetPointsReceived += OnSetPoints;
        }

        private void OnDestroy()
        {
            if (bridge == null) return;
            bridge.InitReceived -= OnInit;
            bridge.SetPointsReceived -= OnSetPoints;
        }

        /// <summary>Un changement de mode efface les voiles ; Comparer les relance avec setPoints.</summary>
        private void OnInit(InitPayload payload)
        {
            foreach (var overlay in overlays.Values) overlay.Red = false;
            enabled = true;
        }

        private void OnSetPoints(SetPointsPayload payload)
        {
            var damagedKeys = new HashSet<string>();
            float start = Time.time;
            foreach (var point in payload.points ?? System.Array.Empty<PointData>())
            {
                if (point == null || !point.degrade || string.IsNullOrEmpty(point.key)) continue;
                damagedKeys.Add(point.key);

                // Un élément reconstruit (logement construit) a perdu son ancien voile.
                if (!overlays.TryGetValue(point.key, out var overlay) || overlay.Renderers.TrueForAll(r => r == null))
                {
                    var element = InspectableElement.Find(point.key);
                    if (element == null || material == null) continue;
                    overlay = Create(element);
                    overlays[point.key] = overlay;
                }
                if (overlay.Red) continue;
                // Les nouveaux éléments dégradés passent au rouge l'un après l'autre.
                overlay.Red = true;
                overlay.StartTime = start;
                start += offset;
            }

            foreach (var entry in overlays)
            {
                if (!damagedKeys.Contains(entry.Key)) entry.Value.Red = false;
            }
            enabled = true;
        }

        /// <summary>Double chaque maillage de l'élément d'un voile, enfant de ce maillage.</summary>
        private Overlay Create(InspectableElement element)
        {
            var overlay = new Overlay();
            foreach (var filter in element.GetComponentsInChildren<MeshFilter>())
            {
                // Pas de voile sur l'étiquette ni sur un voile déjà posé.
                if (filter.GetComponentInParent<PointMarker>() != null) continue;
                if (filter.name == "Voile" || filter.sharedMesh == null) continue;

                var item = new GameObject("Voile", typeof(MeshFilter), typeof(MeshRenderer));
                item.transform.SetParent(filter.transform, false);
                item.GetComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var rend = item.GetComponent<MeshRenderer>();
                rend.sharedMaterial = material;
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rend.receiveShadows = false;
                rend.enabled = false;
                overlay.Renderers.Add(rend);
            }
            return overlay;
        }

        private void Update()
        {
            bool running = false;
            toRemove.Clear();
            foreach (var entry in overlays)
            {
                var overlay = entry.Value;
                if (overlay.Red)
                {
                    if (Time.time < overlay.StartTime) { running = true; continue; }
                    overlay.Value = Mathf.MoveTowards(overlay.Value, 1f, Time.deltaTime / Mathf.Max(duration, 0.01f));
                }
                else
                {
                    overlay.Value = Mathf.MoveTowards(overlay.Value, 0f, Time.deltaTime / Mathf.Max(fadeOutDuration, 0.01f));
                }
                ApplyState(overlay);
                if (overlay.Red ? overlay.Value < 1f : overlay.Value > 0f) running = true;
                if (!overlay.Red && overlay.Value <= 0f) toRemove.Add(entry.Key);
            }

            foreach (var key in toRemove)
            {
                foreach (var rend in overlays[key].Renderers)
                {
                    if (rend != null) Destroy(rend.gameObject);
                }
                overlays.Remove(key);
            }
            // Plus rien à animer jusqu'au prochain message.
            if (!running) enabled = false;
        }

        private void ApplyState(Overlay overlay)
        {
            var color = red;
            color.a = opacity * Mathf.SmoothStep(0f, 1f, overlay.Value);
            foreach (var rend in overlay.Renderers)
            {
                if (rend == null) continue;
                rend.enabled = color.a > 0f;
                rend.GetPropertyBlock(block);
                block.SetColor(ColorId, color);
                rend.SetPropertyBlock(block);
            }
        }
    }
}
