using System.Collections.Generic;
using AGL3D.Bridge;
using UnityEngine;

namespace AGL3D
{
    /// <summary>
    /// Teinte un élément dans la couleur du survol, plus fort quand il est sélectionné, avec un
    /// court fondu. Passe par un MaterialPropertyBlock : les matériaux partagés restent intacts.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(InspectableElement))]
    public class ElementHighlight : MonoBehaviour
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private struct Target
        {
            public Renderer Renderer;
            public int PropertyId;
            public Color BaseColor;
        }

        private readonly List<Target> targets = new List<Target>();
        private MaterialPropertyBlock block;

        private Color color;
        private float hoverStrength;
        private float selectedStrength;
        private float fadeDuration;
        private float amount;
        private bool hovered;
        private bool selected;

        private float Goal => selected ? selectedStrength : hovered ? hoverStrength : 0f;

        public void Configure(Color highlightColor, float hover, float selection, float fade)
        {
            color = highlightColor;
            hoverStrength = hover;
            selectedStrength = selection;
            fadeDuration = fade;
        }

        public void SetHovered(bool value)
        {
            hovered = value;
            enabled = true;
        }

        public void SetSelected(bool value)
        {
            selected = value;
            enabled = true;
        }

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            var renderers = GetComponents<Renderer>();
            if (renderers.Length == 0) renderers = GetComponentsInChildren<Renderer>();

            foreach (var r in renderers)
            {
                if (r.GetComponent<TextMesh>() != null) continue;
                var material = r.sharedMaterial;
                if (material == null) continue;
                int id = material.HasProperty(BaseColorId) ? BaseColorId
                    : material.HasProperty(ColorId) ? ColorId
                    : -1;
                if (id < 0) continue;
                targets.Add(new Target { Renderer = r, PropertyId = id, BaseColor = material.GetColor(id) });
            }
            enabled = false;
        }

        private void Update()
        {
            float goal = Goal;
            amount = fadeDuration > 0f
                ? Mathf.MoveTowards(amount, goal, Time.unscaledDeltaTime / fadeDuration)
                : goal;
            Apply();
            if (Mathf.Approximately(amount, goal)) enabled = false;
        }

        private void OnDisable()
        {
            // Désactivé en plein fondu : on applique directement l'état visé.
            if (!Mathf.Approximately(amount, Goal))
            {
                amount = Goal;
                Apply();
            }
        }

        private void Apply()
        {
            foreach (var t in targets)
            {
                if (t.Renderer == null) continue;
                t.Renderer.GetPropertyBlock(block);
                block.SetColor(t.PropertyId, Color.Lerp(t.BaseColor, color, amount));
                t.Renderer.SetPropertyBlock(block);
            }
        }
    }
}
