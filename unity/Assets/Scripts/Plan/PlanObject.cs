using UnityEngine;

namespace AGL3D
{
    /// <summary>
    /// Objet posé dans un logement construit, à côté de son <see cref="Bridge.InspectableElement"/> :
    /// garde son type au catalogue, d'où <see cref="PointMarkers"/> reconnaît les compteurs.
    /// </summary>
    [DisallowMultipleComponent]
    public class PlanObject : MonoBehaviour
    {
        public PlanCatalog.Entry Entry { get; private set; }

        public string Type => Entry?.id ?? string.Empty;
        public bool IsMeter => Entry != null && Entry.category == "compteur";
        public string Unit => Entry?.unit ?? string.Empty;

        public void Initialize(PlanCatalog.Entry entry)
        {
            Entry = entry;
        }
    }
}
