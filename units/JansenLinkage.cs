using Godot;

// Theo Jansen's single-degree-of-freedom walking linkage, in his published proportions ("holy numbers").
// Plane coordinates: X runs along the hull (the leg reaches toward -X), Y is up, the crank axle O is the origin.
// One crank turn drives every pin; the foot G traces a flat-bottomed loop, so a stance foot slides backward
// steadily while it is on the ground. Pure geometry: the rig decides scale, mirroring and phase.
internal static class JansenLinkage
{
    public const float A = 38, B = 41.5f, C = 39.3f, D = 40.1f, E = 55.8f, F = 39.4f, G = 36.7f, H = 65.7f,
        I = 49, J = 50, K = 61.9f, L = 7.8f, M = 15;

    // Pin order in a solved frame.
    public const int O = 0, Crank = 1, Fixed = 2, Upper = 3, Lower = 4, Back = 5, Knee = 6, Foot = 7, PinCount = 8;

    // Rigid parts as (from, to) pins and their constant lengths; the solver keeps these exactly.
    public static readonly (int From, int To, float Length)[] Bars =
    {
        (Crank, Upper, J), (Crank, Lower, K), (Fixed, Upper, B), (Fixed, Lower, C), (Fixed, Back, D),
        (Upper, Back, E), (Back, Knee, F), (Lower, Knee, G), (Knee, Foot, H), (Lower, Foot, I),
    };

    public static void Solve(float crankAngle, Vector2[] pins)
    {
        pins[O] = Vector2.Zero;
        pins[Crank] = new Vector2(Mathf.Cos(crankAngle), Mathf.Sin(crankAngle)) * M;
        pins[Fixed] = new Vector2(-A, -L);
        pins[Upper] = Intersect(pins[Crank], J, pins[Fixed], B, -1);
        pins[Lower] = Intersect(pins[Crank], K, pins[Fixed], C, 1);
        pins[Back] = Intersect(pins[Fixed], D, pins[Upper], E, 1);
        pins[Knee] = Intersect(pins[Back], F, pins[Lower], G, -1);
        pins[Foot] = Intersect(pins[Knee], H, pins[Lower], I, -1);
    }

    // The two circles always meet for these proportions; the sign picks the assembled branch.
    private static Vector2 Intersect(Vector2 p0, float r0, Vector2 p1, float r1, int sign)
    {
        Vector2 delta = p1 - p0;
        float distance = delta.Length();
        float along = (r0 * r0 - r1 * r1 + distance * distance) / (2 * distance);
        float height = Mathf.Sqrt(Mathf.Max(0, r0 * r0 - along * along));
        Vector2 unit = delta / distance;
        return p0 + unit * along + new Vector2(-unit.Y, unit.X) * (sign * height);
    }
}
