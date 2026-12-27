"""Measure grid drift on a planar tabletop from manually labelled screenshots."""
import argparse
import csv
import math


def transform(refs, width, height):
    # Homography from four observed pixel positions to the physical rectangle.
    rows = []
    for (x, y), (u, v) in zip(refs, [(0, 0), (width, 0), (width, height), (0, height)]):
        rows.append([x, y, 1, 0, 0, 0, -u*x, -u*y, u])
        rows.append([0, 0, 0, x, y, 1, -v*x, -v*y, v])
    for i in range(8):
        pivot = max(range(i, 8), key=lambda j: abs(rows[j][i]))
        rows[i], rows[pivot] = rows[pivot], rows[i]
        scale = rows[i][i]
        if abs(scale) < 1e-10:
            raise ValueError("Degenerate reference rectangle")
        rows[i] = [v / scale for v in rows[i]]
        for j in range(8):
            if j != i:
                rows[j] = [a-rows[j][i]*b for a, b in zip(rows[j], rows[i])]
    a, b, c, d, e, f, g, h = [row[-1] for row in rows]

    def project(x, y):
        w = g*x+h*y+1
        return ((a*x+b*y+c)/w, (d*x+e*y+f)/w)
    return project


def measure(rows, width, height):
    if min(width, height) <= 0 or len(rows) < 2:
        raise ValueError("Need positive dimensions in mm and at least two frames")
    result = []
    for row in rows:
        if len(row) != 18 or not all(map(math.isfinite, row)):
            raise ValueError("Expected 9 finite pixel pairs per frame")
        points = list(zip(row[::2], row[1::2]))
        project = transform(points[:4], width, height)
        result.append([project(*p) for p in points[4:]])
    return [max(math.dist(frame[i], result[0][i]) for frame in result) for i in range(5)]


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("csv")
    parser.add_argument("width_mm", type=float)
    parser.add_argument("height_mm", type=float)
    args = parser.parse_args()
    with open(args.csv, newline="", encoding="utf-8-sig") as file:
        frames = [list(map(float, row)) for row in csv.reader(file) if row]
    maxima = measure(frames, args.width_mm, args.height_mm)
    print("Drift in mm (center and four points)", *[round(v, 3) for v in maxima])
    print("Maximum excluding measurement uncertainty (mm)", round(max(maxima), 3))
