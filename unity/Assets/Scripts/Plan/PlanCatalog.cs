using System;
using System.Collections.Generic;
using System.Linq;
using AGL3D.Bridge;
using UnityEngine;
using UnityEngine.Serialization;

namespace AGL3D
{
    /// <summary>
    /// Catalogue des objets que l'on pose dans un logement construit (docs/constructeur.md).
    /// Rempli par le menu AGL3D > Constructeur, envoyé à la page dans <c>ready</c>.
    /// </summary>
    [CreateAssetMenu(fileName = "Catalogue", menuName = "AGL3D/Catalogue du constructeur")]
    public class PlanCatalog : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            [Tooltip("Id en kebab-case, ex. lit. Type des objets du plan.")]
            public string id;
            public string label;
            [Tooltip("Catégorie d'élément : ouvrant, compteur, rangement, equipement, mobilier…")]
            public string category;
            [Tooltip("Unité de l'index, compteurs seulement (m³, kWh).")]
            public string unit;
            [Tooltip("Objet posé dos à un mur, tourné par Unity selon le mur.")]
            public bool wallMounted;
            [Tooltip("Objet centré dans l'épaisseur du mur (porte, fenêtre) plutôt que posé contre lui.")]
            public bool throughWall;
            [Tooltip("Prefab de Assets/Elements : x le long du mur, y vers le haut, z vers la pièce.")]
            public GameObject prefab;
        }

        /// <summary>Calepinage d'un revêtement de sol, à l'échelle des sols de la démo.</summary>
        public enum Pattern
        {
            /// <summary>Un seul matériau (sol uni, peinture).</summary>
            Plain,
            /// <summary>Lames de 14 cm le long de z, comme le salon.</summary>
            LivingRoomPlanks,
            /// <summary>Lames de 12 cm le long de x, comme la chambre.</summary>
            BedroomPlanks,
            /// <summary>Carreaux de 30 cm en damier sur un fond de joint, comme la cuisine.</summary>
            Tiles,
        }

        /// <summary>Revêtement de sol ou de murs d'une pièce construite.</summary>
        [Serializable]
        public class Finish
        {
            public string id;
            public string label;
            [Tooltip("sol ou murs.")]
            public string target;
            public Pattern pattern;
            [Tooltip("Matériau du dessous (sol) ou de la peinture (murs).")]
            public Material baseMaterial;
            [Tooltip("Teintes des lames ou des carreaux.")]
            [FormerlySerializedAs("pieces")] public Material[] parts;
        }

        public const string FloorTarget = "sol";
        public const string WallsTarget = "murs";

        [SerializeField] private List<Entry> entries = new List<Entry>();
        [Tooltip("Le premier de chaque cible est le revêtement par défaut.")]
        [SerializeField] private List<Finish> finishes = new List<Finish>();

        public IReadOnlyList<Entry> Entries => entries;

        public Entry Find(string id)
        {
            return entries.Find(e => e.id == id && e.prefab != null);
        }

        /// <summary>Revêtement <paramref name="id"/> de la cible, ou le premier si l'id est inconnu.</summary>
        public Finish FindFinish(string target, string id)
        {
            return finishes.Find(f => f.target == target && f.id == id && f.baseMaterial != null)
                ?? finishes.Find(f => f.target == target && f.baseMaterial != null);
        }

        /// <summary>Contenu du champ revetements de ready.</summary>
        public FinishItem[] FinishesMessage()
        {
            return finishes.Where(f => f.baseMaterial != null)
                .Select(f => new FinishItem { id = f.id, label = f.label, cible = f.target }).ToArray();
        }

        /// <summary>Contenu du champ catalogue de ready.</summary>
        public CatalogueItem[] ToMessage()
        {
            return entries.Where(e => e.prefab != null).Select(e =>
            {
                var limits = PlanModels.LimitsOf(e);
                return new CatalogueItem
                {
                    id = e.id,
                    label = e.label,
                    categorie = e.category,
                    unite = e.unit ?? string.Empty,
                    mural = e.wallMounted,
                    xMin = limits.min.x,
                    xMax = limits.max.x,
                    zMin = limits.min.z,
                    zMax = limits.max.z,
                };
            }).ToArray();
        }

#if UNITY_EDITOR
        /// <summary>Remplace les entrées (générateur du catalogue).</summary>
        public void SetEntries(IEnumerable<Entry> values)
        {
            entries = new List<Entry>(values);
        }

        /// <summary>Remplace les revêtements (générateur du catalogue).</summary>
        public void SetFinishes(IEnumerable<Finish> values)
        {
            finishes = new List<Finish>(values);
        }
#endif
    }
}
