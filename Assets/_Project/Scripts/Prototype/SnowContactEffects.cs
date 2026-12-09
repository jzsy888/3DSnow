using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace SnowGame.Prototype
{
    [DefaultExecutionOrder(150)]
    public sealed class SnowContactEffects : MonoBehaviour
    {
        const int TrackCapacity = 512;
        const int SnowLayer = 1 << 8;
        const float PointSpacing = .23f;
        const float TrackHalfWidth = .085f;

        struct TrackPoint
        {
            public Vector3 Left, Right;
            public bool Connect;
        }

        readonly TrackPoint[] trackPoints = new TrackPoint[TrackCapacity];
        readonly List<Vector3> vertices = new List<Vector3>(TrackCapacity * 2);
        readonly List<int> indices = new List<int>(TrackCapacity * 6);
        SnowboardMotor motor;
        FreestyleRiderRig rig;
        Mesh track;
        Material trackMaterial, sprayMaterial;
        ParticleSystem spray;
        int trackStart, trackCount;
        Vector3 previousPoint;
        bool touching;
        float sprayBudget;

        public void Initialize(SnowboardMotor rider, FreestyleRiderRig riderRig, Material snow)
        {
            motor = rider;
            rig = riderRig;
            track = new Mesh { name = "Snowboard track" };
            track.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh = track;
            var renderer = gameObject.AddComponent<MeshRenderer>();
            trackMaterial = new Material(snow) { color = new Color(.66f, .80f, .91f) };
            renderer.sharedMaterial = trackMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;

            var plume = new GameObject("Board edge snow spray");
            plume.transform.SetParent(transform, false);
            spray = plume.AddComponent<ParticleSystem>();
            spray.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = spray.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = .52f;
            main.maxParticles = 360;
            var emission = spray.emission;
            emission.enabled = false;
            var shape = spray.shape;
            shape.enabled = false;
            var fade = spray.colorOverLifetime;
            fade.enabled = true;
            fade.color = new ParticleSystem.MinMaxGradient(new Gradient
            {
                colorKeys = new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                alphaKeys = new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(.8f, .3f), new GradientAlphaKey(0f, 1f) }
            });
            var growth = spray.sizeOverLifetime;
            growth.enabled = true;
            growth.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, .6f, 1f, 1.8f));
            var particleRenderer = plume.GetComponent<ParticleSystemRenderer>();
            sprayMaterial = new Material(Resources.Load<Shader>("SnowSpray"));
            particleRenderer.sharedMaterial = sprayMaterial;
            particleRenderer.shadowCastingMode = ShadowCastingMode.Off;
            spray.Play();
        }

        void LateUpdate()
        {
            if (Time.deltaTime <= 0f || !motor) return;
            if (!motor.Running || !motor.Grounded || motor.Speed < .2f)
            {
                touching = false;
                sprayBudget = 0f;
                return;
            }

            Vector3 board = rig ? rig.Board.position : motor.Visual.position;
            if (!FindSnow(board, out var contact))
            {
                touching = false;
                sprayBudget = 0f;
                return;
            }

            Vector3 travel = Vector3.ProjectOnPlane(motor.Velocity, contact.normal).normalized;
            Vector3 right = Vector3.Cross(contact.normal, travel).normalized;
            if (right.sqrMagnitude < .5f) return;
            float distance = Vector3.Distance(previousPoint, contact.point);
            if (!touching || distance > 3f || distance >= PointSpacing)
            {
                AddTrackPoint(contact, right, touching && distance <= 3f);
                previousPoint = contact.point;
                touching = true;
            }
            EmitSpray(contact, travel, right);
        }

        bool FindSnow(Vector3 position, out RaycastHit hit) =>
            Physics.Raycast(position + motor.GroundNormal * .45f, -motor.GroundNormal, out hit, 1.6f, SnowLayer, QueryTriggerInteraction.Ignore);

        void AddTrackPoint(RaycastHit contact, Vector3 right, bool connect)
        {
            int slot = (trackStart + trackCount) % TrackCapacity;
            if (trackCount == TrackCapacity) trackStart = (trackStart + 1) % TrackCapacity;
            else trackCount++;

            Vector3 leftEdge = contact.point - right * TrackHalfWidth;
            Vector3 rightEdge = contact.point + right * TrackHalfWidth;
            if (FindSnow(leftEdge, out var left)) leftEdge = left.point;
            if (FindSnow(rightEdge, out var rightHit)) rightEdge = rightHit.point;
            Vector3 offset = contact.normal * .018f;
            trackPoints[slot] = new TrackPoint
            {
                Left = transform.InverseTransformPoint(leftEdge + offset),
                Right = transform.InverseTransformPoint(rightEdge + offset),
                Connect = connect
            };
            vertices.Clear();
            indices.Clear();
            for (int i = 0; i < trackCount; i++)
            {
                TrackPoint point = trackPoints[(trackStart + i) % TrackCapacity];
                vertices.Add(point.Left);
                vertices.Add(point.Right);
                if (i == 0 || !point.Connect) continue;
                int next = i * 2;
                indices.Add(next - 2); indices.Add(next); indices.Add(next - 1);
                indices.Add(next - 1); indices.Add(next); indices.Add(next + 1);
            }
            track.SetVertices(vertices);
            track.SetTriangles(indices, 0);
            track.RecalculateNormals();
        }

        public static float PowderDepth(float x) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(19f, 35f, Mathf.Abs(x)));

        void EmitSpray(RaycastHit contact, Vector3 travel, Vector3 right)
        {
            float steer = motor.Skills && motor.Skills.AligningLanding ? 0f : motor.Input.Steer;
            float strength = motor.Input.Brake ? 1f : Mathf.InverseLerp(.05f, 1f, Mathf.Abs(steer));
            float speed = Mathf.Clamp01(motor.Speed / SnowboardMotor.FullThrottleSpeed);
            float depth = PowderDepth(contact.point.x);
            float amount = strength * speed;
            sprayBudget += amount * Mathf.Lerp(110f, 550f, depth) * Time.deltaTime;
            if (amount <= 0f) { sprayBudget = 0f; return; }
            int count = Mathf.FloorToInt(sprayBudget);
            sprayBudget -= count;
            // Spray moves outside the turn and keeps some downhill momentum.
            Vector3 outside = right * (steer < -.05f ? 1f : -1f);
            for (int i = 0; i < count; i++)
            {
                float scatter = Random.Range(.62f, 1.35f);
                float up = (.45f + 1.6f * amount) * Mathf.Lerp(1f, 3.8f, depth) * scatter;
                float side = (1.05f + 3.7f * amount) * Mathf.Lerp(1f, 1.45f, depth) * scatter;
                spray.Emit(new ParticleSystem.EmitParams
                {
                    position = contact.point + contact.normal * .055f + outside * .12f - travel * Random.Range(.03f, .38f),
                    velocity = outside * side + contact.normal * up + travel * Random.Range(.25f, 1.9f),
                    startLifetime = Mathf.Lerp(.21f, .94f, depth) * Mathf.Lerp(.72f, 1.32f, amount) * scatter,
                    startSize = Mathf.Lerp(.055f, .42f, depth) * Mathf.Lerp(.8f, 1.6f, amount) * scatter,
                    startColor = new Color(1f, 1f, 1f, Random.Range(.65f, .98f)),
                    rotation = Random.Range(0f, 360f)
                }, 1);
            }
        }

        public void Clear()
        {
            touching = false;
            sprayBudget = 0f;
            trackStart = trackCount = 0;
            track.Clear();
            spray.Clear();
        }

        void OnDestroy()
        {
            if (track) Destroy(track);
            if (trackMaterial) Destroy(trackMaterial);
            if (sprayMaterial) Destroy(sprayMaterial);
        }
    }
}
