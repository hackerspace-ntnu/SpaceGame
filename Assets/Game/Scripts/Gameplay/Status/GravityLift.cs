// What carries a body inside a gravity bubble up off the ground, on one machine.
//
// EVERY MACHINE HAS ONE, put there by FloatingStatus.OnApplied, and on each it asks the same
// question first: is this body mine to move? A player is moved only by the machine that owns them
// (their transform is owner-authoritative), a creature or a loose prop only by the machine that
// simulates it. Everywhere else the lift does nothing and the replicated pose arrives on its own.
using SpaceGame.Agents;
using SpaceGame.Characters;
using SpaceGame.Core;
using UnityEngine;

namespace SpaceGame.Gameplay.Status
{
    /// <summary>
    /// The rise and the bob of a body held in a gravity bubble.
    ///
    /// <para>
    /// <b>The flag is read every physics step and never stored</b>, for the reason the shells give:
    /// the step the condition is gone, the lift lets go — gravity back, the legs back — and the body
    /// falls from wherever the bubble had it. The drop is the revolver's payoff, so nothing here
    /// softens it.
    /// </para>
    /// <para>
    /// The height is a curve of time since the bubble closed, tuned on the body's own
    /// <see cref="FloatingStatus"/> — see <see cref="FloatingStatus.Lift"/>.
    /// </para>
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class GravityLift : MonoBehaviour
    {
        private enum Driver { None, Player, Creature, Prop }

        private StatusReceiver receiver;
        private Driver driver;
        private PlayerMovement movement;
        private NavMeshAgentMotor motor;
        private Rigidbody body;
        private HealthComponent health;
        private FloatingStatus.Lift lift;
        private float baseY;
        private float age;

        /// <summary>The lift on <paramref name="target"/>, making it if it has none.</summary>
        public static GravityLift Ensure(StatusReceiver target)
        {
            if (target == null) return null;

            GravityLift existing = target.GetComponent<GravityLift>();
            return existing != null ? existing : target.gameObject.AddComponent<GravityLift>();
        }

        private void Start()
        {
            receiver = GetComponent<StatusReceiver>();
            health = GetComponentInParent<HealthComponent>();
            baseY = transform.position.y;
            lift = receiver != null && receiver.BehaviourOf(StatusKind.Floating) is FloatingStatus floating
                ? floating.Tuning
                : FloatingStatus.Lift.Default;
            driver = ChooseDriver();

            if (driver == Driver.Player) movement.SetFloating(true);
            if (driver is Driver.Player or Driver.Prop) CarriedBody.SuspendGravity(body.gameObject, this);
        }

        /// <summary>Which of the three bodies this machine moves, or none.</summary>
        private Driver ChooseDriver()
        {
            movement = GetComponent<PlayerMovement>();
            if (movement != null)
            {
                body = GetComponent<Rigidbody>();
                return body != null && Network.Owns(movement) ? Driver.Player : Driver.None;
            }

            motor = GetComponentInChildren<NavMeshAgentMotor>();
            if (motor != null) return Network.Simulates(motor) ? Driver.Creature : Driver.None;

            body = GetComponent<Rigidbody>();
            return body != null && !body.isKinematic && Network.Simulates(body) ? Driver.Prop : Driver.None;
        }

        private void FixedUpdate()
        {
            if (receiver == null || !receiver.Has(StatusKind.Floating) || (health != null && !health.Alive))
            {
                Destroy(this);
                return;
            }

            age += Time.fixedDeltaTime;
            float targetY = baseY + lift.HeightAt(age);

            switch (driver)
            {
                case Driver.Creature:
                    // One step of ask, toward the curve: the carry measures its own momentum from how
                    // far it was moved, so handing it the whole gap would fling it.
                    Vector3 ask = Vector3.up * ((targetY - motor.transform.position.y) *
                                                Mathf.Min(1f, lift.stiffness * Time.fixedDeltaTime));
                    motor.RequestTow(motor.transform.position + ask);
                    break;

                case Driver.Player:
                case Driver.Prop:
                    if (body.isKinematic) break;   // seated, ragdolled: something else has it
                    Vector3 v = body.linearVelocity;
                    float keep = Mathf.Exp(-lift.horizontalDamping * Time.fixedDeltaTime);
                    body.linearVelocity = new Vector3(v.x * keep, (targetY - body.position.y) * lift.stiffness, v.z * keep);
                    break;
            }
        }

        private void OnDestroy()
        {
            if (movement != null && driver == Driver.Player) movement.SetFloating(false);
            if (body != null && driver is Driver.Player or Driver.Prop) CarriedBody.Release(body.gameObject, this);
        }
    }
}
