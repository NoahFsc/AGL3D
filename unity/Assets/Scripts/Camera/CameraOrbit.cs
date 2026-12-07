using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace AGL3D
{
    /// <summary>
    /// Caméra en orbite autour de l'appartement : clic droit pour tourner, molette pour zoomer,
    /// ZQSD (WASD en QWERTY) ou flèches pour la faire glisser au-dessus du plan.
    /// Elle reste au-dessus des murs (<see cref="CameraObstacle"/>). <see cref="MoveTo"/> l'amène
    /// vers une autre vue, <see cref="Follow"/> la place derrière un objet qui se déplace.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public class CameraOrbit : MonoBehaviour
    {
        [Header("Cible")]
        [Tooltip("Point autour duquel la caméra tourne (centre de l'appartement).")]
        [SerializeField] private Vector3 target = Vector3.zero;

        [Header("Rotation")]
        [SerializeField] private float yaw;
        [SerializeField] private float pitch = 52f;
        [SerializeField] private float minPitch = 30f;
        [SerializeField] private float maxPitch = 88f;
        [Tooltip("Degrés par pixel de déplacement de la souris.")]
        [SerializeField] private float rotateSpeed = 0.25f;

        [Header("Zoom")]
        [SerializeField] private float distance = 10f;
        [SerializeField] private float minDistance = 2f;
        [SerializeField] private float maxDistance = 16f;
        [Tooltip("Part de la distance parcourue par cran de molette.")]
        [SerializeField] private float zoomStep = 0.15f;

        [Header("Murs")]
        [Tooltip("Marge entre la caméra et le sommet du plus haut mur (CameraObstacle).")]
        [SerializeField] private float wallClearance = 0.4f;

        [Header("Lissage")]
        [Tooltip("Temps de réponse en secondes : plus petit = plus nerveux.")]
        [SerializeField] private float smoothTime = 0.1f;

        [Header("Déplacement au clavier")]
        [Tooltip("Vitesse de glissement, en fraction de la distance par seconde.")]
        [SerializeField] private float panSpeed = 0.3f;
        [Tooltip("Demi-côté de la zone de glissement par défaut (appartement de démo), en mètres.")]
        [SerializeField] private float defaultPanExtent = 3f;

        /// <summary>Zone du sol où la cible peut glisser : l'emprise du logement.</summary>
        private Bounds panArea;
        /// <summary>Cible de départ, centre de l'appartement de démo.</summary>
        private Vector3 homeCenter;

        private float currentYaw, currentPitch, currentDistance;
        private float? wallTop;
        /// <summary>Zoom arrière maximal réglé dans l'inspecteur, gardé pour un petit logement.</summary>
        private float baseMaxDistance;

        // Déplacement en cours vers une autre vue (MoveTo).
        private bool moving;
        private float moveTime, moveDuration;
        private Vector3 fromTarget, toTarget;
        private float fromYaw, toYaw, fromPitch, toPitch, fromDistance, toDistance;
        private Action onArrived;

        // Objet suivi (Follow) : la cible et l'orientation viennent de lui à chaque image.
        private Transform followed;
        private float followHeight, followAhead;
        private readonly RaycastHit[] hits = new RaycastHit[16];
        private const float FollowRadius = 0.08f;
        private const float MinFollowDistance = 0.6f;

        /// <summary>Orientation horizontale visée, en degrés.</summary>
        public float Yaw => yaw;

        /// <summary>
        /// Amène la caméra vers une autre vue en <paramref name="duration"/> secondes. Un nouvel
        /// appel remplace le précédent, dont <paramref name="arrived"/> n'est pas appelé.
        /// </summary>
        public void MoveTo(Vector3 newTarget, float newDistance, float newYaw, float newPitch, float duration, Action arrived = null)
        {
            followed = null;
            fromTarget = target;
            fromYaw = currentYaw;
            fromPitch = currentPitch;
            fromDistance = currentDistance;
            toTarget = newTarget;
            toYaw = currentYaw + Mathf.DeltaAngle(currentYaw, newYaw); // chemin le plus court
            toDistance = Mathf.Clamp(newDistance, minDistance, maxDistance);
            toPitch = Mathf.Clamp(newPitch, MinPitchFor(toDistance, newTarget), maxPitch);
            moveDuration = Mathf.Max(0.01f, duration);
            moveTime = 0f;
            onArrived = arrived;
            moving = true;
        }

        /// <summary>
        /// Place la caméra derrière <paramref name="subject"/>, visant <paramref name="height"/>
        /// au-dessus et <paramref name="ahead"/> devant. La molette reste active.
        /// </summary>
        public void Follow(Transform subject, float followDistance, float tilt, float height, float ahead)
        {
            moving = false;
            onArrived = null;
            followed = subject;
            followHeight = height;
            followAhead = ahead;
            distance = Mathf.Clamp(followDistance, MinFollowDistance, maxDistance);
            pitch = Mathf.Clamp(tilt, minPitch, maxPitch);
        }

        /// <summary>Arrête le suivi : la caméra reste où elle est, en orbite libre.</summary>
        public void StopFollowing()
        {
            followed = null;
            distance = Mathf.Max(distance, minDistance);
        }

        /// <summary>
        /// À appeler quand les murs changent (logement construit, retour à la démo) : relit leur
        /// sommet et permet de reculer jusqu'à <paramref name="neededDistance"/> si besoin.
        /// </summary>
        public void RefreshScene(float neededDistance)
        {
            RefreshScene(neededDistance, new Bounds(homeCenter, Vector3.one * (2f * defaultPanExtent)));
        }

        /// <summary>
        /// Comme <see cref="RefreshScene(float)"/>, et borne le glissement au clavier à
        /// l'emprise au sol <paramref name="area"/> (repère du monde).
        /// </summary>
        public void RefreshScene(float neededDistance, Bounds area)
        {
            panArea = area;
            wallTop = null;
            maxDistance = Mathf.Max(baseMaxDistance, neededDistance);
            distance = Mathf.Clamp(distance, minDistance, maxDistance);
        }

        private void Awake()
        {
            baseMaxDistance = maxDistance;
            pitch = Mathf.Clamp(pitch, minPitch, maxPitch);
            distance = Mathf.Clamp(distance, minDistance, maxDistance);
            currentYaw = yaw;
            currentPitch = pitch;
            currentDistance = distance;
            homeCenter = target;
            panArea = new Bounds(homeCenter, Vector3.one * (2f * defaultPanExtent));
            Apply();
        }

        private void Update()
        {
            var mouse = Mouse.current;
            if (mouse == null || moving) return;

            if (mouse.rightButton.isPressed && followed == null)
            {
                var delta = mouse.delta.ReadValue();
                yaw += delta.x * rotateSpeed;
                pitch = Mathf.Clamp(pitch - delta.y * rotateSpeed, MinPitchFor(distance, target), maxPitch);
            }

            if (followed == null) Pan(Keyboard.current);

            float scroll = mouse.scroll.ReadValue().y;
            if (!Mathf.Approximately(scroll, 0f) && IsPointerInside(mouse))
            {
                float notches = Mathf.Clamp(scroll, -1f, 1f);
                float closer = followed != null ? MinFollowDistance : minDistance;
                distance = Mathf.Clamp(distance * (1f - notches * zoomStep), closer, maxDistance);
                // En se rapprochant, la caméra se redresse pour rester au-dessus des murs.
                if (followed == null) pitch = Mathf.Max(pitch, MinPitchFor(distance, target));
            }
        }

        /// <summary>
        /// Fait glisser la cible dans le plan du sol, dans l'axe de la caméra. Touches physiques :
        /// Z Q S D sur un clavier AZERTY.
        /// </summary>
        private void Pan(Keyboard keyboard)
        {
            if (keyboard == null) return;
            var input = Vector2.zero;
            if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) input.y += 1f;
            if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) input.y -= 1f;
            if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) input.x -= 1f;
            if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) input.x += 1f;
            if (input == Vector2.zero) return;

            var heading = Quaternion.Euler(0f, currentYaw, 0f);
            var step = heading * new Vector3(input.x, 0f, input.y).normalized
                * (panSpeed * Mathf.Max(distance, minDistance) * Time.unscaledDeltaTime);
            var next = target + step;
            // La cible peut partir d'une vue hors de la zone : elle n'y est ramenée que si elle s'en éloigne.
            next.x = ClampToward(next.x, target.x, panArea.min.x, panArea.max.x);
            next.z = ClampToward(next.z, target.z, panArea.min.z, panArea.max.z);
            target = next;
        }

        private static float ClampToward(float next, float current, float min, float max)
        {
            if (next > max && next > current) return Mathf.Max(current, max);
            if (next < min && next < current) return Mathf.Min(current, min);
            return next;
        }

        private void LateUpdate()
        {
            if (moving)
            {
                Move();
                return;
            }
            if (followed != null)
            {
                target = followed.position + Vector3.up * followHeight + followed.forward * followAhead;
                yaw = followed.eulerAngles.y;
            }
            float t = smoothTime <= 0f ? 1f : 1f - Mathf.Exp(-Time.unscaledDeltaTime / smoothTime);
            currentYaw = Mathf.LerpAngle(currentYaw, yaw, t);
            currentPitch = Mathf.Lerp(currentPitch, pitch, t);
            currentDistance = Mathf.Lerp(currentDistance, distance, t);
            Apply();
        }

        private void Move()
        {
            moveTime += Time.unscaledDeltaTime;
            float k = Mathf.SmoothStep(0f, 1f, moveTime / moveDuration);
            target = Vector3.Lerp(fromTarget, toTarget, k);
            yaw = currentYaw = Mathf.Lerp(fromYaw, toYaw, k);
            pitch = currentPitch = Mathf.Lerp(fromPitch, toPitch, k);
            distance = currentDistance = Mathf.Lerp(fromDistance, toDistance, k);
            Apply();

            if (moveTime >= moveDuration)
            {
                moving = false;
                var arrived = onArrived;
                onArrived = null;
                arrived?.Invoke();
            }
        }

        private void Apply()
        {
            // En orbite, la caméra reste au-dessus des murs ; en suivi, elle se rapproche si un mur la cache.
            float effectivePitch = followed != null ? currentPitch : Mathf.Max(currentPitch, MinPitchFor(currentDistance, target));
            var rotation = Quaternion.Euler(effectivePitch, currentYaw, 0f);
            var behind = rotation * Vector3.back;
            float d = followed != null ? DistanceToWall(behind, currentDistance) : currentDistance;
            transform.SetPositionAndRotation(target + behind * d, rotation);
        }

        /// <summary>Distance jusqu'au premier <see cref="CameraObstacle"/> derrière la cible.</summary>
        private float DistanceToWall(Vector3 direction, float dist)
        {
            int count = Physics.SphereCastNonAlloc(target, FollowRadius, direction, hits, dist,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float nearest = dist;
            for (int i = 0; i < count; i++)
            {
                // Distance nulle : la sphère part déjà d'un mur.
                if (hits[i].distance > 0f && hits[i].distance < nearest
                    && hits[i].collider.GetComponentInParent<CameraObstacle>() != null)
                {
                    nearest = hits[i].distance;
                }
            }
            return nearest;
        }

        /// <summary>
        /// Inclinaison minimale pour que la caméra, à <paramref name="dist"/> de
        /// <paramref name="aim"/>, reste au-dessus des murs avec la marge voulue.
        /// </summary>
        private float MinPitchFor(float dist, Vector3 aim)
        {
            float height = WallTop + wallClearance - aim.y;
            if (height <= 0f || dist <= 0f) return minPitch;
            float pitchForHeight = Mathf.Asin(Mathf.Clamp01(height / dist)) * Mathf.Rad2Deg;
            return Mathf.Clamp(pitchForHeight, minPitch, maxPitch);
        }

        /// <summary>Sommet du plus haut <see cref="CameraObstacle"/>, lu une fois.</summary>
        private float WallTop
        {
            get
            {
                if (wallTop == null)
                {
                    float top = 0f;
                    foreach (var obstacle in FindObjectsByType<CameraObstacle>())
                        top = Mathf.Max(top, obstacle.GetComponent<Collider>().bounds.max.y);
                    wallTop = top;
                }
                return wallTop.Value;
            }
        }

        private static bool IsPointerInside(Mouse mouse)
        {
            var p = mouse.position.ReadValue();
            return p.x >= 0f && p.y >= 0f && p.x <= Screen.width && p.y <= Screen.height;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            maxPitch = Mathf.Clamp(maxPitch, minPitch, 89f);
            maxDistance = Mathf.Max(maxDistance, minDistance);
            wallClearance = Mathf.Max(0f, wallClearance);
            wallTop = null;
            if (!Application.isPlaying)
            {
                currentYaw = yaw;
                currentPitch = Mathf.Clamp(pitch, minPitch, maxPitch);
                currentDistance = Mathf.Clamp(distance, minDistance, maxDistance);
                Apply();
            }
        }
#endif
    }
}
