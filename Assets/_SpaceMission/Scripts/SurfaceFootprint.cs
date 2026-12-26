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
