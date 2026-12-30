using BPlus.LiveMap.Core;
using Xunit;

public class CropMathTests
{
    // A picture 1000 units wide and 500 high, its lower-left corner at (100,200).
    const double Ox = 100, Oy = 200, Ux = 1000, Uy = 0, Vx = 0, Vy = 500;

    [Fact]
    public void AWindowInsideThePictureIsAFractionOfIt()
    {
        double s0, s1, t0, t1;
        Assert.True(CropMath.Window(350, 250, 600, 450, Ox, Oy, Ux, Uy, Vx, Vy, out s0, out s1, out t0, out t1));
        Assert.Equal(0.25, s0, 3); Assert.Equal(0.50, s1, 3);
        Assert.Equal(0.10, t0, 3); Assert.Equal(0.50, t1, 3);
    }

    [Fact]
    public void CornersInEitherOrderGiveTheSameWindow()
    {
        double s0, s1, t0, t1;
        Assert.True(CropMath.Window(600, 450, 350, 250, Ox, Oy, Ux, Uy, Vx, Vy, out s0, out s1, out t0, out t1));
        Assert.Equal(0.25, s0, 3); Assert.Equal(0.50, s1, 3); Assert.Equal(0.10, t0, 3); Assert.Equal(0.50, t1, 3);
    }

    [Fact]
    public void AWindowBeyondTheEdgeIsCutAtTheEdge()
    {
        double s0, s1, t0, t1;
        Assert.True(CropMath.Window(600, 450, 5000, 5000, Ox, Oy, Ux, Uy, Vx, Vy, out s0, out s1, out t0, out t1));
        Assert.Equal(0.50, s0, 3); Assert.Equal(1.0, s1, 3); Assert.Equal(0.50, t0, 3); Assert.Equal(1.0, t1, 3);
    }

    [Fact]
    public void AWindowThatMissesThePictureIsRefused()
    {
        double s0, s1, t0, t1;
        Assert.False(CropMath.Window(2000, 2000, 2100, 2100, Ox, Oy, Ux, Uy, Vx, Vy, out s0, out s1, out t0, out t1));
    }

    [Fact]
    public void ThePixelRectangleCountsRowsFromTheTop()
    {
        int x, y, w, h;
        Assert.True(CropMath.Pixels(1000, 500, 0.25, 0.50, 0.10, 0.50, out x, out y, out w, out h));
        Assert.Equal(250, x); Assert.Equal(250, y);   // top = (1-0.50)*500
        Assert.Equal(250, w); Assert.Equal(200, h);
    }

    [Fact]
    public void ASliverIsRefused()
    {
        int x, y, w, h;
        Assert.False(CropMath.Pixels(1000, 500, 0.300, 0.305, 0.1, 0.9, out x, out y, out w, out h));
    }
}
