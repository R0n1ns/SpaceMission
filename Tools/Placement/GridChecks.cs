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
        Check(SurfaceHistory.TryAlignment(new Vector2(.3f,0),new Vector2(0,.3f),out float yaw)
            && Mathf.Abs(yaw-Mathf.PI/2)<.0001f,"recover rotation");
        Check(!SurfaceHistory.TryAlignment(Vector2.right*.3f,Vector2.right*.5f,out _),"reject wrong edge");
        Check(!SurfaceHistory.TryAlignment(Vector2.zero,Vector2.zero,out _),"reject missing edge");
        var history = new SurfaceHistory();
        for (int i=0; i<16; i++)
            Check(!history.Observe(true,i*.1f,Vector3.up*i*.03f,.7f),"vertical motion alone");
        Check(history.Observe(true,1.6f,Vector3.right*.14f,.701f),"lateral observation");
        Check(!history.Observe(true,1.7f,Vector3.zero,.73f) && history.Samples>1,"reject outlier without losing progress");
        Check(history.Observe(true,2.4f,Vector3.right*.08f,.7f),"brief gap after outlier");
        Check(!history.Observe(true,3.8f,Vector3.right,.7f) && history.Samples==1,"stale hit");
        Check(!history.Observe(false,4f,Vector3.right,.73f) && history.Samples==1,"changed plane");
        Check(SurfaceHistory.PoseJump(.531f,4.99f),"recorded tracking jump");
        Check(!SurfaceHistory.PoseJump(.1f,.12f),"normal motion");
        history.Reset();
        for (int i=0;i<20;i++)
        {
            bool valid=history.Observe(true,i*.1f,Vector3.right*(.01f*i),i%2==0 ? .7f : .76f);
            Check(!valid,"alternating floor and table must not confirm");
        }
        history.Reset();
        bool confirmed=false;
        for (int i=0;i<20;i++)
        {
            bool outlier=i==4 || i==10 || i==14;
            confirmed=history.Observe(true,i*.1f,Vector3.right*(.005f*i),outlier ? .85f : .7f);
            if (outlier) Check(!confirmed,"current outlier must block placement");
        }
        Check(confirmed,"recover after intermittent height errors");
        for (int i=20;i<90;i++) history.Observe(true,i*.1f,Vector3.right*.095f,.7f);
        Check(history.Travel<.001f,"expire old movement");
        Console.WriteLine("PASS: plane history and pose discontinuity");
        Vector2[] corners = { new(0,0),new(.7f,0),new(.7f,.5f),new(0,.5f) };
        void Permute(int index)
        {
            if (index == 4)
            {
                var field = StationField.Fit(corners, .2f, true);
                Check(field != null && field.Cells.Count == 35 && field.Starts.Count == 35, "all full cells");
                Check(field.Preferred == Vector2Int.zero, "central suggestion");
                return;
            }
            for (int i=index; i<4; i++)
            {
                (corners[index],corners[i]) = (corners[i],corners[index]);
                Permute(index+1);
                (corners[index],corners[i]) = (corners[i],corners[index]);
            }
        }
        Permute(0);
        Check(StationField.Fit(corners,0,true,new[]{ new Vector2Int(0,8) }).Step < .1f,"resize to restore");
        corners[2] = new Vector2(.1f,.1f);
        Check(StationField.Fit(corners,0,true)==null,"interior corner");
        corners[2] = corners[1];
        Check(StationField.Fit(corners,0,true)==null,"duplicate corner");
        Check(StationField.Fit(new Vector2[]{new(0,0),new(.8f,0),new(.6f,.4f),new(.1f,.4f)},0,true)!=null,"trapezoid");
        Check(StationField.Fit(new Vector2[]{new(0,0),new(.8f,0),new(.8f,.02f),new(0,.02f)},0,true)==null,"narrow field");
        Check(StationField.Fit(new Vector2[]{new(0,0),new(1,0),new(.2f,.2f),new(0,1)},0,false)==null,"concave");
        Console.WriteLine("Field permutations, fitting and invalid corners passed");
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
        foreach (float height in new[] { 0.32f, 0.65f, 1.1f })
        {
            var origin = new Vector3(0, height, -0.12f);
            var left = new Vector3(-0.1485f, 0, -0.105f);
            var a = new Ray(origin, left - origin);
            var moved = origin + new Vector3(0.025f, 0.015f, 0);
            var b = new Ray(moved, left + Vector3.right * 0.297f - moved);
            var c = new Ray(origin, left + Vector3.forward * 0.21f - origin);
            Check(PaperCalibration.Solve(a,b,c,out var center,out var axis)
                && center.magnitude < 0.002f && axis.x > 0.99f, "Wrong paper pose");
            Check(!PaperCalibration.Solve(a,c,b,out _,out _), "Reversed corners accepted");
            Check(!PaperCalibration.Solve(a,b,b,out _,out _), "Duplicate corners accepted");
        }
        Console.WriteLine("PASS: A4 height, camera movement, corner order and duplicates");
        foreach (float width in new[] { 0.25f, 0.60f, 1.20f })
        {
            var eye = new Vector3(0, 0.68f, -0.2f);
            var edge = new Vector3(-width/2, 0, -0.18f);
            var moved = eye + Vector3.right * 0.02f;
            var a = new Ray(eye, edge-eye);
            var b = new Ray(moved, edge + Vector3.right * width - moved);
            var c = new Ray(eye, edge + Vector3.forward * 0.36f - eye);
            Check(PaperCalibration.Table(a,b,c,width,out var center,out _,out float depth)
                && center.magnitude < 0.002f && Mathf.Abs(depth-0.36f)<0.002f, "Wrong table pose");
            Check(!PaperCalibration.Table(a,b,b,width,out _,out _,out _), "Zero depth accepted");
            Check(!PaperCalibration.Table(b,a,c,width,out _,out _,out _), "Reversed edge accepted");
        }
        Console.WriteLine("PASS: arbitrary table widths, depth, camera motion and invalid points");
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
