using System;
using UnityEngine;

// Run with TestGrid.ps1 outside Unity. No AR device required.
static class GridChecks
{
    static void Check(bool success, string message)
    {
        if (!success) throw new Exception(message);
    }

    static void Main()
    {
        foreach (bool reverse in new[] { false, true })
        {
            Vector2[] outline = { new(-1,-1), new(1,-1), new(1,1), new(-1,1) };
            if (reverse) Array.Reverse(outline);
            bool Fits(float x, float y, float axis, float diagonal)
            {
                int winding = 0;
                for (int i = 0; i < 4; i++)
                    if (!SurfaceFootprint.InsideEdge(outline[i], outline[(i+1)%4],
                            new Vector2(x,y), new Vector2(axis,diagonal), new Vector2(-diagonal,axis),
                            ref winding)) return false;
                return true;
            }
            Check(Fits(0.8f,0,0.17f,0), "Valid cell rejected");
            Check(!Fits(0.9f,0,0.17f,0), "Overhang accepted");
            Check(!Fits(0.8f,0,0.12f,0.12f), "Rotated corner accepted");
            Check(!Fits(0,-2,0.17f,0), "Outside polygon accepted");
        }
        Console.WriteLine("PASS: plane edges, rotation, both windings");
        var grid = new MissionGridData();
        var cells = new[] { Vector2Int.zero, Vector2Int.right, Vector2Int.down, Vector2Int.left };
        for (int i = 0; i < cells.Length; i++)
        {
            Check(!grid.Contains(cells[i]), "Unexpected occupied cell");
            grid.AddObjectAt(cells[i], i, i);
            Check(grid.Contains(cells[i]), "Missing placement");
        }

        bool rejected = false;
        try { grid.AddObjectAt(cells[0], 3, 4); }
        catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "Overlap accepted");
        grid.RemoveObjectAt(cells[3]);
        Check(!grid.Contains(cells[3]) && grid.Contains(cells[0]), "Undo changed wrong cells");
        grid.AddObjectAt(cells[3], 3, 3);
        grid.Clear();
        foreach (var cell in cells) Check(!grid.Contains(cell), "Reset left occupied cells");
        Console.WriteLine("PASS: four modules, overlap, undo, re-placement, reset");
    }
}
