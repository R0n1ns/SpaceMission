using System;
using System.Collections.Generic;
using UnityEngine;

internal sealed class StationField
{
    internal readonly HashSet<Vector2Int> Cells = new(), Starts = new();
    internal Vector2Int Preferred;
    internal Vector3 Center, Right;
    internal float Step;
    internal Vector2[] Outline;

    // AR boundaries arrive in winding order. Manual points may arrive in any order.
    internal static StationField Fit(Vector2[] input, float y, bool manual, Vector2Int[] layout = null)
    {
        if (input.Length < 3 || (manual && input.Length != 4)) return null;
        var points = (Vector2[])input.Clone();
        var mean = Vector2.zero;
        foreach (var p in points) mean += p;
        mean /= points.Length;
        if (manual)
            Array.Sort(points, (a,b) => Math.Atan2(a.y-mean.y,a.x-mean.x)
                .CompareTo(Math.Atan2(b.y-mean.y,b.x-mean.x)));
        Vector2 axis = default;
        for (int i=0; i<points.Length; i++)
        {
            var edge = points[(i+1)%points.Length] - points[i];
            var next = points[(i+2)%points.Length] - points[(i+1)%points.Length];
            if (manual && (edge.magnitude < .025f || edge.x*next.y-edge.y*next.x < .0005f))
                return null;
            if (edge.sqrMagnitude > axis.sqrMagnitude) axis = edge;
        }
        axis.Normalize();
        StationField best = null;
        void TryAxis(Vector2 direction)
        {
            var f = FitAxis((Vector2[])points.Clone(),y,mean,direction,layout);
            if (f == null) return;
            if (best == null || f.Step > best.Step+.0001f ||
                (Mathf.Abs(f.Step-best.Step)<.0001f && f.Cells.Count>best.Cells.Count)) best=f;
        }
        TryAxis(axis);
        TryAxis(Vector2.right);
        if (manual)
            for (int i=0;i<4;i++) TryAxis((points[(i+1)%4]-points[i]).normalized);
        return best;
    }

    static StationField FitAxis(Vector2[] points,float y,Vector2 mean,Vector2 axis,Vector2Int[] layout)
    {
        var forward = new Vector2(-axis.y,axis.x);
        var min = Vector2.positiveInfinity;
        var max = Vector2.negativeInfinity;
        for (int i=0; i<points.Length; i++)
        {
            var delta = points[i]-mean;
            points[i] = new Vector2(Vector2.Dot(delta,axis),Vector2.Dot(delta,forward));
            min = Vector2.Min(min, points[i]);
            max = Vector2.Max(max, points[i]);
        }
        var mid = (min+max)*.5f;
        var origin = mean + axis*mid.x + forward*mid.y;
        for (int i=0; i<points.Length; i++) points[i] -= mid;
        var field = new StationField { Center = new Vector3(origin.x,y,origin.y),
            Right = new Vector3(axis.x,0,axis.y), Outline = points };
        var span = max-min;
        // Reject non-convex inputs rather than filling across a missing region.
        int sign = 0;
        for (int i=0; i<points.Length; i++)
        {
            var edge = points[(i+1)%points.Length]-points[i];
            var next = points[(i+2)%points.Length]-points[(i+1)%points.Length];
            float cross = edge.x*next.y-edge.y*next.x;
            if (Mathf.Abs(cross)<1e-8f) continue;
            if (sign*cross<0) return null;
            sign = Math.Sign(cross);
        }
        if (sign == 0) return null;
        float width = Mathf.Min(span.x,span.y);
        for (int n=5; n<=65; n+=2)
        {
            field.Step = width/n;
            if (field.Step < .015f || span.x*span.y > 12000*field.Step*field.Step) break;
            StationField best = null;
            for (int shift=0;shift<4;shift++)
            {
                var move = new Vector2(shift%2,shift/2)*(.5f*field.Step);
                var offset = axis*move.x+forward*move.y;
                var variant = new StationField { Step=field.Step, Right=field.Right,
                    Center=field.Center+new Vector3(offset.x,0,offset.y), Outline=new Vector2[points.Length] };
                for (int i=0;i<points.Length;i++) variant.Outline[i]=points[i]-move;
                variant.Fill(span);
                if ((best==null || variant.Cells.Count>best.Cells.Count) && variant.FindStart(layout))
                    best=variant;
            }
            if (best!=null) return best;
        }
        return null;
    }

    void Fill(Vector2 span)
    {
        Cells.Clear();
        Starts.Clear();
        var extent = Vector2Int.FloorToInt(span/(2*Step));
        float half = Step*.5f - .000001f;
        for (int x=-extent.x; x<=extent.x; x++)
        for (int z=-extent.y; z<=extent.y; z++)
        {
            var center = new Vector2(x*Step,z*Step);
            int winding = 0;
            bool valid = true;
            for (int j=0; j<Outline.Length; j++)
                if (!SurfaceFootprint.InsideEdge(Outline[j],Outline[(j+1)%Outline.Length],
                    center,new Vector2(half,0),new Vector2(0,half),ref winding))
                { valid = false; break; }
            if (valid && winding != 0) Cells.Add(new Vector2Int(x,z));
        }
    }

    bool FindStart(Vector2Int[] layout)
    {
        var seen = new HashSet<Vector2Int>();
        var region = new List<Vector2Int>();
        void Visit(Vector2Int cell)
        {
            if (Cells.Contains(cell) && seen.Add(cell)) region.Add(cell);
        }
        int best = int.MaxValue;
        foreach (var seed in Cells)
        {
            if (seen.Contains(seed)) continue;
            region.Clear();
            Visit(seed);
            for (int i=0; i<region.Count; i++)
            {
                var cell = region[i];
                Visit(cell+Vector2Int.left);
                Visit(cell+Vector2Int.right);
                Visit(cell+Vector2Int.up);
                Visit(cell+Vector2Int.down);
            }
            if (region.Count < 4) continue;
            foreach (var cell in region)
            {
                Starts.Add(cell);
                if (cell.sqrMagnitude >= best) continue;
                bool fits = true;
                if (layout != null)
                    foreach (var delta in layout)
                        if (!Cells.Contains(cell+delta)) { fits = false; break; }
                if (!fits) continue;
                Preferred = cell;
                best = cell.sqrMagnitude;
            }
        }
        return best != int.MaxValue;
    }
}
