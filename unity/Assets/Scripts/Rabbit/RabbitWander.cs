using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace AGL3D
{
    /// <summary>
    /// Lapin qui se promène d'une pièce à l'autre sur un NavMesh construit au démarrage, dans le
    /// repère de la maquette pour la suivre quand elle tourne. <see cref="SetDriven"/> donne la
    /// main au clavier.
    /// </summary>
    public class RabbitWander : MonoBehaviour
    {
        [Header("Terrain")]
        [Tooltip("Maquette dont les colliders forment le terrain. Par défaut : le parent.")]
        [SerializeField] private Transform zone;
        [Tooltip("Sols où le lapin choisit ses destinations. Par défaut : les enfants de Sols.")]
        [SerializeField] private BoxCollider[] floors;

        [Header("Déplacement")]
        [Tooltip("Vitesse de marche, en mètres par seconde.")]
        [SerializeField] private float speed = 0.25f;
        [Tooltip("Accélération au départ et freinage à l'arrivée, en m/s².")]
        [SerializeField] private float acceleration = 0.8f;
        [Tooltip("Vitesse de rotation, en degrés par seconde.")]
        [SerializeField] private float turnSpeed = 300f;
        [SerializeField] private float pauseMin = 1.5f;
        [SerializeField] private float pauseMax = 4.5f;

        [Header("Pilotage au clavier")]
        [Tooltip("Vitesse en marche avant ; la marche arrière va deux fois moins vite.")]
        [SerializeField] private float driveSpeed = 0.4f;
        [Tooltip("Vitesse en courant (Maj maintenue).")]
        [SerializeField] private float runSpeed = 0.9f;
        [Tooltip("Hauteur du saut (Espace), en mètres.")]
        [SerializeField] private float jumpHeight = 0.25f;
        [SerializeField] private float gravity = 12f;
        [Tooltip("Vitesse de rotation sur place, en degrés par seconde.")]
        [SerializeField] private float driveTurnSpeed = 140f;
        [SerializeField] private float driveAcceleration = 1.5f;

        [Header("Animation")]
        [Tooltip("Animator du modèle. Par défaut : le premier trouvé dans les enfants.")]
        [SerializeField] private Animator animator;
        [Tooltip("Vitesse à laquelle le cycle de bonds ne fait pas glisser les pattes, à l'échelle du modèle.")]
        [SerializeField] private float naturalSpeed = 0.35f;

        // Taille du lapin pour le NavMesh.
        private const float AgentRadius = 0.1f;
        private const float AgentHeight = 0.3f;

        private NavMeshBuildSettings settings;
        private NavMeshDataInstance navMesh;
        private NavMeshQueryFilter filter;
        private NavMeshPath currentPath;
        private Vector3[] steps = System.Array.Empty<Vector3>();
        private int step;
        private bool paused = true;
        private float waitTime;

        private float currentSpeed;
        private bool turningInPlace;

        /// <summary>Vrai quand le lapin obéit au clavier au lieu de se promener.</summary>
        public bool IsDriven { get; private set; }
        private static readonly int SpeedParam = Animator.StringToHash("Vitesse");
        private static readonly int CadenceParam = Animator.StringToHash("Cadence");
        private static readonly int AirborneParam = Animator.StringToHash("EnLair");

        // Saut : seul le modèle s'élève, la racine reste au sol sur le NavMesh.
        private float height, verticalSpeed;
        private bool airborne;

        private void Awake()
        {
            if (zone == null) zone = transform.parent;
            if ((floors == null || floors.Length == 0) && zone != null)
            {
                var group = zone.Find("Sols");
                if (group != null) floors = group.GetComponentsInChildren<BoxCollider>();
            }
            if (animator == null) animator = GetComponentInChildren<Animator>();
            currentPath = new NavMeshPath();
        }

        private void Start()
        {
            if (zone == null || floors == null || floors.Length == 0)
            {
                Debug.LogWarning("[RabbitWander] Pas de maquette ni de sols : le lapin reste sur place.", this);
                enabled = false;
                return;
            }
            BuildNavMesh();
            if (NavMesh.SamplePosition(transform.localPosition, out var socket, 1f, filter))
                transform.localPosition = socket.position;
            waitTime = Random.Range(0.5f, pauseMin);
        }

        private void OnDestroy()
        {
            if (navMesh.valid) navMesh.Remove();
            if (settings.agentTypeID != 0) NavMesh.RemoveSettings(settings.agentTypeID);
        }

        /// <summary>NavMesh des colliders de la maquette, exprimé dans son repère local.</summary>
        private void BuildNavMesh()
        {
            settings = NavMesh.CreateSettings();
            settings.agentRadius = AgentRadius;
            settings.agentHeight = AgentHeight;
            settings.agentClimb = 0.04f;
            settings.agentSlope = 10f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = AgentRadius / 3f;
            settings.minRegionArea = 0.05f;

            var sources = new List<NavMeshBuildSource>();
            NavMeshBuilder.CollectSources(zone, ~0, NavMeshCollectGeometry.PhysicsColliders, 0,
                new List<NavMeshBuildMarkup>(), sources);
            var toLocal = zone.worldToLocalMatrix;
            for (int i = 0; i < sources.Count; i++)
            {
                var source = sources[i];
                source.transform = toLocal * source.transform;
                sources[i] = source;
            }

            var limits = new Bounds(Vector3.zero, new Vector3(40f, 10f, 40f));
            var data = NavMeshBuilder.BuildNavMeshData(settings, sources, limits, Vector3.zero, Quaternion.identity);
            navMesh = NavMesh.AddNavMeshData(data);
            filter = new NavMeshQueryFilter { agentTypeID = settings.agentTypeID, areaMask = NavMesh.AllAreas };
        }

        /// <summary>Donne ou rend la main au clavier. En rendant la main, le lapin repart se promener.</summary>
        public void SetDriven(bool active)
        {
            IsDriven = active;
            steps = System.Array.Empty<Vector3>();
            paused = true;
            waitTime = active ? 0f : Random.Range(pauseMin, pauseMax);
            if (active) return;
            currentSpeed = 0f;
            Land();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            turningInPlace = false;
            if (IsDriven)
            {
                Drive(dt);
                Jump(dt);
            }
            else if (paused)
            {
                waitTime -= dt;
                if (waitTime <= 0f && PickDestination()) paused = false;
            }
            else
            {
                MoveForward(dt);
            }
            if (!IsDriven && paused) currentSpeed = 0f;
            if (animator != null)
            {
                // Il sautille en tournant sur place ; la cadence suit la vitesse, à l'envers en marche arrière.
                float allure = Mathf.Max(Mathf.Abs(currentSpeed), turningInPlace ? 0.1f : 0f);
                float cadence = Mathf.Max(0.4f, allure / naturalSpeed);
                animator.SetFloat(SpeedParam, allure);
                animator.SetFloat(CadenceParam, currentSpeed < -0.01f ? -cadence : cadence);
                animator.SetBool(AirborneParam, airborne);
            }
        }

        /// <summary>
        /// ZQSD (WASD en QWERTY) ou flèches pour avancer et tourner, Maj pour courir. Le lapin glisse
        /// le long des murs.
        /// </summary>
        private void Drive(float dt)
        {
            var keyboard = Keyboard.current;
            float forwardInput = 0f, turnInput = 0f;
            if (keyboard != null)
            {
                if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) forwardInput += 1f;
                if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) forwardInput -= 1f;
                if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) turnInput -= 1f;
                if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) turnInput += 1f;
            }

            transform.localRotation *= Quaternion.Euler(0f, turnInput * driveTurnSpeed * dt, 0f);
            turningInPlace = turnInput != 0f;

            bool sprinting = keyboard != null && keyboard.shiftKey.isPressed;
            float aim = forwardInput > 0f ? (sprinting ? runSpeed : driveSpeed) : forwardInput < 0f ? -driveSpeed * 0.5f : 0f;
            currentSpeed = Mathf.MoveTowards(currentSpeed, aim, driveAcceleration * dt);
            if (Mathf.Abs(currentSpeed) < 0.001f) return;

            var from = transform.localPosition;
            var movement = transform.localRotation * Vector3.forward * (currentSpeed * dt);
            var arrival = from + movement;
            if (NavMesh.Raycast(from, arrival, out var edge, filter))
            {
                var slide = Vector3.ProjectOnPlane(arrival - edge.position, edge.normal);
                arrival = edge.position + slide;
                if (NavMesh.Raycast(edge.position, arrival, out var edge2, filter)) arrival = edge2.position;
            }
            if (NavMesh.SamplePosition(arrival, out var socket, 0.2f, filter)) arrival.y = socket.position.y;
            transform.localPosition = arrival;
        }

        /// <summary>Espace : saut balistique ; seul le modèle s'élève au-dessus de la racine.</summary>
        private void Jump(float dt)
        {
            var keyboard = Keyboard.current;
            if (!airborne && keyboard != null && keyboard.spaceKey.wasPressedThisFrame)
            {
                airborne = true;
                verticalSpeed = Mathf.Sqrt(2f * gravity * jumpHeight);
            }
            if (!airborne) return;

            verticalSpeed -= gravity * dt;
            height += verticalSpeed * dt;
            if (height <= 0f) Land();
            if (animator != null) animator.transform.localPosition = Vector3.up * height;
        }

        private void Land()
        {
            airborne = false;
            height = 0f;
            verticalSpeed = 0f;
            if (animator != null) animator.transform.localPosition = Vector3.zero;
        }

        /// <summary>Choisit un point au hasard sur un des sols, joignable par un chemin complet.</summary>
        private bool PickDestination()
        {
            for (int attempt = 0; attempt < 12; attempt++)
            {
                var floor = floors[Random.Range(0, floors.Length)];
                var a = zone.InverseTransformPoint(floor.transform.TransformPoint(floor.center - floor.size / 2f));
                var b = zone.InverseTransformPoint(floor.transform.TransformPoint(floor.center + floor.size / 2f));
                var point = new Vector3(
                    Random.Range(Mathf.Min(a.x, b.x) + 0.3f, Mathf.Max(a.x, b.x) - 0.3f),
                    Mathf.Max(a.y, b.y),
                    Random.Range(Mathf.Min(a.z, b.z) + 0.3f, Mathf.Max(a.z, b.z) - 0.3f));

                if (!NavMesh.SamplePosition(point, out var socket, 0.3f, filter)) continue;
                if (Vector3.Distance(socket.position, transform.localPosition) < 0.6f) continue;
                if (!NavMesh.CalculatePath(transform.localPosition, socket.position, filter, currentPath)) continue;
                if (currentPath.status != NavMeshPathStatus.PathComplete) continue;

                steps = currentPath.corners;
                step = 1;
                return true;
            }
            waitTime = 0.5f;
            return false;
        }

        private void MoveForward(float dt)
        {
            if (step >= steps.Length)
            {
                paused = true;
                waitTime = Random.Range(pauseMin, pauseMax);
                return;
            }

            var position = transform.localPosition;
            var toward = steps[step] - position;
            toward.y = 0f;
            float remaining = toward.magnitude;
            if (remaining < 0.02f)
            {
                step++;
                return;
            }

            var direction = toward / remaining;
            var orientation = Quaternion.LookRotation(direction, Vector3.up);
            transform.localRotation = Quaternion.RotateTowards(transform.localRotation, orientation, turnSpeed * dt);

            // Il tourne presque sur place avant de repartir et ralentit avant d'arriver.
            float face = Mathf.Clamp01((Vector3.Dot(transform.localRotation * Vector3.forward, direction) - 0.5f) / 0.5f);
            float braking = step == steps.Length - 1 ? Mathf.Sqrt(2f * acceleration * remaining) : speed;
            float aim = Mathf.Min(speed, braking) * face;
            currentSpeed = Mathf.MoveTowards(currentSpeed, aim, acceleration * dt);
            float stride = Mathf.Min(remaining, currentSpeed * dt);
            position += direction * stride;
            position.y = Mathf.Lerp(position.y, steps[step].y, 10f * dt);
            transform.localPosition = position;
        }
    }
}
