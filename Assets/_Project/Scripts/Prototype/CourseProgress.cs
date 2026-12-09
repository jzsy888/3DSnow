using UnityEngine;

namespace SnowGame.Prototype
{
    // Swept crossing rather than trigger overlap: a fast frame cannot skip a gate.
    public sealed class CourseProgress
    {
        public readonly float[] GateZ = { 60, 110, 170, 260, 310, 365, 460, 510, 555, 590 };
        public readonly float[] GateX = { -4, 4, -4, 4, -4, 4, -4, 4, -4, 4 };
        public readonly int[] Results = new int[10]; // 0 pending, 1 passed, -1 missed
        public const float HalfWidth = 3.5f;
        public int Next { get; private set; }
        public int Passed { get; private set; }
        public int Missed { get; private set; }
        public float Penalty { get { return Missed * 3; } }
        public void Reset() { Next = Passed = Missed = 0; System.Array.Clear(Results, 0, Results.Length); }
        public void Advance(Vector3 from, Vector3 to)
        {
            if (to.z <= from.z) return;
            while (Next < GateZ.Length && to.z >= GateZ[Next])
            {
                float z = GateZ[Next];
                float t = Mathf.Clamp01((z - from.z) / (to.z - from.z));
                var crossing = Vector3.Lerp(from, to, t);
                float height = crossing.y - PrototypeGame.Height(z);
                bool passed = from.z <= z && Mathf.Abs(crossing.x - GateX[Next]) <= HalfWidth
                    && height >= -.2f && height <= 5;
                Results[Next++] = passed ? 1 : -1;
                if (passed) Passed++; else Missed++;
            }
        }
    }
}
