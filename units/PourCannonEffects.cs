using Godot;

// 타설포의 매연·증기·먼지. 언제 내는지는 PourCannonRig가 정한다. 포구 섬광과 포탄은 WorkshopMachineVisual이 맡는다.
public sealed class PourCannonEffects
{
    private static Gradient _sootRamp;

    // 디젤 굴뚝의 검은 매연과, 물탱크로 밀려난 옛 보일러의 흰 증기.
    private readonly CpuParticles3D _stack, _cough, _tank, _leftValve, _rightValve, _breech, _dust;
    // 몸이 주저앉거나 큰 포를 쏠 때 바닥을 쓸고 나가는 먼지 섞인 증기.
    public readonly CpuParticles3D Skirt;

    public PourCannonEffects(Node3D rig, Node3D hull, Node3D house, Node3D tube)
    {
        Vector3 mouth = new(1.16f, 2.6f, 2.38f);
        _stack = Soot(house, mouth, 44, 1.15f, 1.6f, 2.6f);
        _stack.Emitting = true;
        _cough = Soot(house, mouth, 16, 1.2f, 3, 5.5f);
        _cough.OneShot = true;
        _cough.Explosiveness = .8f;
        _tank = SteamEffects.Steam(hull, new Vector3(.3f, .55f, -1.74f), Vector3.Up, 7, .3f, .8f, 1.4f);
        _leftValve = SteamEffects.Steam(hull, new Vector3(-.75f, .05f, .2f), new Vector3(-1, .15f, .2f), 22, .5f, 5, 8.5f);
        _rightValve = SteamEffects.Steam(hull, new Vector3(.75f, .05f, .2f), new Vector3(1, .15f, .2f), 22, .5f, 5, 8.5f);
        _breech = SteamEffects.Blast(tube, new Vector3(0, .35f, .35f), new Vector3(0, .8f, 1), 20, .5f, 2.5f, 6);
        Skirt = SteamEffects.Skirt(rig, .3f, 44, .85f, 4, 8);
        _dust = SteamEffects.Dust(rig, 40, 1, 5, 9);
        _dust.Direction = Vector3.Right;
        _dust.Spread = 180;
        _dust.Flatness = 1;
        _dust.Position = new Vector3(0, .2f, 0);
    }

    private static CpuParticles3D Soot(Node3D parent, Vector3 at, int amount, float size, float slow, float fast)
    {
        if (_sootRamp == null)
        {
            _sootRamp = new Gradient();
            _sootRamp.SetColor(0, new Color(.02f, .019f, .018f, 1));
            _sootRamp.SetColor(1, new Color(.07f, .066f, .062f, 0));
        }
        CpuParticles3D soot = SteampunkHardware.CreateSteamPlume("Soot", at, amount, size, slow, fast);
        soot.ColorRamp = _sootRamp;
        soot.Lifetime = 1.6f;
        soot.Emitting = false;
        parent.AddChild(soot, true);
        return soot;
    }

    // rev는 엔진이 도는 세기(0..1), venting은 전환 중 유압 밸브가 열린 때.
    public void Run(float rev, bool venting)
    {
        _stack.Emitting = true;
        _stack.InitialVelocityMin = Mathf.Lerp(1.1f, 2.8f, rev);
        _stack.InitialVelocityMax = Mathf.Lerp(1.8f, 4.2f, rev);
        _stack.ScaleAmountMin = Mathf.Lerp(.35f, .9f, rev);
        _stack.ScaleAmountMax = Mathf.Lerp(.5f, 1.9f, rev);
        _tank.Emitting = true;
        _leftValve.Emitting = _rightValve.Emitting = venting;
    }

    public void Fire(bool site)
    {
        SteamEffects.Burst(_breech);
        SteamEffects.Burst(_cough);
        if (site) SteamEffects.Burst(_dust);
    }

    public void Stop()
    {
        foreach (CpuParticles3D vent in new[] { _stack, _cough, _tank, _leftValve, _rightValve }) vent.Emitting = false;
    }
}
