using System;
using System.Linq;
using Engine;

namespace Game;

public static class FurnitureDesignEdits {
    public static int CountTriangles(FurnitureDesign design) {
        static int CountMesh(BlockMesh mesh) => mesh?.Indices.Count / 3 ?? 0;

        static int CountGeometry(FurnitureGeometry geometry) =>
            geometry.SubsetOpaqueByFace.Sum(CountMesh)
            + geometry.SubsetAlphaTestByFace.Sum(CountMesh)
            + geometry.SubsetTransparentByFace.Sum(CountMesh);

        FurnitureGeometry geometry = design.Geometry;
        return CountGeometry(geometry) + (geometry.Draws?.Values.Sum(CountGeometry) ?? 0);
    }

    public static bool IsShiftPossible(FurnitureDesign design, Point3 delta) {
        int resolution = design.Resolution;
        Box box = design.Box;
        int num = box.Left + delta.X;
        int num2 = box.Top + delta.Y;
        int num3 = box.Near + delta.Z;
        if (num < 0 || num2 < 0 || num3 < 0) {
            return false;
        }
        if (num + box.Width <= resolution && num2 + box.Height <= resolution) {
            return num3 + box.Depth <= resolution;
        }
        return false;
    }

    public static bool IsDecreaseResolutionPossible(FurnitureDesign design) {
        int resolution = design.Resolution;
        if (resolution < 3) {
            return false;
        }
        Box box = design.Box;
        return Math.Max(box.Width, Math.Max(box.Height, box.Depth)) < resolution;
    }

    public static void DecreaseResolution(FurnitureDesign design) {
        if (IsDecreaseResolutionPossible(design)) {
            int resolution = design.Resolution;
            Point3 zero = Point3.Zero;
            Box box = design.Box;
            if (box.Left + box.Width >= resolution) {
                zero.X = -1;
            }
            if (box.Top + box.Height >= resolution) {
                zero.Y = -1;
            }
            if (box.Near + box.Depth >= resolution) {
                zero.Z = -1;
            }
            design.Shift(zero);
            design.Resize(resolution - 1);
        }
    }

    public static bool IsIncreaseResolutionPossible(FurnitureDesign design) {
        return design.Resolution < 16;
    }

    public static void IncreaseResolution(FurnitureDesign design) {
        if (design.Resolution < 16) {
            design.Resize(design.Resolution + 1);
        }
    }

    public static bool Apply(FurnitureDesign design, FurnitureDesign sourceDesign, FurnitureOpData op) {
        switch (op.Op) {
        case FurnitureOp.Mirror:
            if ((uint)op.Axis > 2u) {
                return false;
            }
            design.Mirror(op.Axis);
            return true;
        case FurnitureOp.Rotate:
            if ((uint)op.Axis > 2u) {
                return false;
            }
            design.Rotate(op.Axis, 1);
            return true;
        case FurnitureOp.Shift:
            long distance = Math.Abs((long)op.Delta.X) + Math.Abs((long)op.Delta.Y) + Math.Abs((long)op.Delta.Z);
            if (distance != 1 || !IsShiftPossible(design, op.Delta)) {
                return false;
            }
            design.Shift(op.Delta);
            return true;
        case FurnitureOp.Resize: {
            int resolution = design.Resolution;
            if (op.Value == resolution + 1 && resolution < 16) {
                IncreaseResolution(design);
                return true;
            }
            if (op.Value == resolution - 1 && IsDecreaseResolutionPossible(design)) {
                DecreaseResolution(design);
                return true;
            }
            return false;
        }
        case FurnitureOp.SetName:
            return TrySetName(design, op.Text);
        case FurnitureOp.RenameSource:
            if (sourceDesign != null) {
                return TrySetName(sourceDesign, op.Text);
            }
            return false;
        default:
            return false;
        }
    }

    public static bool TrySetName(FurnitureDesign design, string name) {
        if (name == null || name.Length > 20 || !FurnitureDesign.IsValidName(name)) {
            return false;
        }
        design.Name = name;
        return true;
    }
}
