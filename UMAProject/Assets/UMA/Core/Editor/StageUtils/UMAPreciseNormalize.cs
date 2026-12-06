using UnityEngine;

namespace UMA
{
    /// <summary>
    /// Normalizing that keeps the direction of very short vectors.
    /// </summary>
    /// <remarks>
    /// <see cref="Vector3.Normalize()"/> and <see cref="Vector3.normalized"/> return zero for any vector
    /// shorter than 1e-5. A face normal taken from a triangle's cross product is that short when the
    /// triangle's edges are about 3 mm or less, which is most of the head and inner mouth, so the
    /// brushes lost their direction there and were drawn edge-on. Only a truly zero vector gives zero here.
    /// </remarks>
    internal static class UMAPreciseNormalize
    {
        public static Vector3 Normalize(Vector3 value)
        {
            float length = Mathf.Sqrt((value.x * value.x) + (value.y * value.y) + (value.z * value.z));
            return length > 1e-30f ? value / length : Vector3.zero;
        }

        /// <summary>The unit normal of triangle (a, b, c), Unity winding; zero only for a zero-area triangle.</summary>
        public static Vector3 FaceNormal(Vector3 a, Vector3 b, Vector3 c)
        {
            return Normalize(Vector3.Cross(b - a, c - a));
        }
    }
}
