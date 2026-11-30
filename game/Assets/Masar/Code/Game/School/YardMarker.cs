using UnityEngine;

namespace Masar.Game.School
{
    /// <summary>A cone or marker post of the yard. Cones are loose (rigidbody) and put back between attempts.</summary>
    public sealed class YardMarker : MonoBehaviour
    {
        public YardExercise exercise;
        public int index;
        public bool isCone;
        Vector3 _pos;
        Quaternion _rot;

        void Awake() { _pos = transform.position; _rot = transform.rotation; }

        public void PutBack()
        {
            var rb = GetComponent<Rigidbody>();
            if (rb != null && !rb.isKinematic) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; rb.position = _pos; rb.rotation = _rot; }
            transform.SetPositionAndRotation(_pos, _rot);
        }

        /// <summary>True if a cone has been knocked over or pushed more than 15 cm.</summary>
        public bool Disturbed => isCone && (Vector3.Distance(transform.position, _pos) > 0.15f || Vector3.Dot(transform.up, Vector3.up) < 0.9f);
    }
}
