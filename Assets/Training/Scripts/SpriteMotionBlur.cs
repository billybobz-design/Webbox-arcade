using UnityEngine;

namespace Webbox.Training
{
    internal sealed class SpriteMotionBlur
    {
        private const int SampleCount = 3;
        private const float ExposureSeconds = .048f;
        private const float MaxDistance = .30f;
        private const float TeleportDistance = 1.2f;

        private readonly SpriteRenderer source;
        private readonly Color tint;
        private readonly int sortingOrder;
        private SpriteRenderer[] samples;
        private Vector3 previousPosition;
        private Vector3 movement;
        private float sampleTime;
        private bool hasPosition;

        internal SpriteMotionBlur(SpriteRenderer source)
        {
            this.source = source;
            tint = source.color;
            sortingOrder = source.sortingOrder - 4;
        }

        internal void Update(bool visible, float deltaTime, Vector3 stroke = default)
        {
            if (!visible || deltaTime <= 0f || deltaTime > .15f || !source.enabled || source.sprite == null)
            {
                Clear();
                return;
            }

            Transform artwork = source.transform;
            Vector3 position = artwork.position;
            Vector3 displacement = position - previousPosition;
            displacement.z = 0f;
            if (!hasPosition || displacement.sqrMagnitude > TeleportDistance * TeleportDistance)
            {
                Clear();
                previousPosition = position;
                hasPosition = true;
                return;
            }

            // Measure time between position updates so network poses can arrive between rendered frames.
            sampleTime += deltaTime;
            if (displacement.sqrMagnitude >= .0001f)
            {
                movement = Vector3.ClampMagnitude(displacement * (ExposureSeconds / sampleTime), MaxDistance);
                previousPosition = position;
                sampleTime = 0f;
            }
            else if (sampleTime > ExposureSeconds)
                movement = Vector3.MoveTowards(movement, Vector3.zero, MaxDistance * deltaTime / ExposureSeconds);

            Vector3 direction = Vector3.ClampMagnitude(movement + stroke, MaxDistance);
            float strength = Mathf.InverseLerp(.05f, .26f, direction.magnitude);
            if (strength <= 0f)
            {
                HideSamples();
                return;
            }

            if (samples == null)
            {
                samples = new SpriteRenderer[SampleCount];
                for (int i = 0; i < samples.Length; i++)
                {
                    var sample = new GameObject("Motion Blur").AddComponent<SpriteRenderer>();
                    sample.transform.SetParent(artwork.parent, false);
                    sample.gameObject.layer = source.gameObject.layer;
                    sample.sharedMaterial = source.sharedMaterial;
                    sample.maskInteraction = source.maskInteraction;
                    samples[i] = sample;
                }
            }

            for (int i = 0; i < samples.Length; i++)
            {
                SpriteRenderer sample = samples[i];
                float distance = (i + 1f) / SampleCount;
                Color color = tint;
                color.a *= strength * Mathf.Lerp(.27f, .075f, distance);
                sample.color = color;
                sample.sprite = source.sprite;
                sample.flipX = source.flipX;
                sample.flipY = source.flipY;
                sample.sortingLayerID = source.sortingLayerID;
                sample.sortingOrder = Mathf.Min(sortingOrder, source.sortingOrder - 1);
                sample.transform.SetPositionAndRotation(position - direction * distance, artwork.rotation);
                sample.transform.localScale = artwork.localScale;
                sample.enabled = true;
            }
        }

        internal void Clear()
        {
            hasPosition = false;
            sampleTime = 0f;
            movement = Vector3.zero;
            HideSamples();
        }

        private void HideSamples()
        {
            if (samples == null)
                return;
            foreach (SpriteRenderer sample in samples)
                sample.enabled = false;
        }
    }
}
