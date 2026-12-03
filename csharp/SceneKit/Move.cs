namespace SceneKit;

/// <summary>Move nodes by a world-space offset (metres). A plain transform gets the offset in its own matrix; an
/// OpenFlight group gets a matrix like the reader gives groups with a matrix record; any other node is wrapped in a
/// new transform ("FLT Matrix" around an OpenFlight record, so the matrix lands on that record when saved as .flt;
/// "osg::MatrixTransform" otherwise). Under a rotated or scaled parent the offset still holds in the world.</summary>
public static class Move
{
    /// <summary>Moves every node of <paramref name="nodes"/> by <paramref name="offset"/> (x, y, z in metres, world).
    /// <paramref name="parents"/> is the analysis' parent map. Nodes that cannot be moved are skipped with a reason
    /// in the returned list; the moved count is returned too.</summary>
    public static (int moved, List<string> skipped) Translate(Scene scene, IReadOnlyList<Node> nodes,
        IReadOnlyDictionary<Node, List<Node>> parents, double[] offset)
    {
        var skipped = new List<string>();
        int moved = 0;
        var chosen = new HashSet<Node>(nodes, ReferenceEqualityComparer.Instance);
        foreach (var n in chosen)
        {
            if (HasChosenAncestor(n, chosen, parents)) continue;   // moves along with that ancestor
            if (WhyNot(scene, n, parents) is { } why) { skipped.Add($"{Label(n)}: {why}"); continue; }
            var parent = parents[n][0];
            var pw = SoftRender.ParentMatrix(n, parents);
            var inv = Mat.Invert(pw)!;
            var t = Mat.Identity();
            t[3] = offset[0]; t[7] = offset[1]; t[11] = offset[2];
            var local = Mat.Mul(Mat.Mul(inv, t), pw);   // the world offset seen from the parent's frame

            if (n.Matrix != null && n.Cls is "osg::MatrixTransform" or "FLT Matrix" or "FLT Group")
            {
                n.Matrix = Mat.Mul(local, n.Matrix);
                n.Mark("matrix");
            }
            else if (n.Matrix == null && n.Cls == "FLT Group" && n.Src is FltFile.Rec)
            {
                n.Kind = Kind.Transform;
                n.Matrix = local;
                n.Mark("matrix");
            }
            else
            {
                string cls = n.Src is FltFile.Rec && n.Kind != Kind.Geometry ? "FLT Matrix" : "osg::MatrixTransform";
                var wrap = new Node(Kind.Transform, cls, n.Name) { Matrix = local, Children = { n } };
                wrap.Mark("matrix");
                if (!Optimizer.ReplaceChild(parent, n, new[] { wrap })) { skipped.Add($"{Label(n)}: its parent cannot be changed"); continue; }
            }
            moved++;
        }
        return (moved, skipped);
    }

    static bool HasChosenAncestor(Node n, HashSet<Node> chosen, IReadOnlyDictionary<Node, List<Node>> parents)
    {
        var seen = new HashSet<Node>(ReferenceEqualityComparer.Instance) { n };
        var todo = new Stack<Node>(new[] { n });
        while (todo.Count > 0)
            foreach (var p in parents.TryGetValue(todo.Pop(), out var ps) ? ps : new List<Node>())
            {
                if (chosen.Contains(p)) return true;
                if (seen.Add(p)) todo.Push(p);
            }
        return false;
    }

    public static string Label(Node n) => string.IsNullOrEmpty(n.Name) ? n.Cls : n.Name;

    /// <summary>Why <paramref name="n"/> cannot be moved, or null when it can.</summary>
    public static string? WhyNot(Scene scene, Node n, IReadOnlyDictionary<Node, List<Node>> parents)
    {
        if (ReferenceEquals(n, scene.Root)) return "the scene root cannot be moved";
        var ps = parents.TryGetValue(n, out var l) ? l : new List<Node>();
        if (ps.Count != 1) return $"used in {ps.Count} places (shared); move the node above it instead";
        if (ps[0].Kind == Kind.External) return "sits directly under an external reference";
        if (Mat.Invert(SoftRender.ParentMatrix(n, parents)) == null) return "the transform above it is flat (cannot be inverted)";
        return null;
    }
}
