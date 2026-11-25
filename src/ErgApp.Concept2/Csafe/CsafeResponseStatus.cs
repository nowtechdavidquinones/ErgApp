namespace ErgApp.Concept2.Csafe;

/// <summary>The status byte that opens every PM response (Table 9 of the specification).</summary>
public readonly record struct CsafeResponseStatus(byte Value)
{
    private const byte FrameStatusMask = 0x30;
    private const byte StateMask = 0x0F;

    public CsafeFrameStatus PreviousFrame => (CsafeFrameStatus)(Value & FrameStatusMask);

    public CsafeMachineState State => (CsafeMachineState)(Value & StateMask);

    public override string ToString() => $"{PreviousFrame}, {State}";
}

public enum CsafeFrameStatus : byte
{
    Ok = 0x00,
    Reject = 0x10,
    Bad = 0x20,
    NotReady = 0x30,
}

public enum CsafeMachineState : byte
{
    Error = 0x00,
    Ready = 0x01,
    Idle = 0x02,
    HaveId = 0x03,
    InUse = 0x05,
    Pause = 0x06,
    Finish = 0x07,
    Manual = 0x08,
    Offline = 0x09,
}
