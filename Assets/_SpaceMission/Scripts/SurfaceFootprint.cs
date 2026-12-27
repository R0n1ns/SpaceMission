using UnityEngine;

// A convex ARCore boundary contains the square if all four corners
// stay on the same side of each directed edge, for either winding.
internal static class SurfaceFootprint
{
    internal static bool InsideEdge(Vector2 a, Vector2 b, Vector2 center,
        Vector2 halfRight, Vector2 halfForward, ref int winding)
    {
        var edge = b - a;
        if (edge.sqrMagnitude < 1e-10f) return true;
        var normal = new Vector2(-edge.y, edge.x);
        float distance = Vector2.Dot(normal, center - a);
        float radius = Mathf.Abs(Vector2.Dot(normal, halfRight)) +
                       Mathf.Abs(Vector2.Dot(normal, halfForward));
        int side = distance >= 0 ? 1 : -1;
        if (winding == 0) winding = side;
        return side == winding && Mathf.Abs(distance) >= radius;
    }
}

// Session timestamps are in seconds. Distances are in Unity world metres.
internal sealed class SurfaceHistory
{
    internal int Samples { get; private set; }
    internal float Travel { get; private set; }
    float start, last, elevation;
    Vector3 origin;

    internal static bool PoseJump(float elapsed,float distance) =>
        elapsed >= 0 && distance > .12f+3f*elapsed;

    internal bool Observe(bool same,float now,Vector3 eye,float height)
    {
        if (!same || Samples == 0 || now-last > .45f || Mathf.Abs(elevation-height) > .008f)
        {
            start = last = now;
            elevation = height;
            origin = eye;
            Travel = 0;
            Samples = 1;
            return false;
        }
        if (now > last) Samples++;
        last = now;
        var delta = eye-origin;
        delta.y = 0;
        Travel = Mathf.Max(Travel,delta.magnitude);
        return Samples >= 8 && now-start >= 1.2f && Travel >= .12f;
    }
}
