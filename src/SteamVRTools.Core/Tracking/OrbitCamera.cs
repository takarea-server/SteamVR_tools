using System.Numerics;

namespace SteamVRTools.Core.Tracking;

/// <summary>
/// 注視点のまわりを回るカメラ。追加の部品を使わず、透視投影で 3D の点を画面座標に変換する。
/// Yaw は Y 軸まわりの回転、Pitch は見下ろす角度(0 = 真横、π/2 = 真上)。
/// </summary>
public sealed class OrbitCamera
{
    private const float MaxPitch = MathF.PI / 2;

    public Vec3 Target { get; set; }
    public float Yaw { get; set; } = 0.5f;
    public float Pitch { get; private set; } = 0.6f;

    /// <summary>注視点からカメラまでの距離(メートル)。</summary>
    public float Distance { get; set; } = 6f;

    public void Rotate(float deltaYaw, float deltaPitch)
    {
        Yaw += deltaYaw;
        Pitch = Math.Clamp(Pitch + deltaPitch, 0f, MaxPitch);
    }

    public void Zoom(float factor) => Distance = Math.Clamp(Distance * factor, 0.5f, 50f);

    public void SetTopView()
    {
        Yaw = 0;
        Pitch = MaxPitch;
    }

    public void SetSideView()
    {
        Yaw = 0;
        Pitch = 0;
    }

    /// <summary>画面座標を返す。カメラの後ろ側にある点は null。</summary>
    public Vector2? Project(Vec3 p, float width, float height)
    {
        float dx = p.X - Target.X, dy = p.Y - Target.Y, dz = p.Z - Target.Z;

        float cy = MathF.Cos(Yaw), sy = MathF.Sin(Yaw);
        float x1 = dx * cy - dz * sy;
        float z1 = dx * sy + dz * cy;

        float cp = MathF.Cos(Pitch), sp = MathF.Sin(Pitch);
        float up = dy * cp - z1 * sp;
        float toward = z1 * cp + dy * sp;

        float depth = Distance - toward;
        if (depth < 0.05f)
        {
            return null;
        }

        float scale = Math.Min(width, height) / depth;
        return new Vector2(width / 2 + x1 * scale, height / 2 - up * scale);
    }
}
