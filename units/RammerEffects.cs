using Godot;

// 램머의 증기 배출구와 쇠공이 맞은 자리의 효과. 언제 내는지는 RammerRig가 정한다.
public sealed class RammerEffects
{
    private static StandardMaterial3D _brakeMaterial;

    // 몸통에 붙은 배출구.
    public readonly CpuParticles3D Stack, SafetyValve, LeftValve, RightValve, WinchSteam, Brake;
    // 말뚝이 박힐 때 몸 아래에서 사방으로 터지는 증기.
    public readonly CpuParticles3D Skirt;
    public readonly SteamImpact Hit;

    public RammerEffects(Node3D rig, Node3D body)
    {
        Stack = SteamEffects.Steam(body, new Vector3(-.52f, 3.05f, 1.1f), Vector3.Up, 9, .46f, 2.2f, 3.6f);
        SafetyValve = SteamEffects.Steam(body, new Vector3(.08f, 2.72f, 1.05f), Vector3.Up, 8, .36f, 2.4f, 4);
        LeftValve = SteamEffects.Steam(body, new Vector3(-.7f, .75f, 1), new Vector3(-1, .2f, .35f), 44, .66f, 6, 10.5f);
        RightValve = SteamEffects.Steam(body, new Vector3(.75f, .8f, 1), new Vector3(.55f, .2f, 1), 44, .66f, 6, 10.5f);
        WinchSteam = SteamEffects.Steam(body, new Vector3(1, 1.7f, .1f), new Vector3(.6f, 1, -.2f), 13, .36f, 1.8f, 3.2f);
        Skirt = SteamEffects.Skirt(rig, .75f, 56, .88f, 3.5f, 7.5f);

        _brakeMaterial ??= SteamEffects.Glow("ffb347");
        Brake = SteamEffects.Chips(body, .06f, .06f, _brakeMaterial, 26, .3f, new Vector3(.3f, .6f, 1), 24, 4, 7, 14);
        Brake.Position = new Vector3(1.38f, 1.28f, .45f);
        Brake.OneShot = false;
        Brake.Explosiveness = 0;

        Hit = new SteamImpact(rig);
    }

    // 죽으면 배출구를 닫고 맞은 자리 그림을 지운다. 이미 나온 증기는 제 수명대로 사라진다.
    public void Stop()
    {
        foreach (CpuParticles3D vent in new[] { Stack, SafetyValve, LeftValve, RightValve, WinchSteam, Brake }) vent.Emitting = false;
        Hit.Clear();
    }
}
