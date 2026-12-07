using AGL3D.Bridge;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AGL3D
{
    /// <summary>
    /// Fait tourner lentement la maquette sur l'accueil, jusqu'à la première interaction. Elle
    /// revient en place quand le mode change, et d'un coup avant un déplacement de caméra : d'où
    /// l'ordre d'exécution, qui l'abonne avant <see cref="RoomFocus"/> et <see cref="ElementFocus"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-100)]
    public class HomeTurntable : MonoBehaviour
    {
        [Tooltip("Maquette à faire tourner (prefab Appartement).")]
        [SerializeField] private Transform model;
        [Tooltip("Vitesse de rotation en mode accueil, en degrés par seconde.")]
        [SerializeField] private float speed = 8f;
        [Tooltip("Durée du retour à la position de départ quand le mode change, en secondes.")]
        [SerializeField] private float returnDuration = 1f;

        private WebBridge bridge;
        private Vector3 pivot;
        private Vector3 startPosition;
        private Quaternion startRotation;
        private float angle;
        private bool atHome;
        private bool returning;
        private float returnStartAngle;
        private float returnTime;

        private bool started;

        private void Start()
        {
            if (model == null)
            {
                Debug.LogWarning("[HomeTurntable] Aucune maquette assignée.", this);
                enabled = false;
                return;
            }
            CaptureModel();
            started = true;

            bridge = WebBridge.Instance;
            if (bridge == null) return;
            bridge.InitReceived += OnInitReceived;
            bridge.FocusRoomReceived += OnFocusRoom;
            bridge.FocusElementReceived += OnFocusElement;
        }

        private void OnDestroy()
        {
            if (bridge == null) return;
            bridge.InitReceived -= OnInitReceived;
            bridge.FocusRoomReceived -= OnFocusRoom;
            bridge.FocusElementReceived -= OnFocusElement;
        }

        private void OnInitReceived(InitPayload payload) => SetMode(payload.mode);

        /// <summary>
        /// Change de maquette (démo ou logement construit) ou relit la même après un changement
        /// de contenu. L'ancienne revient en place ; la rotation d'accueil continue sur la nouvelle.
        /// </summary>
        public void SetModel(Transform newModel)
        {
            if (started && model != null)
            {
                angle = 0f;
                returning = false;
                ApplyState();
            }
            model = newModel;
            if (!started || model == null) return;
            CaptureModel();
            enabled = true;
        }

        private void CaptureModel()
        {
            startPosition = model.position;
            startRotation = model.rotation;
            pivot = ModelCenter();
        }

        private void OnFocusRoom(FocusRoomPayload payload) => ResetPose();

        private void OnFocusElement(FocusElementPayload payload) => ResetPose();

        /// <summary>Lance la rotation en mode accueil ; ailleurs, ramène en douceur une maquette qui tourne.</summary>
        public void SetMode(string mode)
        {
            if (mode == "accueil")
            {
                atHome = true;
                returning = false;
                return;
            }
            if (!atHome) return;
            atHome = false;
            returning = true;
            returnStartAngle = Mathf.DeltaAngle(0f, angle);
            returnTime = 0f;
        }

        private void Update()
        {
            if (atHome)
            {
                if (Interaction())
                {
                    atHome = false;
                    return;
                }
                angle = Mathf.Repeat(angle + speed * Time.deltaTime, 360f);
                ApplyState();
            }
            else if (returning)
            {
                returnTime += Time.deltaTime;
                float t = returnDuration > 0f ? Mathf.Clamp01(returnTime / returnDuration) : 1f;
                angle = Mathf.Lerp(returnStartAngle, 0f, Mathf.SmoothStep(0f, 1f, t));
                ApplyState();
                if (t >= 1f) returning = false;
            }
        }

        /// <summary>Vrai si l'utilisateur clique, tourne la vue ou zoome sur la 3D. Le survol ne compte pas.</summary>
        private static bool Interaction()
        {
            var mouse = Mouse.current;
            if (mouse == null || !CanvasPointer.IsInside) return false;
            return mouse.leftButton.wasPressedThisFrame
                || mouse.rightButton.wasPressedThisFrame
                || mouse.middleButton.wasPressedThisFrame
                || mouse.scroll.ReadValue().y != 0f;
        }

        /// <summary>Remet la maquette à sa position de départ d'un coup et arrête toute rotation.</summary>
        private void ResetPose()
        {
            atHome = false;
            returning = false;
            angle = 0f;
            ApplyState();
        }

        /// <summary>Tourne la maquette de <see cref="angle"/> autour de l'axe vertical de son centre.</summary>
        private void ApplyState()
        {
            if (model == null) return;
            Quaternion rotation = Quaternion.AngleAxis(angle, Vector3.up);
            model.SetPositionAndRotation(
                pivot + rotation * (startPosition - pivot),
                rotation * startRotation);
            Physics.SyncTransforms();
        }

        /// <summary>Centre des rendus de la maquette, pour qu'elle tourne sur elle-même.</summary>
        private Vector3 ModelCenter()
        {
            var rends = model.GetComponentsInChildren<Renderer>();
            if (rends.Length == 0) return model.position;
            Bounds limits = rends[0].bounds;
            foreach (var rend in rends) limits.Encapsulate(rend.bounds);
            return limits.center;
        }
    }
}
