using DynamiteUniverse.Ui;

namespace CoreTests;

internal static class CatalogueStretchTests
{
    internal static void Run(Action<bool, string> check)
    {
        var stretch = new CatalogueStretch();
        stretch.Drag(-64, 56);
        var first = stretch.Pull;
        stretch.Drag(-128, 56);
        check(first == -28 && stretch.Pull < first && first - stretch.Pull < -first,
            "catalogue drag stretches with increasing resistance at the top");
        stretch.Drag(64, 56);
        check(stretch.Pull == -first, "catalogue top and bottom have symmetric pull");
        stretch.Drag(5000, 56);
        check(stretch.Pull < 56, "catalogue drag has a bounded expansion even far outside the viewport");
        stretch.Release();
        stretch.Step(.09);
        check(stretch.Pull is > 0 and < 56 && Math.Abs(stretch.Pull) < 23,
            "catalogue release springs back without crossing the resting layout");
        stretch.Step(.5);
        check(!stretch.Active, "catalogue spring settles at the exact unwarped layout");
        stretch.Nudge(-1, 56);
        var pulse = stretch.Pull;
        stretch.Step(.05);
        stretch.Nudge(-1, 56);
        check(stretch.Pull == pulse && Math.Abs(pulse) < 28, "wheel pulses do not stack into a drag");
        stretch.Reset();
        stretch.Nudge(1, 18);
        check(stretch.Pull is > 0 and < 9, "reduced motion has a smaller wheel pulse");
        stretch.Drag(-65, 0);
        stretch.Nudge(-1, 0);
        check(!stretch.Active, "motion off still clamps native scroll but disables elastic projection");

        CatalogueGap[] gaps = [new(100, 112), new(212, 234), new(412, 420)];
        var extra = 13f;
        float P(float d) => CatalogueStretch.Project(d, gaps, extra);
        float M(float d) => CatalogueStretch.MaterialAt(d, gaps, extra);
        check(P(90) == 90 && P(112) - P(100) == 25 && P(212) - P(112) == 100
            && P(234) - P(212) == 35 && P(412) - P(234) == 178,
            "only the gaps expand; ordinary and expanded rows keep their original height");
        var isRoundTrip = true;
        for (float i = -5; i < 505; i += .125f)
            isRoundTrip &= Math.Abs(M(P(i)) - i) < .001f && Math.Abs(P(M(i)) - i) < .001f;
        check(isRoundTrip, "catalogue visual projection and click inversion agree across row and gap edges");
        const float height = 460;
        check(height - M(0) == height && height - M(height) > 0
            && M(0) == 0 && M(height) < height,
            "mirrored mapping keeps both fixed viewports sampling inside their native material bounds");
    }
}
