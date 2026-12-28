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
    internal const float RequiredTravel = .07f;
    readonly (float time, Vector3 eye, float y)[] window = new (float,Vector3,float)[40];
    readonly float[] heights = new float[40];

    internal void Reset()
    {
        Samples = 0;
        Travel = 0;
    }

    internal static bool TryAlignment(Vector2 saved, Vector2 observed, out float angle)
    {
        angle = Mathf.Atan2(observed.y,observed.x)-Mathf.Atan2(saved.y,saved.x);
        return saved.magnitude >= .025f && observed.magnitude >= .025f &&
            Mathf.Abs(saved.magnitude-observed.magnitude) <= Mathf.Min(.025f,saved.magnitude*.1f);
    }

    internal static bool PoseJump(float elapsed,float distance) =>
        elapsed >= 0 && distance > .12f+3f*elapsed;

    internal bool Observe(bool same,float now,Vector3 eye,float height)
    {
        if (!same || (Samples>0 && now-window[Samples-1].time>1.25f)) Reset();
        int skip = 0;
        while (skip < Samples && (Samples-skip >= window.Length || now-window[skip].time > 3)) skip++;
        if (skip>0)
        {
            Samples -= skip;
            System.Array.Copy(window,skip,window,0,Samples);
        }
        if (Samples == 0 || now-window[Samples-1].time >= .06f)
            window[Samples++] = (now,eye,height);

        for (int i=0;i<Samples;i++) heights[i]=window[i].y;
        System.Array.Sort(heights,0,Samples);
        float median = heights[Samples/2];
        int good = 0;
        Travel = 0;
        float start = now;
        Vector3 origin = default;
        for (int i=0;i<Samples;i++)
        {
            var sample = window[i];
            if (Mathf.Abs(sample.y-median) > .008f) continue;
            if (good++ == 0) { start=sample.time; origin=sample.eye; }
            var delta = sample.eye-origin;
            delta.y=0;
            Travel=Mathf.Max(Travel,delta.magnitude);
        }
        return Mathf.Abs(height-median)<=.008f && good>=8 && good*4>=Samples*3 &&
            now-start>=1f && Travel>=RequiredTravel;
    }
}
