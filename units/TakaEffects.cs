using Godot;

// 타카의 증기 배출구와 철근이 맞은 자리의 효과. 언제 내는지는 TakaRig가 정한다.
public sealed class TakaEffects
{
    private readonly CpuParticles3D _muzzle, _breech, _blast, _backblast, _crash;

    // 몸통에 붙은 배출구.
    public readonly CpuParticles3D Stack, LeftValve, RightValve;
    // 발에 철근이 박힐 때 몸 아래에서 사방으로 터지는 증기.
    public readonly CpuParticles3D Skirt;
    public readonly SteamImpact Hit;

    public TakaEffects(Node3D rig, Node3D body, Node3D launcher)
    {
        Stack = SteamEffects.Steam(body, new Vector3(-.74f, 2.3f, .58f), Vector3.Up, 9, .46f, 2.2f, 3.6f);
        LeftValve = SteamEffects.Steam(body, new Vector3(-.85f, .15f, .3f), new Vector3(-1, .25f, .3f), 26, .5f, 5.5f, 9.5f);
        RightValve = SteamEffects.Steam(body, new Vector3(.85f, .15f, .3f), new Vector3(1, .25f, .3f), 26, .5f, 5.5f, 9.5f);
        Skirt = SteamEffects.Skirt(rig, .6f, 34, .66f, 3.2f, 6.4f);
        _muzzle = SteamEffects.Blast(body, new Vector3(1.1f, 1.5f, -1.5f), Vector3.Forward, 40, .52f, 5, 12);
        _breech = SteamEffects.Blast(body, new Vector3(1.2f, 1.6f, .75f), new Vector3(.5f, .6f, 1), 26, .5f, 3, 7);
        _blast = SteamEffects.Blast(launcher, new Vector3(0, 0, -.95f), Vector3.Forward, 34, .5f, 4, 9.5f);
        _backblast = SteamEffects.Blast(launcher, new Vector3(0, 0, 1.05f), Vector3.Back, 40, .6f, 4, 9);
        Hit = new SteamImpact(rig);
        _crash = SteamEffects.Dust(rig, 30, .6f, 3, 6.5f);
        _crash.TopLevel = true;
    }

    public void FireGun()
    {
        SteamEffects.Burst(_muzzle);
        SteamEffects.Burst(_breech);
    }

    public void FireVolley()
    {
        SteamEffects.Burst(_blast);
        SteamEffects.Burst(_backblast);
    }

    // 섬광과 불똥은 실제로 맞은 높이에, 먼지와 금은 그 아래 땅에 낸다.
    public void Land(Vector3 at, float ground, float scale, bool lob)
    {
        scale *= lob ? .75f : .5f;
        Hit.Strike(new Vector3(at.X, ground + .05f, at.Z), scale, (at.Y - ground) / scale, lob);
        if (!lob) return;
        _crash.GlobalTransform = new Transform3D(Basis.FromScale(Vector3.One * scale / .75f), at);
        SteamEffects.Burst(_crash);
    }

    // 죽으면 배출구를 닫고 맞은 자리 그림을 지운다. 이미 나온 증기는 제 수명대로 사라진다.
    public void Stop()
    {
        foreach (CpuParticles3D vent in new[] { Stack, LeftValve, RightValve }) vent.Emitting = false;
        Hit.Clear();
    }
}
