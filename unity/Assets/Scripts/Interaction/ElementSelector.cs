using AGL3D.Bridge;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AGL3D
{
    /// <summary>
    /// Clic sur un élément : il reste en surbrillance et Unity envoie <c>pointSelected</c>. Clic
    /// dans le vide : <c>deselected</c>. Les messages <c>select</c> et <c>init</c> de la page
    /// mettent la sélection à jour. Un clic qui a glissé ne compte pas, ni un clic pendant la
    /// pose d'un objet (<see cref="PlacementTool"/>).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(HoverHighlighter))]
    public class ElementSelector : MonoBehaviour
    {
        [Tooltip("Déplacement maximal de la souris entre l'appui et le relâchement, en pixels.")]
        [SerializeField] private float dragThreshold = 6f;

        private HoverHighlighter highlighter;
        private WebBridge bridge;
        private InspectableElement selected;

        private bool pressing;
        private Vector2 pressPosition;

        private void Awake()
        {
            highlighter = GetComponent<HoverHighlighter>();
        }

        private void Start()
        {
            bridge = WebBridge.Instance;
            if (bridge == null)
            {
                Debug.LogWarning("[ElementSelector] Aucun WebBridge dans la scène : select et init sont ignorés.", this);
                return;
            }
            bridge.SelectReceived += OnSelectReceived;
            bridge.InitReceived += OnInitReceived;
        }

        private void OnDestroy()
        {
            if (bridge == null) return;
            bridge.SelectReceived -= OnSelectReceived;
            bridge.InitReceived -= OnInitReceived;
        }

        private void Update()
        {
            var mouse = Mouse.current;
            if (mouse == null) return;
            // Pendant la pose, le clic appartient à PlacementTool.
            if (PlacementTool.IsPlacing)
            {
                pressing = false;
                return;
            }

            var button = mouse.leftButton;
            if (button.wasPressedThisFrame)
            {
                pressing = CanvasPointer.IsInside && !mouse.rightButton.isPressed;
                pressPosition = mouse.position.ReadValue();
            }

            if (!button.wasReleasedThisFrame || !pressing) return;
            pressing = false;

            Vector2 position = mouse.position.ReadValue();
            if ((position - pressPosition).sqrMagnitude > dragThreshold * dragThreshold) return;
            if (!CanvasPointer.IsInside) return;

            var element = highlighter.Raycast();
            if (element != null)
            {
                SetSelected(element);
                WebBridge.EmitPointSelected(element.Key, position);
            }
            else
            {
                SetSelected(null);
                WebBridge.EmitDeselected();
            }
        }

        private void OnSelectReceived(SelectPayload payload)
        {
            string key = payload?.key;
            if (string.IsNullOrEmpty(key))
            {
                SetSelected(null);
                return;
            }

            var element = InspectableElement.Find(key);
            if (element == null) Debug.LogWarning($"[ElementSelector] select : clé inconnue \"{key}\".", this);
            SetSelected(element);
        }

        private void OnInitReceived(InitPayload payload)
        {
            SetSelected(null);
        }

        private void SetSelected(InspectableElement element)
        {
            if (element == selected) return;
            if (selected != null) highlighter.HighlightFor(selected).SetSelected(false);
            selected = element;
            if (selected != null) highlighter.HighlightFor(selected).SetSelected(true);
        }
    }
}
