using System;
// GridData.cs adapted for 1x1 modules. MIT, see ThirdParty/Placement/GridPlacement.txt.
using System.Collections.Generic;
using UnityEngine;

internal sealed class MissionGridData
{
    readonly Dictionary<Vector2Int, PlacementData> placedObjects = new();

    public bool Contains(Vector2Int cell) => placedObjects.ContainsKey(cell);
    public void Clear() => placedObjects.Clear();

    public void AddObjectAt(Vector2Int cell, int id, int index)
    {
        if (!placedObjects.TryAdd(cell, new PlacementData(id, index)))
            throw new InvalidOperationException($"Cell {cell} already occupied.");
    }

    public void RemoveObjectAt(Vector2Int cell) => placedObjects.Remove(cell);

    readonly struct PlacementData
    {
        public readonly int ID, PlacedObjectIndex;
        public PlacementData(int id, int index) => (ID, PlacedObjectIndex) = (id, index);
    }
}
