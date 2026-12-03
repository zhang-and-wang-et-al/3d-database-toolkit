using SceneKit;
using Xunit;

/// <summary>Move: nodes shift by a world offset, and the shift survives saving as .flt and .osgt.</summary>
public class MoveTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), $"skmove_{Guid.NewGuid():N}");

    public MoveTests() => Directory.CreateDirectory(dir);
    public void Dispose() { try { Directory.Delete(dir, true); } catch (IOException) { } }

    string Flt(string name)
    {
        var p = Path.Combine(dir, name);
        File.WriteAllBytes(p, FltWriteTests.Grid(6));
        return p;
    }

    static (double[] lo, double[] hi) Box(Scene sc) => Analyzer.Analyze(sc, deepChecks: false).Total.BBox!.Value;

    static void MoveNode(Scene sc, Node n, params double[] offset)
    {
        var rep = Analyzer.Analyze(sc, deepChecks: false);
        var (moved, skipped) = Move.Translate(sc, new[] { n }, rep.Parents, offset);
        Assert.Empty(skipped);
        Assert.Equal(1, moved);
    }

    [Theory]
    [InlineData(".flt")]
    [InlineData(".osgt")]
    public void MovedGroupKeepsItsOffsetWhenSaved(string ext)
    {
        var sc = SceneIO.Load(Flt("a.flt"));
        var before = Box(sc);
        MoveNode(sc, sc.IterNodes().Single(n => n.Name == "grid"), 10, -2, 0.5);
        var outp = Path.Combine(dir, "b" + ext);
        SceneIO.Save(sc, outp);
        var after = Box(SceneIO.Load(outp));
        if (ext == ".flt")   // only a matrix record (4 + 64 bytes) is added; every other record is copied as it was
            Assert.Equal(new FileInfo(Path.Combine(dir, "a.flt")).Length + 68, new FileInfo(outp).Length);
        Assert.Equal(before.lo[0] + 10, after.lo[0], 4);
        Assert.Equal(before.hi[1] - 2, after.hi[1], 4);
        Assert.Equal(before.lo[2] + 0.5, after.lo[2], 4);
    }

    [Fact]
    public void MovingTwiceAddsUpAndGeometryCanBeMoved()
    {
        var sc = SceneIO.Load(Flt("a.flt"));
        var before = Box(sc);
        var geo = sc.IterNodes().First(n => n.Kind == Kind.Geometry);
        MoveNode(sc, geo, 1, 0, 0);
        MoveNode(sc, sc.IterNodes().Single(n => n.Name == "grid"), 2, 0, 0);
        var outp = Path.Combine(dir, "b.flt");
        SceneIO.Save(sc, outp);
        Assert.Equal(before.hi[0] + 3, Box(SceneIO.Load(outp)).hi[0], 4);
    }

    [Fact]
    public void OffsetHoldsInTheWorldUnderARotatedParent()
    {
        var sc = SceneIO.Load(Flt("a.flt"));
        var grid = sc.IterNodes().Single(n => n.Name == "grid");
        MoveNode(sc, grid, 0, 0, 0);                      // grid becomes a transform; turn it 90 degrees about z
        grid.Matrix = new double[] { 0, -1, 0, 0, 1, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };
        var geo = sc.IterNodes().First(n => n.Kind == Kind.Geometry);
        var before = Box(sc);
        MoveNode(sc, geo, 5, 0, 0);
        var after = Box(sc);
        Assert.Equal(before.lo[0] + 5, after.lo[0], 4);
        Assert.Equal(before.lo[1], after.lo[1], 4);
    }

    [Fact]
    public void RootIsNotMoved()
    {
        var sc = SceneIO.Load(Flt("a.flt"));
        var rep = Analyzer.Analyze(sc, deepChecks: false);
        var (moved, skipped) = Move.Translate(sc, new[] { sc.Root! }, rep.Parents, new double[] { 1, 0, 0 });
        Assert.Equal(0, moved);
        Assert.Single(skipped);
    }

    [Fact]
    public void ChildOfASelectedNodeMovesOnlyOnce()
    {
        var sc = SceneIO.Load(Flt("a.flt"));
        var before = Box(sc);
        var grid = sc.IterNodes().Single(n => n.Name == "grid");
        var geo = sc.IterNodes().First(n => n.Kind == Kind.Geometry);
        var rep = Analyzer.Analyze(sc, deepChecks: false);
        var (moved, skipped) = Move.Translate(sc, new[] { geo, grid }, rep.Parents, new double[] { 4, 0, 0 });
        Assert.Equal(1, moved);
        Assert.Empty(skipped);
        Assert.Equal(before.hi[0] + 4, Box(sc).hi[0], 4);
    }

    [Fact]
    public void SharedGeometryMovesOnlyAtThePlaceGiven()
    {
        var sc = SceneIO.Load(Flt("a.flt"));
        var geo = sc.IterNodes().First(n => n.Kind == Kind.Geometry);
        var copy = new Node(Kind.Transform, "osg::MatrixTransform", "copy") { Matrix = Mat.Identity(), Children = { geo } };
        copy.Matrix[3] = 100;
        sc.Root!.Children.Add(copy);
        var rep = Analyzer.Analyze(sc, deepChecks: false);
        Assert.Equal(2, rep.Parents[geo].Count);
        var before = Box(sc);                                   // x from 0 to 106
        var (moved, skipped) = Move.Translate(sc, new[] { ((Node)geo, (IReadOnlyList<Node>)new[] { sc.Root!, copy }) }, rep.Parents, new double[] { 5, 0, 0 });
        Assert.Equal(1, moved);
        Assert.Empty(skipped);
        var after = Box(sc);
        Assert.Equal(before.lo[0], after.lo[0], 4);             // the first copy stays
        Assert.Equal(before.hi[0] + 5, after.hi[0], 4);         // the second one moved
        Assert.Same(geo, sc.IterNodes().First(n => n.Kind == Kind.Geometry));   // still one shared geometry
    }
}
