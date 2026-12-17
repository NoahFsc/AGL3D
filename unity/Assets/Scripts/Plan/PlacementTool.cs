using System.Collections.Generic;
using AGL3D.Bridge;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AGL3D
{
    /// <summary>
    /// Pose d'un objet du catalogue dans un logement construit (<c>startPlacing</c>). Un aperçu
    /// suit la souris sur le sol, aligné sur une grille, vert dans une pièce et rouge ailleurs ou
    /// s'il chevauche un objet déjà posé.
    /// Un objet libre tourne d'un quart de tour avec R ; un objet mural se colle au mur le plus
    /// proche, dos au mur. Clic gauche dans une pièce : <c>placed</c> ; Échap :
    /// <c>placingCancelled</c> ; <c>stopPlacing</c> annule sans réponse. Pendant la pose, le
    /// survol et la sélection des éléments sont coupés (<see cref="IsPlacing"/>).
    /// </summary>
    [DisallowMultipleComponent]
    public class PlacementTool : MonoBehaviour
    {
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        [Tooltip("Pas de la grille d'alignement, en mètres.")]
        [SerializeField] private float grid = 0.1f;
        [Tooltip("Déplacement maximal de la souris entre l'appui et le relâchement, en pixels.")]
        [SerializeField] private float dragThreshold = 6f;
        [SerializeField] private Color validColor = new Color(0.2f, 0.78f, 0.35f, 0.55f);
        [SerializeField] private Color invalidColor = new Color(0.9f, 0.22f, 0.2f, 0.55f);

        /// <summary>
        /// Vrai pendant une pose : <see cref="HoverHighlighter"/> et <see cref="ElementSelector"/>
        /// se taisent.
        /// </summary>
        public static bool IsPlacing { get; private set; }

        private WebBridge bridge;
        private PlanBuilder builder;
        private PlanCatalog.Entry entry;
        private string movingKey;
        private GameObject ghost;
        private readonly List<Renderer> veils = new List<Renderer>();
        private MaterialPropertyBlock block;
        private Material veilMaterial;
        private Bounds limits;

        /// <summary>Rotation choisie avec R (objet libre).</summary>
        private float rotation;
        // Dernière position calculée, dans le repère du logement.
        private Vector3 anchor;
        private float anchorRotation;
        private PlanBuilder.Room anchorRoom;
        private bool hasAnchor;
        /// <summary>Dans une pièce et sans chevaucher un autre objet : le clic pose.</summary>
        private bool anchorValid;

        private bool pressing;
        private Vector2 pressPosition;

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            veilMaterial = Resources.Load<Material>("DamageOverlay");
        }

        private void Start()
        {
            builder = PlanBuilder.Instance;
            bridge = WebBridge.Instance;
            if (bridge == null) return;
            bridge.StartPlacingReceived += OnStartPlacing;
            bridge.StopPlacingReceived += OnStopPlacing;
            bridge.InitReceived += OnInit;
            bridge.LoadPlanReceived += OnLoadPlan;
        }

        private void OnDestroy()
        {
            End(false);
            if (bridge == null) return;
            bridge.StartPlacingReceived -= OnStartPlacing;
            bridge.StopPlacingReceived -= OnStopPlacing;
            bridge.InitReceived -= OnInit;
            bridge.LoadPlanReceived -= OnLoadPlan;
        }

        private void OnStartPlacing(StartPlacingPayload payload) => Begin(payload.type, payload.key);

        private void OnStopPlacing(StopPlacingPayload payload) => End(false);

        private void OnInit(InitPayload payload) => End(false);

        /// <summary>Retour à la démo : plus rien à poser.</summary>
        private void OnLoadPlan(LoadPlanPayload payload)
        {
            if (payload == null || payload.demo) End(false);
        }

        /// <summary>Lance la pose d'un objet de ce type ; <paramref name="key"/> non vide : déplacement.</summary>
        public void Begin(string type, string key)
        {
            End(false);
            if (builder == null) builder = PlanBuilder.Instance;
            if (builder == null || !builder.ShowingPlan || builder.Root == null)
            {
                Debug.LogWarning("[PlacementTool] startPlacing sans logement construit affiché.", this);
                return;
            }
            entry = builder.Catalog != null ? builder.Catalog.Find(type) : null;
            if (entry == null)
            {
                Debug.LogWarning($"[PlacementTool] Type inconnu : \"{type}\".", this);
                return;
            }

            movingKey = key ?? string.Empty;
            var existing = builder.ObjectData(movingKey);
            rotation = existing != null ? Mathf.Repeat(existing.rotation, 360f) : 0f;
            if (movingKey.Length > 0) builder.SetHidden(movingKey);

            ghost = PlanModels.CreateGhost(entry, null);
            limits = PlanModels.LimitsOf(entry);
            AddVeils();
            ghost.SetActive(false);
            hasAnchor = false;
            anchorValid = false;
            pressing = false;
            IsPlacing = true;
        }

        /// <summary>
        /// Arrête la pose. L'objet déplacé réapparaît, à sa nouvelle place si
        /// <paramref name="placed"/>.
        /// </summary>
        private void End(bool placed)
        {
            if (ghost != null)
            {
                ghost.SetActive(false);
                Destroy(ghost);
            }
            ghost = null;
            veils.Clear();
            if (builder != null && !string.IsNullOrEmpty(movingKey))
            {
                if (placed) builder.SetHidden(null, (anchor.x, anchor.z, anchorRotation));
                else builder.SetHidden(null);
            }
            movingKey = null;
            entry = null;
            IsPlacing = false;
        }

        private void Update()
        {
            if (!IsPlacing) return;
            if (builder == null || builder.Root == null || ghost == null)
            {
                End(false);
                return;
            }

            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.escapeKey.wasPressedThisFrame)
                {
                    End(false);
                    WebBridge.Emit("placingCancelled", new PlacingCancelledPayload());
                    return;
                }
                if (keyboard.rKey.wasPressedThisFrame && !entry.wallMounted)
                    rotation = Mathf.Repeat(rotation + 90f, 360f);
            }

            var mouse = Mouse.current;
            if (mouse == null) return;
            if (TryPointer(mouse.position.ReadValue(), out var point)) UpdateAnchor(point);
            ApplyGhost();
            HandleClick(mouse);
        }

        /// <summary>Point du sol (y = 0 du logement) sous la souris, dans le repère du logement.</summary>
        private bool TryPointer(Vector2 screen, out Vector3 point)
        {
            point = default;
            var cam = Camera.main;
            if (cam == null || !cam.pixelRect.Contains(screen)) return false;
            var ray = cam.ScreenPointToRay(screen);
            var root = builder.Root;
            var origin = root.InverseTransformPoint(ray.origin);
            var direction = root.InverseTransformDirection(ray.direction);
            if (direction.y > -1e-4f) return false;
            point = origin + direction * (-origin.y / direction.y);
            return true;
        }

        /// <summary>
        /// Place l'aperçu au point du sol donné (repère du logement), comme sous la souris, et
        /// renvoie vrai si un clic y poserait l'objet.
        /// </summary>
        public bool EvaluateAt(Vector3 point)
        {
            if (!IsPlacing) return false;
            UpdateAnchor(point);
            ApplyGhost();
            return anchorValid;
        }

        /// <summary>Aligne le point sur la grille, dans la pièce sous la souris ou contre son mur.</summary>
        private void UpdateAnchor(Vector3 point)
        {
            ComputeAnchor(point);
            anchorValid = anchorRoom != null
                && !builder.Overlaps(entry, anchor.x, anchor.z, anchorRotation, movingKey);
        }

        private void ComputeAnchor(Vector3 point)
        {
            var room = builder.RoomAt(point);
            anchorRoom = room;
            hasAnchor = true;
            var snapped = new Vector3(Snap(point.x), 0f, Snap(point.z));

            if (room == null)
            {
                anchor = snapped;
                anchorRotation = entry.wallMounted ? anchorRotation : rotation;
                return;
            }

            if (!entry.wallMounted)
            {
                // L'emprise tournée reste dans la pièce quand elle y tient.
                bool sideways = Mathf.Approximately(Mathf.Repeat(rotation, 180f), 90f);
                float halfX = (sideways ? limits.size.z : limits.size.x) / 2f;
                float halfZ = (sideways ? limits.size.x : limits.size.z) / 2f;
                anchor = new Vector3(Fit(snapped.x, room.XMin, room.XMax, halfX), 0f,
                    Fit(snapped.z, room.ZMin, room.ZMax, halfZ));
                anchorRotation = rotation;
                return;
            }

            // Mur intérieur le plus proche : nord 180°, est 270°, sud 0°, ouest 90°.
            float half = limits.size.x / 2f;
            float toNorth = room.ZMax - point.z, toSouth = point.z - room.ZMin;
            float toEast = room.XMax - point.x, toWest = point.x - room.XMin;
            float nearest = Mathf.Min(Mathf.Min(toNorth, toSouth), Mathf.Min(toEast, toWest));
            if (nearest == toNorth)
            {
                anchor = new Vector3(Fit(snapped.x, room.XMin, room.XMax, half), 0f, room.ZMax);
                anchorRotation = 180f;
            }
            else if (nearest == toSouth)
            {
                anchor = new Vector3(Fit(snapped.x, room.XMin, room.XMax, half), 0f, room.ZMin);
                anchorRotation = 0f;
            }
            else if (nearest == toEast)
            {
                anchor = new Vector3(room.XMax, 0f, Fit(snapped.z, room.ZMin, room.ZMax, half));
                anchorRotation = 270f;
            }
            else
            {
                anchor = new Vector3(room.XMin, 0f, Fit(snapped.z, room.ZMin, room.ZMax, half));
                anchorRotation = 90f;
            }
        }

        private float Snap(float value)
        {
            return grid > 0f ? Mathf.Round(value / grid) * grid : value;
        }

        /// <summary>Garde [value - half, value + half] entre min et max, ou centre si l'objet est trop grand.</summary>
        private static float Fit(float value, float min, float max, float half)
        {
            if (max - min <= 2f * half) return (min + max) / 2f;
            return Mathf.Clamp(value, min + half, max - half);
        }

        private void ApplyGhost()
        {
            if (!hasAnchor)
            {
                ghost.SetActive(false);
                return;
            }
            var root = builder.Root;
            ghost.transform.SetPositionAndRotation(root.TransformPoint(anchor),
                root.rotation * Quaternion.Euler(0f, anchorRotation, 0f));
            ghost.SetActive(true);
            var color = anchorValid ? validColor : invalidColor;
            foreach (var rend in veils)
            {
                if (rend == null) continue;
                rend.GetPropertyBlock(block);
                block.SetColor(ColorId, color);
                rend.SetPropertyBlock(block);
            }
        }

        /// <summary>
        /// Clic gauche sans glisser, sur le canvas, hors rotation de la caméra : pose l'objet si la
        /// souris est dans une pièce.
        /// </summary>
        private void HandleClick(Mouse mouse)
        {
            if (mouse.leftButton.wasPressedThisFrame)
            {
                pressing = CanvasPointer.IsInside && !mouse.rightButton.isPressed;
                pressPosition = mouse.position.ReadValue();
            }
            if (!mouse.leftButton.wasReleasedThisFrame || !pressing) return;
            pressing = false;

            Vector2 position = mouse.position.ReadValue();
            if ((position - pressPosition).sqrMagnitude > dragThreshold * dragThreshold) return;
            if (!CanvasPointer.IsInside || mouse.rightButton.isPressed) return;
            if (!hasAnchor || !anchorValid) return;

            var payload = new PlacedPayload
            {
                key = movingKey ?? string.Empty,
                type = entry.id,
                room = anchorRoom.Data.key,
                x = Round(anchor.x),
                z = Round(anchor.z),
                rotation = Mathf.Repeat(Mathf.Round(anchorRotation), 360f),
            };
            End(true);
            WebBridge.Emit("placed", payload);
        }

        private static float Round(float value) => Mathf.Round(value * 1000f) / 1000f;

        /// <summary>Double chaque maillage de l'aperçu d'un voile coloré, comme en mode Comparer.</summary>
        private void AddVeils()
        {
            veils.Clear();
            if (veilMaterial == null) return;
            foreach (var filter in ghost.GetComponentsInChildren<MeshFilter>(true))
            {
                if (filter.sharedMesh == null) continue;
                var item = new GameObject("Voile", typeof(MeshFilter), typeof(MeshRenderer));
                item.transform.SetParent(filter.transform, false);
                item.GetComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                var rend = item.GetComponent<MeshRenderer>();
                var materials = new Material[Mathf.Max(1, filter.sharedMesh.subMeshCount)];
                for (int i = 0; i < materials.Length; i++) materials[i] = veilMaterial;
                rend.sharedMaterials = materials;
                rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                rend.receiveShadows = false;
                veils.Add(rend);
            }
        }
    }
}
