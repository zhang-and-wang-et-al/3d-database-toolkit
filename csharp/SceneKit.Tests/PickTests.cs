using SceneKit;
using Xunit;

/// <summary>SoftRender.Pick: the mesh under a pixel, nearest first, with the same projection as Render.</summary>
public class PickTests
{
    /// <summary>A square in the plane x = <paramref name="x"/>, from -h to h in y and z.</summary>
    static SoftRender.Mesh Square(double x, double h) => new(
        new[] { x, -h, -h, x, h, -h, x, h, h, x, -h, h }, new[] { 0, 1, 2, 0, 2, 3 });

    // looking along -x at the origin: eye on +x (yaw 0, pitch 0)
    static SoftRender.Camera Cam() => new(new double[3], 1, yaw: 0, pitch: 0, dist: 10);

    [Fact]
    public void NearestMeshUnderTheCentreIsPicked()
    {
        var meshes = new[] { Square(0, 1), Square(2, 0.5) };   // the small one is nearer the eye
        var hit = SoftRender.Pick(meshes, Cam(), 400, 300, 200, 150);
        Assert.NotNull(hit);
        Assert.Equal(1, hit!.Value.mesh);
        Assert.Equal(8, hit.Value.dist, 6);
    }

    [Fact]
    public void BesideTheNearMeshTheFarOneIsPicked()
    {
        var meshes = new[] { Square(0, 1), Square(2, 0.5) };
        // near square spans |y| < 0.5 at distance 8, far one |y| < 1 at distance 10: a ray at y ≈ 0.8 on the far plane
        double f = 1 / Math.Tan(35.0 * Math.PI / 180 / 2);
        double px = 200 + 0.08 * f / (400.0 / 300) * 0.5 * 400;   // screen x of right offset 0.08 per unit depth
        var hit = SoftRender.Pick(meshes, Cam(), 400, 300, px, 150);
        Assert.Equal(0, hit!.Value.mesh);
    }

    [Fact]
    public void EmptySpaceGivesNull()
    {
        Assert.Null(SoftRender.Pick(new[] { Square(0, 0.1) }, Cam(), 400, 300, 5, 5));
    }

    [Fact]
    public void PickedPixelIsDrawnByRender()
    {
        // whatever Pick reports at a pixel, Render puts the mesh there: compare against the background of an empty render
        var mesh = Square(0, 1);
        var cam = Cam();
        var (img, _) = SoftRender.Render(new[] { mesh }, cam, 400, 300);
        var (bg, _) = SoftRender.Render(Array.Empty<SoftRender.Mesh>(), cam, 400, 300);
        for (int y = 10; y < 300; y += 37)
            for (int x = 10; x < 400; x += 41)
            {
                bool drawn = Enumerable.Range(0, 3).Any(k => img[(y * 400 + x) * 4 + k] != bg[(y * 400 + x) * 4 + k]);
                bool picked = SoftRender.Pick(new[] { mesh }, cam, 400, 300, x + 0.5, y + 0.5) != null;
                Assert.Equal(drawn, picked);
            }
    }
}
