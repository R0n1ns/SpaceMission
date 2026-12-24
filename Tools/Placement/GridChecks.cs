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
