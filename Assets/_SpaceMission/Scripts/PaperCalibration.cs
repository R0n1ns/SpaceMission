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

    // Horizontal table. A and B span a measured front edge, C chooses depth.
    // Rays can come from different frames, so retain every camera origin.
    internal static bool Table(Ray a, Ray b, Ray c, float width,
        out Vector3 center, out Vector3 right, out float depth)
    {
        center = right = default;
        depth = 0;
        if (width < 0.15f || width > 2f || a.direction.y > -0.22f ||
            b.direction.y > -0.22f || c.direction.y > -0.22f) return false;
        float best = float.MaxValue;
        for (int mm = 150; mm <= 2000; mm++)
        {
            float y = a.origin.y - mm * 0.001f;
            if (b.origin.y <= y || c.origin.y <= y) continue;
            var start = AtHeight(a, y);
            var across = AtHeight(b, y) - start;
            float error = Mathf.Abs(across.magnitude - width);
            if (error >= best || error > 0.004f) continue;
            var axis = across.normalized;
            var forward = Vector3.Cross(axis, Vector3.up);
            var away = AtHeight(c, y) - start;
            float length = Vector3.Dot(away, forward);
            if (length < 0.12f || length > 2f ||
                Mathf.Abs(Vector3.Dot(away, axis)) > width * 0.35f) continue;
            best = error;
            right = axis;
            depth = length;
            center = start + (axis * width + forward * length) * 0.5f;
        }
        return depth > 0;
    }
}
