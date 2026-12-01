namespace ErgApp.Application.Ergs;

/// <summary>Whether the athlete can start on a machine: a monitor needs a few seconds to set up a programmed piece.</summary>
public enum ErgReadiness
{
    /// <summary>Nothing programmed yet.</summary>
    Idle,

    /// <summary>Programmed; the monitor is still setting it up, so the athlete must wait.</summary>
    Preparing,

    /// <summary>The athlete can start.</summary>
    Ready,

    /// <summary>The monitor dropped the piece; the athlete must stop so it can be programmed again.</summary>
    StopToReprogram,

    /// <summary>
    /// The monitor would not take the piece again: it is on a screen of its own (calibration, a menu). Nothing is sent
    /// to it until the athlete has finished there and moved the machine; then it is programmed once it stops.
    /// </summary>
    FinishOnMonitor,
}
