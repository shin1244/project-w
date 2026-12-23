using Godot;

// 보일러 고목(강한 정글몹): 버려진 녹슨 보일러를 삼키며 자란 나무. 배에 리벳 보일러와 빛나는 화구, 어깨의 굽은 연통,
// 덩굴, 황동 틀에 박힌 청록 결정, 잿빛이 앉은 잎. 공격은 두 팔로 내리친다(art-direction.md 정글 몬스터).
public partial class JungleTreantRig : JungleMonsterRig
{
    private Node3D _body, _crown, _armLeft, _armRight, _legLeft, _legRight;

    protected override float StrideScale => 2.6f;
    protected override float StrikeSeconds => .7f;

    protected override void Build()
    {
        _body = Joint(this, "Body", new Vector3(0, 1.0f, 0));
        Part(_body, Cylinder(.52f, .7f, 2.1f, 7), "6b4a2e", new Vector3(0, 1.0f, 0));
        for (int i = 0; i < 5; i++)
        {
            float angle = i * Mathf.Tau / 5 + .3f;
            Part(_body, Box(.08f, 1.5f + (i % 2) * .3f, .1f), "3e2817",
                new Vector3(Mathf.Sin(angle) * .62f, .95f, Mathf.Cos(angle) * .62f), new Vector3(0, angle, .04f));
        }
        Part(_body, Blob(.32f, .3f), "5d7440", new Vector3(-.42f, 1.75f, .1f));
        foreach (float side in new[] { -1f, 1f })
            Part(_body, Box(.16f, .1f, .06f), "ffb347", new Vector3(side * .2f, 1.62f, -.56f), default, 3f);
        Part(_body, Box(.36f, .08f, .06f), "1e140c", new Vector3(0, 1.32f, -.6f));

        // A rusted boiler the tree grew around: riveted drum in the belly, iron bands, a firebox that
        // still glows, a crooked flue out of the right shoulder and vines lashed over it all.
        Part(_body, Cylinder(.46f, .46f, .9f, 10), "7a3f2a", new Vector3(0, .62f, -.28f), new Vector3(0, 0, Mathf.Pi / 2));
        foreach (float x in new[] { -.38f, 0f, .38f })
            Part(_body, Cylinder(.485f, .485f, .07f, 10), "3b434b", new Vector3(x, .62f, -.28f), new Vector3(0, 0, Mathf.Pi / 2));
        Part(_body, Box(.36f, .26f, .06f), "2a2622", new Vector3(0, .58f, -.74f));
        Part(_body, Box(.28f, .18f, .04f), "ff8a3d", new Vector3(0, .58f, -.77f), default, 2.2f);
        for (int i = -1; i <= 1; i++)
            Part(_body, Box(.03f, .2f, .03f), "3b434b", new Vector3(i * .08f, .58f, -.8f));
        Part(_body, Cylinder(.1f, .12f, 1.1f, 6), "3b434b", new Vector3(.5f, 2.1f, .2f), new Vector3(.15f, 0, -.35f));
        Part(_body, Cylinder(.14f, .12f, .14f, 6), "2a2622", new Vector3(.69f, 2.62f, .27f), new Vector3(.15f, 0, -.35f));
        Part(_body, Box(1.24f, .09f, .1f), "35502a", new Vector3(0, .92f, -.62f), new Vector3(0, 0, .35f));
        Part(_body, Box(1.24f, .09f, .1f), "35502a", new Vector3(0, .34f, -.62f), new Vector3(0, 0, -.28f));
        // A crystal housing bolted into the bark: teal crystal behind brass bars, fed by a copper pipe
        // that runs down into the boiler.
        Part(_body, Cylinder(.22f, .25f, .14f, 6), "a88349", new Vector3(-.36f, 1.6f, -.5f), new Vector3(Mathf.Pi / 2, 0, 0));
        Part(_body, Spike(.17f, .46f), "5fe3d0", new Vector3(-.36f, 1.6f, -.64f), new Vector3(-Mathf.Pi / 2, 0, 0), 1.4f);
        Part(_body, Box(.3f, .03f, .03f), "a88349", new Vector3(-.36f, 1.6f, -.68f));
        Part(_body, Cylinder(.035f, .035f, .9f, 5), "b0673e", new Vector3(-.5f, 1.12f, -.5f), new Vector3(0, 0, .12f));

        // Leaves gone olive under a coat of ash, with grey soot patches and a few rust-orange ones.
        _crown = Joint(_body, "Crown", new Vector3(0, 2.15f, 0));
        Part(_crown, Blob(1.1f, 1.2f), "4e6136", new Vector3(0, .3f, .05f));
        Part(_crown, Blob(.75f, .85f), "5f7040", new Vector3(-.7f, .05f, -.2f));
        Part(_crown, Blob(.72f, .8f), "3f5230", new Vector3(.7f, .1f, .15f));
        Part(_crown, Blob(.48f, .55f), "65684f", new Vector3(.1f, .72f, -.15f));
        Part(_crown, Blob(.4f, .3f), "5e5d55", new Vector3(-.5f, .55f, .3f));
        Part(_crown, Blob(.12f, .12f), "b0673e", new Vector3(-.35f, .6f, -.62f));
        Part(_crown, Blob(.1f, .1f), "b0673e", new Vector3(.42f, .38f, -.6f));

        _armLeft = Arm("ArmLeft", -1);
        _armRight = Arm("ArmRight", 1);
        _legLeft = Leg("LegLeft", -1);
        _legRight = Leg("LegRight", 1);
    }

