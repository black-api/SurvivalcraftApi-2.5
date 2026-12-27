using System;
using System.Collections.Generic;
using Engine;

namespace Game;

public sealed class FurnitureBuildSession {
    public int Id;

    public readonly FurnitureDesign Design;

    public readonly FurnitureDesign SourceDesign;

    public readonly Dictionary<Point3, int> ScannedCells;

    public readonly CellFace Start;

    public readonly int StartValue;

    public readonly bool IsValid;

    public FurnitureBuildSession(FurnitureDesign design, FurnitureDesign sourceDesign, Dictionary<Point3, int> scannedCells, CellFace start, int startValue, bool isValid) {
        if (design == null) {
            throw new ArgumentNullException("design");
        }
        if (scannedCells == null) {
            throw new ArgumentNullException("scannedCells");
        }
        Design = design;
        SourceDesign = sourceDesign;
        ScannedCells = scannedCells;
        Start = start;
        StartValue = startValue;
        IsValid = isValid;
    }

    public bool Replay(IReadOnlyList<FurnitureOpData> ops) {
        if (ops == null) {
            throw new ArgumentNullException("ops");
        }
        if (ops.Count > 1024) {
            return false;
        }
        for (int i = 0; i < ops.Count; i++) {
            if (!FurnitureDesignEdits.Apply(Design, SourceDesign, ops[i])) {
                return false;
            }
        }
        return true;
    }

    public bool AreScannedCellsUnchanged(Func<Point3, int> getCellValue) {
        foreach (KeyValuePair<Point3, int> scannedCell in ScannedCells) {
            if ((getCellValue(scannedCell.Key) & -15361) != (scannedCell.Value & -15361)) {
                return false;
            }
        }
        return true;
    }

    public bool AreScannedCellsUnchanged(Func<int, int, int, int> getCellValue) {
        foreach (KeyValuePair<Point3, int> scannedCell in ScannedCells) {
            if ((getCellValue(scannedCell.Key.X, scannedCell.Key.Y, scannedCell.Key.Z) & -15361) != (scannedCell.Value & -15361)) {
                return false;
            }
        }
        return true;
    }
}
