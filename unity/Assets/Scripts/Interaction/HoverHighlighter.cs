using AGL3D.Bridge;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AGL3D
{
    /// <summary>
    /// Illumine l'élément sous le pointeur, dans une couleur distincte des couleurs d'état. Le
    /// survol reste dans Unity : aucun message n'est envoyé.
    /// </summary>
    [DisallowMultipleComponent]
    public class HoverHighlighter : MonoBehaviour
    {
        [Tooltip("Couleur réservée au survol, distincte des couleurs d'état.")]
        [SerializeField] private Color hoverColor = new Color(0.25f, 0.62f, 1f);

        [Tooltip("Part de la couleur de survol mélangée à la couleur de l'élément survolé.")]
        [Range(0f, 1f)]
        [SerializeField] private float strength = 0.6f;

        [Tooltip("Part de la couleur de survol mélangée à la couleur de l'élément sélectionné.")]
        [Range(0f, 1f)]
        [SerializeField] private float selectedStrength = 0.85f;

        [Tooltip("Durée du fondu, en secondes.")]
        [SerializeField] private float fadeDuration = 0.12f;

        [Tooltip("Distance maximale du rayon depuis la caméra.")]
        [SerializeField] private float maxDistance = 200f;

        [SerializeField] private LayerMask layers = Physics.DefaultRaycastLayers;

        private InspectableElement current;

        private void Update()
        {
            SetCurrent(FindHovered());
        }

        private void OnDisable()
        {
            SetCurrent(null);
        }

        /// <summary>Teinte de l'élément, créée au premier besoin. Partagée avec <see cref="ElementSelector"/>.</summary>
        public ElementHighlight HighlightFor(InspectableElement element)
        {
            if (element == null) return null;
            if (element.TryGetComponent(out ElementHighlight highlight)) return highlight;
            highlight = element.gameObject.AddComponent<ElementHighlight>();
            highlight.Configure(hoverColor, strength, selectedStrength, fadeDuration);
            return highlight;
        }

        /// <summary>Élément sous le pointeur, ou null.</summary>
        public InspectableElement Raycast()
        {
            var mouse = Mouse.current;
            var cam = Camera.main;
            if (mouse == null || cam == null || !CanvasPointer.IsInside) return null;

            Vector2 position = mouse.position.ReadValue();
            if (!cam.pixelRect.Contains(position)) return null;

            var ray = cam.ScreenPointToRay(position);
            if (!Physics.Raycast(ray, out var hit, maxDistance, layers, QueryTriggerInteraction.Ignore)) return null;
            var element = hit.collider.GetComponentInParent<InspectableElement>();
            return element != null && element.isActiveAndEnabled ? element : null;
        }

        private InspectableElement FindHovered()
        {
            var mouse = Mouse.current;
            // Pas de survol pendant la rotation de la caméra au clic droit, ni pendant la pose d'un objet.
            if (mouse == null || mouse.rightButton.isPressed || PlacementTool.IsPlacing) return null;
            return Raycast();
        }

        private void SetCurrent(InspectableElement element)
        {
            if (element == current) return;
            if (current != null) HighlightFor(current).SetHovered(false);
            current = element;
            if (current != null) HighlightFor(current).SetHovered(true);
        }
    }
}
