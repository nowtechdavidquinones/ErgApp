using ErgApp.Application.Ergs;
using ErgApp.Concept2.Bluetooth;
using ErgApp.Domain.Measures;

namespace ErgApp.Infrastructure.Bluetooth;

internal sealed class Pm5LiveSampleBuilder
{
    private Pm5GeneralStatus? _generalStatus;
    private Pm5AdditionalStatus? _additionalStatus;
    private Pm5AdditionalStrokeData? _strokeData;

    public ErgSample? Apply(Pm5GeneralStatus generalStatus)
    {
        _generalStatus = generalStatus;
        return Build();
    }

    public ErgSample? Apply(Pm5AdditionalStatus additionalStatus)
    {
        _additionalStatus = additionalStatus;
        return Build();
    }

    public ErgSample? Apply(Pm5AdditionalStrokeData strokeData)
    {
        _strokeData = strokeData;
        return Build();
    }

    private ErgSample? Build()
    {
        if (_generalStatus is null)
        {
            return null;
        }

        return new ErgSample(
            _generalStatus.ElapsedTime,
            Distance.FromMeters((int)Math.Floor(_generalStatus.DistanceMeters)),
            _additionalStatus?.StrokeRate ?? 0,
            _strokeData?.StrokePowerWatts ?? 0,
            _additionalStatus?.HeartRate);
    }
}
