// The first-person camera's answer to how fast the player is going on their own legs: the eye
// rises and falls once per step, higher and quicker the faster they move, and a sprint widens the
// view so the extra speed reads as speed.
//
// It writes neither the camera's height nor its field of view itself. PlayerStance owns the eye's
// height and PlayerLook owns the field of view; this hands each of them an offset through their
// own channel (SetEyeBob, SetPaceFovOffset) and they compose it with what they already write.
//
// Owner only, and presentation only: a remote copy's camera is switched off, nothing here is
// replicated, and nothing here is worth saving.
using UnityEngine;
using SpaceGame.Core;

namespace SpaceGame.Characters
{
    [DisallowMultipleComponent]
    public class PlayerGaitCamera : MonoBehaviour
    {
        /// <summary>
        /// A bob smaller than this, in metres, is snapped to none, so a player standing still stops
        /// writing the eye at all — mounts and cutscenes drive that same transform.
        /// </summary>
        private const float SettledBobHeight = 0.0005f;

        [Header("References")]
        [SerializeField] private PlayerMovement movement;
        [SerializeField] private PlayerStance stance;
        [SerializeField] private PlayerLook look;

        [Header("Bob")]
        [Tooltip("Steps per second at walking speed and below. One step is one dip of the eye.")]
        [SerializeField] private float walkStepRate = 2.4f;

        [Tooltip("Steps per second at full sprint speed. Blended from the walk rate by speed.")]
        [SerializeField] private float sprintStepRate = 3.2f;

        [Tooltip("Metres the eye rises and falls at walking speed. Slower than a walk scales it " +
                 "down toward nothing.")]
        [SerializeField] private float walkBobHeight = 0.0175f;

        [Tooltip("Metres the eye rises and falls at full sprint speed.")]
        [SerializeField] private float sprintBobHeight = 0.035f;

        [Tooltip("How quickly the bob's size follows the speed, per second. Higher settles a stop " +
                 "or a take-off sooner; lower keeps either from jolting the eye.")]
        [SerializeField] private float bobResponse = 10f;

        [Header("Sprint view")]
        [Tooltip("Degrees the view widens at full sprint speed, on top of the player's own field " +
                 "of view. Scales with how far past a walk the player actually is.")]
        [SerializeField] private float sprintFovWidening = 8f;

        // Where in the step the eye is, in radians, and how big the step currently is, in metres.
        private float stepPhase;
        private float bobHeight;

        private void Awake()
        {
            if (movement == null) movement = GetComponent<PlayerMovement>();
            if (stance == null) stance = GetComponent<PlayerStance>();
            if (look == null) look = GetComponent<PlayerLook>();
        }

        private void Update()
        {
            if (movement == null || stance == null || !Network.Owns(this)) return;

            // Dead, mounted, climbing or in a cutscene: the legs are not the player's to drive, and
            // whatever took over owns the camera. Hand both offsets back at once rather than
            // easing them out, so nothing here writes the eye while something else is posing it.
            if (!movement.isActiveAndEnabled || movement.IsClimbing)
            {
                Settle();
                return;
            }

            float speed = movement.HorizontalSpeed;
            float walk = movement.WalkSpeed;
            float walkShare = walk > 0f ? Mathf.Clamp01(speed / walk) : 0f;
            float sprintShare = Mathf.InverseLerp(walk, movement.SprintSpeed, speed);

            // The player's motion-sickness control. Camera bob is exactly the kind of constant
            // motion it exists for, so it scales this too, all the way to none.
            float intensity = GameSettings.CameraShakeIntensity;

            TickBob(walkShare, sprintShare, intensity);

            if (look != null)
                look.SetPaceFovOffset(stance.IsSprinting ? sprintFovWidening * sprintShare * intensity : 0f);
        }

        private void TickBob(float walkShare, float sprintShare, float intensity)
        {
            float deltaTime = Time.deltaTime;

            // Feet off the ground take no steps.
            float wanted = movement.IsOnGround
                ? Mathf.Lerp(walkBobHeight, sprintBobHeight, sprintShare) * walkShare * intensity
                : 0f;

            bobHeight = Mathf.Lerp(bobHeight, wanted, 1f - Mathf.Exp(-bobResponse * deltaTime));
            if (wanted <= 0f && bobHeight < SettledBobHeight) bobHeight = 0f;

            if (bobHeight <= 0f)
            {
                stepPhase = 0f;
                stance.SetEyeBob(0f);
                return;
            }

            float stepRate = Mathf.Lerp(walkStepRate, sprintStepRate, sprintShare);
            stepPhase = Mathf.Repeat(stepPhase + 2f * Mathf.PI * stepRate * deltaTime, 2f * Mathf.PI);

            stance.SetEyeBob(bobHeight * Mathf.Sin(stepPhase));
        }

        private void Settle()
        {
            bobHeight = 0f;
            stepPhase = 0f;
            stance.SetEyeBob(0f);
            if (look != null) look.SetPaceFovOffset(0f);
        }

        private void OnDisable()
        {
            if (stance != null) Settle();
        }
    }
}