    private Node3D Arm(string name, float side)
    {
        var arm = Joint(_body, name, new Vector3(side * .62f, 1.7f, 0));
        Part(arm, Cylinder(.14f, .22f, 1.3f), "4f331e", new Vector3(side * .28f, -.55f, 0), new Vector3(0, 0, side * .35f));
        var hand = Joint(arm, "Hand", new Vector3(side * .5f, -1.15f, 0));
        for (int i = -1; i <= 1; i++)
            Part(hand, Spike(.07f, .42f), "3e2817", new Vector3(i * .1f, -.15f, i * .05f), new Vector3(Mathf.Pi + i * .25f, 0, side * .2f));
        Part(arm, Blob(.22f, .2f), "5f7040", new Vector3(side * .1f, .1f, .05f));
        return arm;
    }

    private Node3D Leg(string name, float side)
    {
        var leg = Joint(this, name, new Vector3(side * .38f, 1.05f, 0));
        Part(leg, Cylinder(.3f, .36f, 1.0f), "4a301c", new Vector3(0, -.5f, 0));
        for (int i = -1; i <= 1; i++)
            Part(leg, Spike(.12f, .45f), "3e2817", new Vector3(i * .2f, -.98f, -.12f + Mathf.Abs(i) * .1f),
                new Vector3(-Mathf.Pi / 2 - .25f, i * .5f, 0));
        return leg;
    }

    protected override void Pose(float time, float stride, float walk, float strike)
    {
        float step = Mathf.Sin(stride) * walk;
        _legLeft.Rotation = new Vector3(step * .38f, 0, 0);
        _legRight.Rotation = new Vector3(-step * .38f, 0, 0);
        _body.Position = new Vector3(Idle.Shift * .07f, 1.0f + Mathf.Abs(Mathf.Sin(stride)) * .06f * walk, -strike * .15f);
        _body.Rotation = new Vector3(-strike * .2f, Idle.Look * .22f, step * .05f - Idle.Shift * .05f);
        // 두 팔을 머리 위에서 앞으로 내리친다. 쉬는 동안은 가지가 바람에 흔들린다.
        float swing = Mathf.Sin(time * 1.4f) * .06f + Idle.Breath * .12f;
        _armLeft.Rotation = new Vector3(strike * 1.4f - step * .3f + swing, 0, 0);
        _armRight.Rotation = new Vector3(strike * 1.4f + step * .3f - swing, 0, 0);
        _crown.Rotation = new Vector3(Mathf.Sin(time * .7f) * .04f, 0, Mathf.Sin(time * 1.1f) * .05f);
    }
}
