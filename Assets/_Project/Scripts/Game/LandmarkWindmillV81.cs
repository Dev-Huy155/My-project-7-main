using UnityEngine;
namespace PoliceChase.Game
{
    public sealed class LandmarkWindmillV81 : MonoBehaviour
    {
        [Range(0f,90f)] public float degreesPerSecond=24f;
        void Update() { transform.Rotate(Vector3.forward, degreesPerSecond * Time.deltaTime, Space.Self); }
    }
}
