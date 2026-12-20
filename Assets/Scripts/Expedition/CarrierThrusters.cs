using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Управляет соплами перевозчика по фактической тяге и скорости поворота.</summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(SpriteRenderer))]
    public sealed class CarrierThrusters : MonoBehaviour
    {
        private const float VisibleThrust = 0.08f;
        private const float ReferenceAcceleration = 3.2f;

        [SerializeField, Tooltip("Группа сопел. Отражается вместе со спрайтом корабля.")]
        private Transform _nozzles;

        [SerializeField] private ParticleSystem _rear, _front, _down, _up;
        [SerializeField] private ParticleSystem _noseDown, _noseUp, _tailUp, _tailDown;
        [SerializeField] private ParticleSystem _rearBoost, _frontBoost;

        private ParticleSystem[] _systems;
        private float[] _rates;
        private bool[] _emissionEnabled;
        private Quaternion _nozzleRotation;
        private Rigidbody2D _body;
        private SpriteRenderer _hull;

        private void Awake()
        {
            _body = GetComponent<Rigidbody2D>();
            _hull = GetComponent<SpriteRenderer>();
            _nozzleRotation = _nozzles.localRotation;
            _systems = new[] { _rear, _front, _down, _up, _noseDown, _noseUp, _tailUp, _tailDown, _rearBoost, _frontBoost };
            _rates = new float[_systems.Length];
            _emissionEnabled = new bool[_systems.Length];
            for (int i = 0; i < _systems.Length; i++)
            {
                if (!_systems[i]) continue;
                var emission = _systems[i].emission;
                _rates[i] = emission.rateOverTimeMultiplier;
                _emissionEnabled[i] = emission.enabled;
            }
        }

        private void OnEnable()
        {
            foreach (var system in _systems)
            {
                if (!system) continue;
                var emission = system.emission;
                emission.enabled = false;
                emission.rateOverTimeMultiplier = 0;
                system.Play(false);
            }
        }

        private void OnDisable()
        {
            foreach (var system in _systems)
                if (system) system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        internal void UpdateThrust(Vector2 localAcceleration, float turn, bool boost)
        {
            float mirror = _hull.flipX ? -1f : 1f;
            _nozzles.localRotation = _nozzleRotation * Quaternion.Euler(0, mirror < 0 ? 180f : 0f, 0);
            float along = localAcceleration.x * mirror / ReferenceAcceleration;
            float across = localAcceleration.y / ReferenceAcceleration;
            float rotation = turn * mirror;

            Drive(0, boost ? 0 : along);
            Drive(1, boost ? 0 : -along);
            Drive(2, across);
            Drive(3, -across);
            Drive(4, rotation);
            Drive(5, -rotation);
            Drive(6, rotation);
            Drive(7, -rotation);
            Drive(8, boost ? along : 0);
            Drive(9, boost ? -along : 0);
        }

        private void Drive(int index, float thrust)
        {
            ParticleSystem system = _systems[index];
            if (!system) return;
            var emission = system.emission;
            bool firing = _emissionEnabled[index] && thrust > VisibleThrust;
            emission.enabled = firing;
            emission.rateOverTimeMultiplier = firing ? _rates[index] * Mathf.Clamp01(thrust) : 0;
            var main = system.main;
            if (main.emitterVelocityMode == ParticleSystemEmitterVelocityMode.Custom)
                main.emitterVelocity = _body.GetPointVelocity(system.transform.position);
        }
    }
}
