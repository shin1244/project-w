using Godot;

// 서 있는 유닛의 대기 움직임(docs/art-direction.md#서-있을-때). 잘게 떨지 않고, 자세를 한 번 크게 바꾼 뒤 한참 머문다.
// 값만 내고, 어느 부품을 얼마나 움직일지는 유닛마다의 애니메이션이 정한다. 화면 연출일 뿐이라 유닛의 자리와 방향은 그대로다.
public sealed class IdleMotion
{
    // 멈춘 뒤 움직임이 다 커지기까지, 그리고 걷거나 싸우기 시작했을 때 사라지기까지 걸리는 시간.
    private const float FadeIn = 1.6f, FadeOut = .3f;

    // 자세를 바꾸는 간격과, 바꾸는 데 걸리는 시간.
    private readonly float _hold, _move;
    private readonly uint _seed = GD.Randi();
    private float _clock, _amount;

    // 두 다리 사이에서 옮겨 싣는 체중(-1 왼쪽, 1 오른쪽).
    public float Shift { get; private set; }
    // 둘러보는 방향(-1 오른쪽, 1 왼쪽). 가끔 앞을 본다.
    public float Look { get; private set; }
    // 느린 숨(-1..1).
    public float Breath { get; private set; }

    public IdleMotion(float hold, float move)
    {
        _hold = hold;
        _move = move;
        // 나란히 선 유닛들이 한꺼번에 움직이지 않게 저마다 다른 때에서 시작한다.
        _clock = GD.Randf() * hold * 8;
    }

    public void Advance(bool resting, float dt)
    {
        _clock += dt;
        _amount = Mathf.MoveToward(_amount, resting ? 1 : 0, dt / (resting ? FadeIn : FadeOut));
        float amount = _amount * _amount * (3 - 2 * _amount);
        Shift = amount * Pose(_clock / _hold, false);
        // 체중을 옮기고 나서 반 박자 뒤에 둘러본다.
        Look = amount * Pose(_clock / _hold - .45f, true);
        Breath = amount * Mathf.Sin(_clock / _hold * Mathf.Pi * 1.6f);
    }

    private float Pose(float beat, bool look)
    {
        int step = Mathf.FloorToInt(beat);
        float t = Mathf.Clamp((beat - step) * _hold / _move, 0, 1);
        return Mathf.Lerp(Target(step - 1, look), Target(step, look), t * t * (3 - 2 * t));
    }

    private float Target(int step, bool look)
    {
        uint hash = ((uint)step * 2 + (look ? 1u : 0)) * 2654435761u ^ _seed;
        hash = (hash ^ hash >> 15) * 2246822519u;
        float roll = (hash >> 16) / 65536f;
        // 체중은 늘 반대쪽 다리로 옮기고, 눈길은 셋에 한 번쯤 앞으로 돌아온다.
        if (!look) return (step % 2 == 0 ? 1 : -1) * (.7f + .3f * roll);
        return roll < .3f ? 0 : (roll < .65f ? 1 : -1) * (.65f + .35f * (roll * 20 % 1));
    }
}
