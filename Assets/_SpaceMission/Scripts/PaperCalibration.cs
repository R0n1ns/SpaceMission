using UnityEngine;

// Intersect three camera rays with a horizontal plane. Find its height by
// fitting the three measured edges to the known A4 triangle, in metres.
internal static class PaperCalibration
{
    internal const float Width = 0.297f, Depth = 0.210f;
    internal static Vector3 AtHeight(Ray ray, float y) =>
        ray.origin + ray.direction * ((y - ray.origin.y) / ray.direction.y);

    static float Square(float x) => x * x;

    internal static bool Solve(Ray a, Ray b, Ray c, out Vector3 center, out Vector3 right)
    {
        center = right = default;
        if (a.direction.y > -0.35f || b.direction.y > -0.35f || c.direction.y > -0.35f)
            return false;
        float best = float.MaxValue;
        float diagonal = Mathf.Sqrt(Width * Width + Depth * Depth);
        for (int mm = 180; mm <= 1500; mm++)
        {
            float y = a.origin.y - mm * 0.001f;
            if (b.origin.y <= y || c.origin.y <= y) continue;
            var start = AtHeight(a, y);
            var across = AtHeight(b, y) - start;
            var away = AtHeight(c, y) - start;
            if (Vector3.Cross(away, across).y <= 0) continue;
            float error = Square(across.magnitude - Width) + Square(away.magnitude - Depth)
                + Square((across - away).magnitude - diagonal);
            if (error >= best) continue;
            best = error;
            right = across.normalized;
            center = start + (right * Width + Vector3.Cross(right, Vector3.up) * Depth) * 0.5f;
        }
        return best < Square(0.022f);
    }
}
