using System.Collections.Generic;
using UnityEngine;

namespace Hovl
{
    [RequireComponent(typeof(ParticleSystem))]
    public class HS_ParticleTransformRotationToCustomData : MonoBehaviour
    {
        [SerializeField, HideInInspector]
        private ParticleSystem ps;

        [Tooltip("Add a random rotation around the object's local Y axis. A new angle is chosen each time the component is enabled.")]
        public bool additionalRotation = true;

        private float randomAngle;
        private readonly List<Vector4> customData = new List<Vector4>();
        private bool customDataWasEnabled;

        private void Reset()
        {
            ps = GetComponent<ParticleSystem>();
        }

        private void OnValidate()
        {
            if (ps == null)
                ps = GetComponent<ParticleSystem>();
        }

        private void OnEnable()
        {
            if (ps == null)
                ps = GetComponent<ParticleSystem>();

            randomAngle = Random.Range(0f, 360f);

            // This component owns the custom data buffer while enabled.
            // Prevent the module from overwriting the values during simulation.
            var module = ps.customData;
            customDataWasEnabled = module.enabled;
            module.enabled = false;
            WriteRotation();
        }

        private void OnDisable()
        {
            if (ps == null)
                return;

            var module = ps.customData;
            module.enabled = customDataWasEnabled;
        }

        private void LateUpdate()
        {
            WriteRotation();
        }

        private void WriteRotation()
        {
            if (ps == null)
                return;

            int count = ps.particleCount;
            if (count <= 0)
                return;

            while (customData.Count < count)
                customData.Add(Vector4.zero);

            if (customData.Count > count)
                customData.RemoveRange(count, customData.Count - count);

            // World orientation, optionally followed by a random local Y rotation.
            // HS_Decal reads radians from Custom1.xyz (UV3 with its stream layout).
            Quaternion rotation = transform.rotation;
            if (additionalRotation)
                rotation *= Quaternion.AngleAxis(randomAngle, Vector3.up);

            Vector3 rotationRad = rotation.eulerAngles * Mathf.Deg2Rad;
            Vector4 data = new Vector4(rotationRad.x, rotationRad.y, rotationRad.z, 0f);

            for (int i = 0; i < count; i++)
                customData[i] = data;

            ps.SetCustomParticleData(customData, ParticleSystemCustomData.Custom1);
        }
    }
}

