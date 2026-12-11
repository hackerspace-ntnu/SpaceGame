using UnityEngine;

namespace SpaceGame.Items
{
    /// <summary>
    /// Letting a projectile's effects outlive the projectile: a trail that hangs in the air after
    /// the shot is gone, a burst that finishes after the thing that made it is destroyed.
    /// </summary>
    public static class ParticleHandoff
    {
        /// <summary>Cut a running effect loose so it can finish in the air on its own.</summary>
        public static void Detach(ParticleSystem effect)
        {
            if (effect == null) return;

            effect.transform.SetParent(null, worldPositionStays: true);
            effect.Stop(withChildren: true, ParticleSystemStopBehavior.StopEmitting);
            SelfDestruct(effect);
        }

        /// <summary>
        /// Have an orphaned system clean itself up once its last particle dies.
        ///
        /// Set here rather than authored on the prefab: with `Destroy` baked into the asset, the
        /// system would take its projectile's whole GameObject with it the moment it was stopped for
        /// any other reason.
        /// </summary>
        public static void SelfDestruct(ParticleSystem effect)
        {
            if (effect == null) return;

            ParticleSystem.MainModule main = effect.main;
            main.stopAction = ParticleSystemStopAction.Destroy;
        }
    }
}
