using Godot;
namespace DynamiteUniverse.Ui;

public partial class TransitionDirector
{
    // Shortening the display cannot manufacture a ready scene or consume the opaque barrier.
    internal void TrimPresentation()
    {
        if (!IsTrackHandoff || !_profile.IsAnimated) return;
        _profile = UiMotionProfile.For(UiMotionMode.Reduced);
        if (_phase == TransitionPhase.Covering) _phaseDuration = Math.Min(_phaseDuration, .11);
        if (_phase == TransitionPhase.Revealing) _phaseDuration = Math.Min(_phaseDuration, .18);
    }
}
