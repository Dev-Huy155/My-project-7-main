using UnityEngine;
using PoliceChase.Game;
namespace PoliceChase.Vehicles
{
    public class VehicleHealth : MonoBehaviour
    {
        public float Max { get; private set; } = 100f;
        public float Current { get; private set; } = 100f;
        public float Fraction => Current / Mathf.Max(1f, Max);
        // V7.7: recovery and temporary protection; Max is still set by the original bootstrap.
        float shieldUntil;
        public float ShieldSecondsLeft => Mathf.Max(0f, shieldUntil - Time.time);
        public bool ShieldActive => ShieldSecondsLeft > 0f;
        public float Heal(float amount)
        {
            if (game == null || game.IsEnded || game.IsPaused || Current <= 0f || amount <= 0f) return 0f;
            float before = Current;
            Current = Mathf.Min(Max, Current + amount);
            if (effects != null) effects.RefreshDamage();
            return Current - before;
        }
        public bool ActivateShield(float seconds)
        {
            if (game == null || game.IsEnded || game.IsPaused || Current <= 0f || seconds <= 0f || ShieldActive) return false;
            shieldUntil = Time.time + seconds;
            return true;
        }
        GameplayBootstrap game;
        float lastHit = -10f;
        VehicleDamageFX effects;
        public void Init(float hp, GameplayBootstrap owner)
        {
            Max = Current = hp; game = owner; shieldUntil = 0f;
            effects = GetComponent<VehicleDamageFX>();
            if (effects == null) effects = gameObject.AddComponent<VehicleDamageFX>();
            effects.Initialize(this, owner);
        }
        void OnCollisionEnter(Collision collision)
        {
            if (game == null || game.IsEnded || game.IsPaused || Time.time < lastHit + 0.65f || collision.contactCount == 0) return;
            // Ignore ground and small curb bumps; use normal component of impact.
            Vector3 normal = collision.GetContact(0).normal;
            if (Mathf.Abs(normal.y) > 0.65f) return;
            float speed = Mathf.Abs(Vector3.Dot(collision.relativeVelocity, normal));
            if (speed < 6f) return;
            lastHit = Time.time;
            if (effects != null) effects.Impact(collision.GetContact(0).point, normal, speed, ShieldActive);
            if (ShieldActive) return;
            Current = Mathf.Max(0f, Current - Mathf.Clamp((speed - 5f) * 2f, 2f, 32f));
            if (effects != null) effects.RefreshDamage();
            if (Current <= 0f) game.Wreck();
        }
    }
}
