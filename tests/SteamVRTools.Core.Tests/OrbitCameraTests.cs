using SteamVRTools.Core.Tracking;

namespace SteamVRTools.Core.Tests;

public class OrbitCameraTests
{
    private const float W = 400, H = 400;

    [Fact]
    public void Target_ProjectsToScreenCenter()
    {
        var cam = new OrbitCamera { Target = new Vec3(1, 0, 1) };
        var p = cam.Project(new Vec3(1, 0, 1), W, H);
        Assert.NotNull(p);
        Assert.Equal(200, p.Value.X, 3);
        Assert.Equal(200, p.Value.Y, 3);
    }

    [Fact]
    public void TopView_PlusXIsRight_MinusZIsUp()
    {
        var cam = new OrbitCamera();
        cam.SetTopView();
        var right = cam.Project(new Vec3(1, 0, 0), W, H)!.Value;
        var far = cam.Project(new Vec3(0, 0, -1), W, H)!.Value;
        Assert.True(right.X > 200 && Math.Abs(right.Y - 200) < 0.01);
        Assert.True(far.Y < 200 && Math.Abs(far.X - 200) < 0.01);
    }

    [Fact]
    public void SideView_HigherIsUp()
    {
        var cam = new OrbitCamera();
        cam.SetSideView();
        var high = cam.Project(new Vec3(0, 1, 0), W, H)!.Value;
        Assert.True(high.Y < 200);
    }

    [Fact]
    public void PointBehindCamera_IsNotProjected()
    {
        var cam = new OrbitCamera { Distance = 2 };
        cam.SetSideView();
        Assert.Null(cam.Project(new Vec3(0, 0, 5), W, H));
    }

    [Fact]
    public void Pitch_IsClampedBetweenSideAndTop()
    {
        var cam = new OrbitCamera();
        cam.Rotate(0, 10);
        Assert.Equal(MathF.PI / 2, cam.Pitch, 4);
        cam.Rotate(0, -10);
        Assert.Equal(0, cam.Pitch, 4);
    }
}
