using UnityEngine;

namespace FarmGame.Farm
{
    public class WaterBob : MonoBehaviour
    {
        [SerializeField] private float bobHeight = 0.01f;
        [SerializeField] private float bobSpeed = 1.1f;
        [SerializeField] private float rockAngle = 3.5f;
        [SerializeField] private float rockSpeed = 0.8f;
        [SerializeField] private float driftDistance;
        [SerializeField] private float driftSpeed = 0.3f;

        private Vector3 _basePosition;
        private Quaternion _baseRotation;
        private float _phase;

        private void Start()
        {
            _basePosition = transform.localPosition;
            _baseRotation = transform.localRotation;
            _phase = Random.value * Mathf.PI * 2f;
        }

        private void Update()
        {
            var time = Time.time;
            var bob = Mathf.Sin(time * bobSpeed + _phase) * bobHeight;
            var drift = Mathf.Sin(time * driftSpeed + _phase) * driftDistance;
            transform.localPosition = _basePosition + new Vector3(drift, bob, 0f);

            var rock = Mathf.Sin(time * rockSpeed + _phase) * rockAngle;
            transform.localRotation = _baseRotation * Quaternion.Euler(0f, 0f, rock);
        }
    }
}
