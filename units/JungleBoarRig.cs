using Godot;

// 사육장에서 달아난 멧돼지(약한 정글몹): 그을음이 앉은 갈색 몸, 리벳 철판 안장과 가죽 띠, 쇠 재갈과 끊어진 사슬,
// 귀의 번호표, 안장의 청록 약병. 공격은 머리로 들이받는다(art-direction.md 정글 몬스터).
public partial class JungleBoarRig : JungleMonsterRig
{
    private Node3D _body, _head, _tail;
    private readonly Node3D[] _legs = new Node3D[4];

    protected override float StrideScale => 5.2f;
    protected override float StrikeSeconds => .45f;

    protected override void Build()
    {
        _body = Joint(this, "Body", new Vector3(0, .78f, 0));
        Part(_body, Box(.98f, .74f, 1.5f), "5f4330", Vector3.Zero, new Vector3(.05f, 0, 0));
        Part(_body, Box(.8f, .26f, 1.2f), "8a6a4c", new Vector3(0, -.38f, .02f));
        Part(_body, Box(1.08f, .52f, .72f), "4a3424", new Vector3(0, .38f, -.38f), new Vector3(.12f, 0, 0));
        // Soot and ash settled on the hump and flank.
        Part(_body, Box(.46f, .05f, .34f), "5e5a54", new Vector3(-.16f, .67f, -.46f), new Vector3(.12f, 0, 0));
        Part(_body, Box(.06f, .32f, .5f), "2a2622", new Vector3(.5f, -.05f, .3f));
        // Escaped from a stockyard: a riveted iron saddle plate bolted over the spine, its studs where the
        // old red spines were, held by leather girths with brass buckles.
        Part(_body, Box(.84f, .1f, .9f), "3b434b", new Vector3(0, .45f, .2f), new Vector3(.04f, 0, 0));
        for (int i = 0; i < 4; i++)
            Part(_body, Spike(.09f, .2f), "7a3f2a", new Vector3(i % 2 == 0 ? -.2f : .2f, .58f, -.1f + i * .2f));
        foreach (float z in new[] { -.05f, .5f })
        {
            Part(_body, Box(1.02f, .78f, .1f), "4a2e1c", new Vector3(0, .02f, z));
            Part(_body, Box(.14f, .14f, .12f), "a88349", new Vector3(.51f, -.1f, z));
        }
        // A brass-framed glass vial on the saddle, teal tonic still sloshing: the experiment it fled.
        Part(_body, Cylinder(.1f, .1f, .36f, 8), "5fe3d0", new Vector3(-.26f, .66f, .48f), new Vector3(0, 0, .2f), 1.2f);
        Part(_body, Cylinder(.125f, .125f, .06f, 8), "a88349", new Vector3(-.29f, .5f, .48f), new Vector3(0, 0, .2f));
        Part(_body, Cylinder(.125f, .125f, .06f, 8), "a88349", new Vector3(-.23f, .82f, .48f), new Vector3(0, 0, .2f));
        Part(_body, Cylinder(.02f, .02f, .5f, 4), "b0673e", new Vector3(-.36f, .5f, .2f), new Vector3(1.2f, 0, .3f));
        _head = Joint(_body, "Head", new Vector3(0, .1f, -.86f));
        Part(_head, Box(.72f, .6f, .58f), "54392a", new Vector3(0, 0, -.12f));
        Part(_head, Box(.46f, .36f, .4f), "765338", new Vector3(0, -.1f, -.55f));
        Part(_head, Box(.32f, .2f, .06f), "a47a70", new Vector3(0, -.08f, -.77f));
        // Iron muzzle cage over the snout, a brass ring at the jaw and a snapped lead chain.
        Part(_head, Box(.52f, .06f, .44f), "3b434b", new Vector3(0, .1f, -.55f));
        Part(_head, Box(.52f, .06f, .44f), "3b434b", new Vector3(0, -.3f, -.55f));
        foreach (float x in new[] { -.24f, 0f, .24f })
            Part(_head, Box(.05f, .44f, .05f), "3b434b", new Vector3(x, -.1f, -.78f));
        Part(_head, Cylinder(.09f, .09f, .04f, 8), "a88349", new Vector3(.27f, -.22f, -.36f), new Vector3(0, 0, Mathf.Pi / 2));
        for (int i = 0; i < 3; i++)
            Part(_head, Box(.06f, .14f, .04f), "8f979c", new Vector3(.32f, -.34f - i * .13f, -.34f + i * .05f), new Vector3(.3f * i, 0, i % 2 == 0 ? 0 : .6f));
        foreach (float side in new[] { -1f, 1f })
        {
            Part(_head, Spike(.07f, .42f), "efe6cf", new Vector3(side * .26f, -.12f, -.62f), new Vector3(-.9f, 0, side * -.35f));
            Part(_head, Cylinder(.075f, .085f, .1f, 6), "3b434b", new Vector3(side * .28f, -.15f, -.56f), new Vector3(-.9f, 0, side * -.35f));
            Part(_head, Box(.1f, .08f, .04f), "ffb347", new Vector3(side * .2f, .12f, -.42f), default, 2.5f);
            Part(_head, Spike(.1f, .26f), "4a3424", new Vector3(side * .3f, .36f, -.02f), new Vector3(0, 0, side * -.4f));
        }
        // Stockyard number tag clipped to the left ear.
        Part(_head, Box(.16f, .12f, .02f), "dbd1b3", new Vector3(-.38f, .3f, .02f), new Vector3(0, 0, .3f));
        Part(_head, Box(.1f, .03f, .025f), "2a2622", new Vector3(-.38f, .3f, .005f), new Vector3(0, 0, .3f));
        string[] legNames = { "FrontLeft", "FrontRight", "HindLeft", "HindRight" };
        for (int i = 0; i < 4; i++)
        {
            float x = i % 2 == 0 ? -.34f : .34f, z = i < 2 ? -.5f : .48f;
            _legs[i] = Joint(this, legNames[i], new Vector3(x, .6f, z));
            Part(_legs[i], Box(.24f, .56f, .26f), "4e3424", new Vector3(0, -.28f, 0));
            Part(_legs[i], Box(.26f, .12f, .3f), "2a2622", new Vector3(0, -.56f, -.02f));
            // Grime caked up from the hooves.
            Part(_legs[i], Box(.25f, .16f, .27f), "2f2a25", new Vector3(0, -.44f, 0));
        }
        _tail = Joint(_body, "Tail", new Vector3(0, .2f, .76f));
        Part(_tail, Cylinder(.03f, .05f, .38f, 4), "3a2618", new Vector3(0, -.14f, .08f), new Vector3(.5f, 0, 0));
    }

    protected override void Pose(float time, float stride, float walk, float strike)
    {
        for (int i = 0; i < 4; i++)
        {
            float phase = Mathf.Sin(stride + (i is 0 or 3 ? 0 : Mathf.Pi)) * walk;
            _legs[i].Rotation = new Vector3(phase * .55f, 0, 0);
        }
        // 들이받기: 머리를 숙이며 몸을 앞으로 내민다.
        // 서 있을 때는 체중을 옮기며 고개를 돌려 살피고, 이따금 땅에 코를 박는다.
        float graze = Mathf.Max(0, Idle.Breath) * .45f;
        _body.Position = new Vector3(Idle.Shift * .05f, .78f + Mathf.Sin(time * 2.6f) * .015f + Mathf.Abs(Mathf.Sin(stride)) * .05f * walk, -strike * .22f);
        _body.Rotation = new Vector3(-strike * .12f, 0, Mathf.Sin(stride) * .03f * walk - Idle.Shift * .04f);
        _head.Rotation = new Vector3(-strike * .45f - graze + Mathf.Sin(time * 1.3f) * .03f, Idle.Look * .55f, 0);
        _tail.Rotation = new Vector3(0, Mathf.Sin(time * 6f) * .4f, 0);
    }
}
