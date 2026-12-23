using Godot;

// 서버의 현장 모드(SIEGE_STATE)를 자세 계산이 쓰는 전환 시각으로 바꾼다.
public sealed class SiteModeClock
{
    private const float Length = SteamWalker.TransitionSeconds, Settled = Length + 6;

    // 전환을 시작한 뒤 흐른 시간. 음수면 이동 모드로 서 있다. 전환이 끝난 뒤에도 흔들림이 가라앉을 때까지 흐른다.
    public float Seconds { get; private set; } = -1;
    // 현장 모드를 접는 중이거나 접고 난 뒤.
    public bool Packing { get; private set; }

    // 새 전환이 시작됐으면 true.
    public bool Follow(SiegeSnapshot? siege, double tick, float dt)
    {
        SiegeMode mode = siege?.Mode ?? SiegeMode.Mobile;
        if (siege is { Transitioning: true } moving)
        {
            bool packing = mode == SiegeMode.Packing, began = packing != Packing || Seconds < 0 || Seconds >= Length;
            Packing = packing;
            float deployed = moving.DeploymentAt(tick);
            Seconds = (packing ? 1 - deployed : deployed) * Length;
            return began;
        }
        // 전환을 보지 못했으면(재접속, 시야 밖) 그 모드로 이미 서 있는 자세에서 시작한다.
        bool arrived = Seconds >= 0 && Packing == (mode == SiegeMode.Mobile);
        if (arrived) Seconds = Mathf.Min(Settled, Mathf.Max(Length, Seconds + dt));
        else
        {
            Packing = false;
            Seconds = mode == SiegeMode.Deployed ? Settled : -1;
        }
        return false;
    }
}
