using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace AGL3D.LotA
{
    /// <summary>
    /// Lapin qui se promène d'une pièce à l'autre.
    /// Les chemins viennent d'un NavMesh construit au démarrage dans le repère de la
    /// maquette (le parent), avec un agent à la taille du lapin. Le lapin se déplace en
    /// coordonnées locales : il suit la maquette quand elle tourne sur l'écran d'accueil.
    /// L'Animator du modèle reçoit la vitesse dans le paramètre <c>Vitesse</c> et passe
    /// du repos aux bonds, dont la cadence suit la vitesse. <see cref="Piloter"/> donne la
    /// main au clavier.
    /// </summary>
    public class LapinBalade : MonoBehaviour
    {
        [Header("Terrain")]
        [Tooltip("Maquette dont les colliders forment le terrain. Par défaut : le parent.")]
        [SerializeField] private Transform zone;
        [Tooltip("Sols où le lapin choisit ses destinations. Par défaut : les enfants de Sols.")]
        [SerializeField] private BoxCollider[] sols;

        [Header("Déplacement")]
        [Tooltip("Vitesse de marche, en mètres par seconde.")]
        [SerializeField] private float vitesse = 0.25f;
        [Tooltip("Accélération au départ et freinage à l'arrivée, en m/s².")]
        [SerializeField] private float acceleration = 0.8f;
        [Tooltip("Vitesse de rotation, en degrés par seconde.")]
        [SerializeField] private float vitesseRotation = 300f;
        [SerializeField] private float pauseMin = 1.5f;
        [SerializeField] private float pauseMax = 4.5f;

        [Header("Pilotage au clavier")]
        [Tooltip("Vitesse en marche avant ; la marche arrière va deux fois moins vite.")]
        [SerializeField] private float vitessePilote = 0.4f;
        [Tooltip("Vitesse en courant (Maj maintenue).")]
        [SerializeField] private float vitesseCourse = 0.9f;
        [Tooltip("Hauteur du saut (Espace), en mètres.")]
        [SerializeField] private float hauteurSaut = 0.25f;
        [SerializeField] private float gravite = 12f;
        [Tooltip("Vitesse de rotation sur place, en degrés par seconde.")]
        [SerializeField] private float rotationPilote = 140f;
        [SerializeField] private float accelerationPilote = 1.5f;

        [Header("Animation")]
        [Tooltip("Animator du modèle. Par défaut : le premier trouvé dans les enfants.")]
        [SerializeField] private Animator animator;
        [Tooltip("Vitesse à laquelle le cycle de bonds ne fait pas glisser les pattes, à l'échelle du modèle.")]
        [SerializeField] private float vitesseNaturelle = 0.35f;

        // Agent du NavMesh : rayon et hauteur du lapin, petite marche pour ne pas monter sur les meubles.
        private const float RayonAgent = 0.1f;
        private const float HauteurAgent = 0.3f;

        private NavMeshBuildSettings reglages;
        private NavMeshDataInstance navMesh;
        private NavMeshQueryFilter filtre;
        private NavMeshPath cheminCourant;
        private Vector3[] etapes = new Vector3[0];
        private int etape;
        private bool enPause = true;
        private float attente;

        private float vitesseActuelle;
        private bool tourneSurPlace;

        /// <summary>Vrai quand le lapin obéit au clavier au lieu de se promener.</summary>
        public bool Pilote { get; private set; }
        private static readonly int ParamVitesse = Animator.StringToHash("Vitesse");
        private static readonly int ParamCadence = Animator.StringToHash("Cadence");
        private static readonly int ParamEnLair = Animator.StringToHash("EnLair");

        // Saut : seul le modèle s'élève, la racine reste au sol sur le NavMesh.
        private float hauteur, vitesseVerticale;
        private bool enLair;

        private void Awake()
        {
            if (zone == null) zone = transform.parent;
            if ((sols == null || sols.Length == 0) && zone != null)
            {
                var groupe = zone.Find("Sols");
                if (groupe != null) sols = groupe.GetComponentsInChildren<BoxCollider>();
            }
            if (animator == null) animator = GetComponentInChildren<Animator>();
            cheminCourant = new NavMeshPath();
        }

        private void Start()
        {
            if (zone == null || sols == null || sols.Length == 0)
            {
                Debug.LogWarning("[LapinBalade] Pas de maquette ni de sols : le lapin reste sur place.", this);
                enabled = false;
                return;
            }
            ConstruireNavMesh();
            if (NavMesh.SamplePosition(transform.localPosition, out var prise, 1f, filtre))
                transform.localPosition = prise.position;
            attente = Random.Range(0.5f, pauseMin);
        }

        private void OnDestroy()
        {
            if (navMesh.valid) navMesh.Remove();
            if (reglages.agentTypeID != 0) NavMesh.RemoveSettings(reglages.agentTypeID);
        }

        /// <summary>NavMesh des colliders de la maquette, exprimé dans son repère local.</summary>
        private void ConstruireNavMesh()
        {
            reglages = NavMesh.CreateSettings();
            reglages.agentRadius = RayonAgent;
            reglages.agentHeight = HauteurAgent;
            reglages.agentClimb = 0.04f;
            reglages.agentSlope = 10f;
            reglages.overrideVoxelSize = true;
            reglages.voxelSize = RayonAgent / 3f;
            reglages.minRegionArea = 0.05f;

            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(zone, ~0, NavMeshCollectGeometry.PhysicsColliders, 0,
                new List<NavMeshBuildMarkup>(), sources);
            var versLocal = zone.worldToLocalMatrix;
            for (int i = 0; i < sources.Count; i++)
            {
                var source = sources[i];
                source.transform = versLocal * source.transform;
                sources[i] = source;
            }

            var limites = new Bounds(Vector3.zero, new Vector3(40f, 10f, 40f));
            var donnees = NavMeshBuilder.BuildNavMeshData(reglages, sources, limites, Vector3.zero, Quaternion.identity);
            navMesh = NavMesh.AddNavMeshData(donnees);
            filtre = new NavMeshQueryFilter { agentTypeID = reglages.agentTypeID, areaMask = NavMesh.AllAreas };
        }

        /// <summary>Donne ou rend la main au clavier. En rendant la main, le lapin repart se promener.</summary>
        public void Piloter(bool actif)
        {
            Pilote = actif;
            etapes = new Vector3[0];
            enPause = true;
            attente = actif ? 0f : Random.Range(pauseMin, pauseMax);
            if (!actif) vitesseActuelle = 0f;
            if (!actif) Atterrir();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            tourneSurPlace = false;
            if (Pilote)
            {
                Conduire(dt);
                Sauter(dt);
            }
            else if (enPause)
            {
                attente -= dt;
                if (attente <= 0f && ChoisirDestination()) enPause = false;
            }
            else
            {
                Avancer(dt);
            }
            if (!Pilote && enPause) vitesseActuelle = 0f;
            if (animator != null)
            {
                // Le lapin sautille quand il tourne sur place ; la cadence suit la vitesse réelle
                // pour que les pattes ne glissent pas, et devient négative en marche arrière.
                float allure = Mathf.Max(Mathf.Abs(vitesseActuelle), tourneSurPlace ? 0.1f : 0f);
                float cadence = Mathf.Max(0.4f, allure / vitesseNaturelle);
                animator.SetFloat(ParamVitesse, allure);
                animator.SetFloat(ParamCadence, vitesseActuelle < -0.01f ? -cadence : cadence);
                animator.SetBool(ParamEnLair, enLair);
            }
        }

        /// <summary>
        /// Pilotage au clavier : avancer et reculer (Z/W, S ou flèches haut et bas), tourner
        /// (Q/A, D ou flèches gauche et droite), courir avec Maj. Les touches sont lues à leur
        /// place physique, donc ZQSD en AZERTY et WASD en QWERTY. Le lapin glisse le long des murs.
        /// </summary>
        private void Conduire(float dt)
        {
            var clavier = Keyboard.current;
            float avant = 0f, tourne = 0f;
            if (clavier != null)
            {
                if (clavier.wKey.isPressed || clavier.upArrowKey.isPressed) avant += 1f;
                if (clavier.sKey.isPressed || clavier.downArrowKey.isPressed) avant -= 1f;
                if (clavier.aKey.isPressed || clavier.leftArrowKey.isPressed) tourne -= 1f;
                if (clavier.dKey.isPressed || clavier.rightArrowKey.isPressed) tourne += 1f;
            }

            transform.localRotation *= Quaternion.Euler(0f, tourne * rotationPilote * dt, 0f);
            tourneSurPlace = tourne != 0f;

            bool court = clavier != null && clavier.shiftKey.isPressed;
            float visee = avant > 0f ? (court ? vitesseCourse : vitessePilote) : avant < 0f ? -vitessePilote * 0.5f : 0f;
            vitesseActuelle = Mathf.MoveTowards(vitesseActuelle, visee, accelerationPilote * dt);
            if (Mathf.Abs(vitesseActuelle) < 0.001f) return;

            var depart = transform.localPosition;
            var deplacement = transform.localRotation * Vector3.forward * (vitesseActuelle * dt);
            var arrivee = depart + deplacement;
            if (NavMesh.Raycast(depart, arrivee, out var bord, filtre))
            {
                // Contre un mur : on garde la part du déplacement qui longe le bord.
                var glisse = Vector3.ProjectOnPlane(arrivee - bord.position, bord.normal);
                arrivee = bord.position + glisse;
                if (NavMesh.Raycast(bord.position, arrivee, out var bord2, filtre)) arrivee = bord2.position;
            }
            if (NavMesh.SamplePosition(arrivee, out var prise, 0.2f, filtre)) arrivee.y = prise.position.y;
            transform.localPosition = arrivee;
        }

        /// <summary>Espace : saut balistique ; seul le modèle s'élève au-dessus de la racine.</summary>
        private void Sauter(float dt)
        {
            var clavier = Keyboard.current;
            if (!enLair && clavier != null && clavier.spaceKey.wasPressedThisFrame)
            {
                enLair = true;
                vitesseVerticale = Mathf.Sqrt(2f * gravite * hauteurSaut);
            }
            if (!enLair) return;

            vitesseVerticale -= gravite * dt;
            hauteur += vitesseVerticale * dt;
            if (hauteur <= 0f) Atterrir();
            if (animator != null) animator.transform.localPosition = Vector3.up * hauteur;
        }

        private void Atterrir()
        {
            enLair = false;
            hauteur = 0f;
            vitesseVerticale = 0f;
            if (animator != null) animator.transform.localPosition = Vector3.zero;
        }

        /// <summary>Choisit un point au hasard sur un des sols, joignable par un chemin complet.</summary>
        private bool ChoisirDestination()
        {
            for (int essai = 0; essai < 12; essai++)
            {
                var sol = sols[Random.Range(0, sols.Length)];
                var a = zone.InverseTransformPoint(sol.transform.TransformPoint(sol.center - sol.size / 2f));
                var b = zone.InverseTransformPoint(sol.transform.TransformPoint(sol.center + sol.size / 2f));
                var point = new Vector3(
                    Random.Range(Mathf.Min(a.x, b.x) + 0.3f, Mathf.Max(a.x, b.x) - 0.3f),
                    Mathf.Max(a.y, b.y),
                    Random.Range(Mathf.Min(a.z, b.z) + 0.3f, Mathf.Max(a.z, b.z) - 0.3f));

                if (!NavMesh.SamplePosition(point, out var prise, 0.3f, filtre)) continue;
                if (Vector3.Distance(prise.position, transform.localPosition) < 0.6f) continue;
                if (!NavMesh.CalculatePath(transform.localPosition, prise.position, filtre, cheminCourant)) continue;
                if (cheminCourant.status != NavMeshPathStatus.PathComplete) continue;

                etapes = cheminCourant.corners;
                etape = 1;
                return true;
            }
            attente = 0.5f;
            return false;
        }

        private void Avancer(float dt)
        {
            if (etape >= etapes.Length)
            {
                enPause = true;
                attente = Random.Range(pauseMin, pauseMax);
                return;
            }

            var position = transform.localPosition;
            var vers = etapes[etape] - position;
            vers.y = 0f;
            float reste = vers.magnitude;
            if (reste < 0.02f)
            {
                etape++;
                return;
            }

            var direction = vers / reste;
            var orientation = Quaternion.LookRotation(direction, Vector3.up);
            transform.localRotation = Quaternion.RotateTowards(transform.localRotation, orientation, vitesseRotation * dt);

            // Le lapin tourne presque sur place avant de repartir, et ralentit avant la dernière étape.
            float face = Mathf.Clamp01((Vector3.Dot(transform.localRotation * Vector3.forward, direction) - 0.5f) / 0.5f);
            float freinage = etape == etapes.Length - 1 ? Mathf.Sqrt(2f * acceleration * reste) : vitesse;
            float visee = Mathf.Min(vitesse, freinage) * face;
            vitesseActuelle = Mathf.MoveTowards(vitesseActuelle, visee, acceleration * dt);
            float pas = Mathf.Min(reste, vitesseActuelle * dt);
            position += direction * pas;
            position.y = Mathf.Lerp(position.y, etapes[etape].y, 10f * dt);
            transform.localPosition = position;
        }
    }
}
