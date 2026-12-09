using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;

namespace SnowGame.Prototype
{
    public sealed class TimeRideCourse : MonoBehaviour
    {
        [Range(.1f, 1f)] public float speedMultiplier = .75f;
        [Min(0f)] public float jumpHeightMultiplier = 2f;
        public Cubemap valleyReflection;
        public TextAsset frames;
        public TextAsset levelData;
        [Serializable] class Trigger { public string name; public float s; }
        [Serializable] class Kicker { public float s, length, width; }
        [Serializable] class Feature { public string type; public float s_start, length; }
        [Serializable] class Level { public Trigger[] triggers; public Kicker[] kickers; public Feature[] features; }
        Feature loop;
        public bool InLoop => loop != null && Distance >= loop.s_start && Distance <= loop.s_start + loop.length;
        struct Sample { public Vector3 center, up, tangent; public float width; }
        Sample[] samples;
        Level level;
        int index;
        readonly List<GameObject> collected = new List<GameObject>();
        public int Cartridges => collected.Count;
        public bool Boosting => Time.time < boostUntil;
        float boostUntil;

        public bool Outside(Vector3 position)
        {
            Vector3 offset = position - Center;
            return Mathf.Abs(Vector3.Dot(offset, Vector3.Cross(Up, Forward))) > Width + 7f
                || Vector3.Dot(offset, Up) < -8f;
        }
        public void Touch(Collider other)
        {
            if (other.name.StartsWith("Pickup_Cartridge_") && other.gameObject.activeSelf)
            {
                collected.Add(other.gameObject);
                other.gameObject.SetActive(false);
            }
            else if (other.name.StartsWith("BoostPad_")) boostUntil = Time.time + 3;
        }
        public void Restart()
        {
            foreach (var pickup in collected) pickup.SetActive(true);
            collected.Clear();
            boostUntil = 0;
        }
        public float Distance { get; private set; }
        public Vector3 Center { get; private set; }
        public Vector3 Up { get; private set; }
        public Vector3 Forward { get; private set; }
        public float Width { get; private set; }
        public Quaternion Rotation => Quaternion.LookRotation(Forward, Up);
        public float Finish => level.triggers[level.triggers.Length - 1].s;

        public void Initialize()
        {
            level = JsonUtility.FromJson<Level>(levelData.text);
            loop = Array.Find(level.features, feature => feature.type == "loop");
            using (var reader = new BinaryReader(new MemoryStream(frames.bytes)))
            {
                // Seven little-endian floats per metre: center, surface normal, half-width.
                samples = new Sample[reader.BaseStream.Length / 28];
                for (int i = 0; i < samples.Length; i++)
                {
                    Vector3 center = ReadVector(reader);
                    samples[i] = new Sample { center = center, up = ReadVector(reader), width = reader.ReadSingle() };
                }
            }
            for (int i = 0; i < samples.Length; i++)
                samples[i].tangent = (samples[Mathf.Min(i + 1, samples.Length - 1)].center
                    - samples[Mathf.Max(i - 1, 0)].center).normalized;
            ResetTo(level.triggers[0].s);
        }
        static Vector3 ReadVector(BinaryReader reader) => new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        public Vector3 ResetTo(float distance)
        {
            index = Mathf.Clamp(Mathf.FloorToInt(distance), 0, samples.Length - 2);
            SampleSegment(0);
            return Center + Up * .85f;
        }
        public void Locate(Vector3 position)
        {
            // Stay on the current branch when the loop crosses back over the entrance.
            float best = float.PositiveInfinity, fraction = 0;
            int nearest = index;
            for (int i = Mathf.Max(0, index - 5); i <= Mathf.Min(samples.Length - 2, index + 5); i++)
            {
                Vector3 edge = samples[i + 1].center - samples[i].center;
                float t = Mathf.Clamp01(Vector3.Dot(position - samples[i].center, edge) / edge.sqrMagnitude);
                float error = (position - samples[i].center - edge * t).sqrMagnitude;
                if (error < best) { best = error; nearest = i; fraction = t; }
            }
            index = nearest;
            SampleSegment(fraction);
        }
        void SampleSegment(float t)
        {
            var a = samples[index];
            var b = samples[index + 1];
            Distance = index + t;
            Center = Vector3.Lerp(a.center, b.center, t);
            Up = Vector3.Lerp(a.up, b.up, t).normalized;
            Forward = Vector3.ProjectOnPlane(Vector3.Lerp(a.tangent, b.tangent, t), Up).normalized;
            Width = Mathf.Lerp(a.width, b.width, t);
        }
        public float Checkpoint()
        {
            for (int i = level.triggers.Length - 2; i > 0; i--)
                if (Distance >= level.triggers[i].s) return level.triggers[i].s;
            return level.triggers[0].s;
        }
        public int JumpIndex(Vector3 position)
        {
            float lateral = Mathf.Abs(Vector3.Dot(position - Center, Vector3.Cross(Up, Forward)));
            for (int i = 0; i < level.kickers.Length; i++)
            {
                var k = level.kickers[i];
                if (Distance >= k.s && Distance <= k.s + k.length + 2 && lateral <= k.width * .5f) return i + 1;
            }
            return 0;
        }
    }
}
