using AGL3D.Bridge;
using UnityEngine;

namespace AGL3D.LotA
{
    /// <summary>
    /// Reçoit <c>controleLapin</c> (docs/contrat-messages.md) : donne la main au clavier sur
    /// le lapin et place la caméra juste derrière lui, à hauteur d'épaule, tournée vers ce
    /// qu'il voit. Avec <c>actif: false</c>, le lapin
    /// reprend sa balade et la caméra le lâche ; Vue la replace ensuite avec focusRoom.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(LapinBalade))]
    public class LapinPilotage : MonoBehaviour
    {
        [Tooltip("Distance de la caméra au point visé pendant le pilotage.")]
        [SerializeField] private float distance = 1.3f;
        [Tooltip("Inclinaison de la caméra, en degrés : faible pour voir ce que voit le lapin.")]
        [SerializeField] private float inclinaison = 30f;
        [Tooltip("Hauteur du point visé au-dessus du sol, vers la tête du lapin.")]
        [SerializeField] private float hauteurVisee = 0.35f;
        [Tooltip("Le point visé est devant le lapin, pour voir où il va.")]
        [SerializeField] private float avanceVisee = 0.5f;

        private LapinBalade balade;
        private CameraOrbit orbit;
        private WebBridge bridge;

        private void Awake()
        {
            balade = GetComponent<LapinBalade>();
        }

        private void Start()
        {
            orbit = FindAnyObjectByType<CameraOrbit>();
            bridge = WebBridge.Instance;
            if (bridge != null) bridge.ControleLapinReceived += OnControle;
        }

        private void OnDestroy()
        {
            if (bridge != null) bridge.ControleLapinReceived -= OnControle;
        }

        private void OnControle(ControleLapinPayload payload)
        {
            Controler(payload.actif);
        }

        /// <summary>Prend ou rend le contrôle du lapin.</summary>
        public void Controler(bool actif)
        {
            balade.Piloter(actif);
            if (orbit == null) return;
            if (actif) orbit.Suivre(transform, distance, inclinaison, hauteurVisee, avanceVisee);
            else orbit.ArreterSuivi();
        }
    }
}
