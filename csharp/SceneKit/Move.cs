namespace SceneKit;

/// <summary>Move nodes by a world-space offset (metres). A plain transform gets the offset in its own matrix; an
/// OpenFlight group gets a matrix like the reader gives groups with a matrix record; any other node is wrapped in a
/// new transform ("FLT Matrix" around an OpenFlight record, so the matrix lands on that record when saved as .flt;
/// "osg::MatrixTransform" otherwise). Under a rotated or scaled parent the offset still holds in the world.</summary>
public static class Move
{
    /// <summary>Moves every node of <paramref name="nodes"/> by <paramref name="offset"/> (x, y, z in metres, world), each
    /// at its first place in the scene. <paramref name="parents"/> is the analysis' parent map. Nodes that cannot be moved
    /// are skipped with a reason in the returned list; the moved count is returned too.</summary>
    public static (int moved, List<string> skipped) Translate(Scene scene, IReadOnlyList<Node> nodes,
        IReadOnlyDictionary<Node, List<Node>> parents, double[] offset) =>
        Translate(scene, nodes.Select(n => (n, (IReadOnlyList<Node>)FirstPlace(n, parents))).ToList(), parents, offset);

    /// <summary>Moves nodes at given places: (node, its ancestors root first) as the tree shows them. A node shared by
    /// several places (an instance) moves only at that place: it gets a new transform under that parent, the other
    /// places stay where they are.</summary>
    public static (int moved, List<string> skipped) Translate(Scene scene, IReadOnlyList<(Node node, IReadOnlyList<Node> ancestors)> places,
        IReadOnlyDictionary<Node, List<Node>> parents, double[] offset)
    {
        var skipped = new List<string>();
        int moved = 0;
        var chosen = new HashSet<Node>(places.Select(p => p.node), ReferenceEqualityComparer.Instance);
        var done = new HashSet<(Node, Node)>();
        foreach (var (n, anc) in places)
        {
            if (anc.Any(chosen.Contains)) continue;   // moves along with that ancestor
            if (WhyNot(scene, n, anc) is { } why) { skipped.Add($"{Label(n)}: {why}"); continue; }
            var parent = anc[^1];
            if (!done.Add((parent, n))) continue;
            var pw = SoftRender.PathMatrix(anc);
            var inv = Mat.Invert(pw)!;
            var t = Mat.Identity();
            t[3] = offset[0]; t[7] = offset[1]; t[11] = offset[2];
            var local = Mat.Mul(Mat.Mul(inv, t), pw);   // the world offset seen from the parent's frame
            bool shared = parents.TryGetValue(n, out var ps) && ps.Count > 1;

            if (!shared && n.Matrix != null && n.Cls is "osg::MatrixTransform" or "FLT Matrix" or "FLT Group")
            {
                n.Matrix = Mat.Mul(local, n.Matrix);
                n.Mark("matrix");
            }
            else if (!shared && n.Matrix == null && n.Cls == "FLT Group" && n.Src is FltFile.Rec)
            {
                n.Kind = Kind.Transform;
                n.Matrix = local;
                n.Mark("matrix");
            }
            else
            {
                // OpenFlight's own wrapper only for a record used once (the writer puts the matrix on that record)
                string cls = !shared && n.Src is FltFile.Rec && n.Kind != Kind.Geometry ? "FLT Matrix" : "osg::MatrixTransform";
                var wrap = new Node(Kind.Transform, cls, n.Name) { Matrix = local, Children = { n } };
                wrap.Mark("matrix");
                if (!Optimizer.ReplaceChild(parent, n, new[] { wrap })) { skipped.Add($"{Label(n)}: its parent cannot be changed"); continue; }
            }
            moved++;
        }
        return (moved, skipped);
    }

    /// <summary>The ancestors (root first) of a node's first place: along the first parent of every node.</summary>
    public static List<Node> FirstPlace(Node n, IReadOnlyDictionary<Node, List<Node>> parents)
    {
        var l = new List<Node>();
        var seen = new HashSet<Node>(ReferenceEqualityComparer.Instance) { n };
        for (var cur = n; parents.TryGetValue(cur, out var ps) && ps.Count > 0 && seen.Add(ps[0]);) { cur = ps[0]; l.Add(cur); }
        l.Reverse();
        return l;
    }

    public static string Label(Node n) => string.IsNullOrEmpty(n.Name) ? n.Cls : n.Name;

    /// <summary>Why <paramref name="n"/> cannot be moved at the place under <paramref name="ancestors"/> (root first),
    /// or null when it can.</summary>
    public static string? WhyNot(Scene scene, Node n, IReadOnlyList<Node> ancestors)
    {
        if (ReferenceEquals(n, scene.Root) || ancestors.Count == 0) return "the scene root cannot be moved";
        if (ancestors[^1].Kind == Kind.External) return "sits directly under an external reference";
        if (Mat.Invert(SoftRender.PathMatrix(ancestors)) == null) return "the transform above it is flat (cannot be inverted)";
        return null;
    }
}
