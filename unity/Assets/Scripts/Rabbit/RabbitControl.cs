using AGL3D.Bridge;
using UnityEngine;

namespace AGL3D
{
    /// <summary>
    /// Reçoit <c>controleLapin</c> : donne la main au clavier sur le lapin, caméra juste derrière
    /// lui. À la fin, le lapin reprend sa balade.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RabbitWander))]
    public class RabbitControl : MonoBehaviour
    {
        [Tooltip("Distance de la caméra au point visé pendant le pilotage.")]
        [SerializeField] private float distance = 1.3f;
        [Tooltip("Inclinaison de la caméra, en degrés : faible pour voir ce que voit le lapin.")]
        [SerializeField] private float tilt = 30f;
        [Tooltip("Hauteur du point visé au-dessus du sol, vers la tête du lapin.")]
        [SerializeField] private float aimHeight = 0.35f;
        [Tooltip("Le point visé est devant le lapin, pour voir où il va.")]
        [SerializeField] private float aimAhead = 0.5f;

        private RabbitWander wander;
        private CameraOrbit orbit;
        private WebBridge bridge;

        private void Awake()
        {
            wander = GetComponent<RabbitWander>();
        }

        private void Start()
        {
            orbit = FindAnyObjectByType<CameraOrbit>();
            bridge = WebBridge.Instance;
            if (bridge != null) bridge.RabbitControlReceived += OnRabbitControl;
        }

        private void OnDestroy()
        {
            if (bridge != null) bridge.RabbitControlReceived -= OnRabbitControl;
        }

        private void OnRabbitControl(RabbitControlPayload payload)
        {
            SetControl(payload.actif);
        }

        /// <summary>Prend ou rend le contrôle du lapin.</summary>
        public void SetControl(bool active)
        {
            wander.SetDriven(active);
            if (orbit == null) return;
            if (active) orbit.Follow(transform, distance, tilt, aimHeight, aimAhead);
            else orbit.StopFollowing();
        }
    }
}
