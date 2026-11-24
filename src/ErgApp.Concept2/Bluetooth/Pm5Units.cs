namespace ErgApp.Concept2.Bluetooth;

internal static class Pm5Units
{
    public static TimeSpan FromHundredthsOfSecond(int hundredths)
    {
        return TimeSpan.FromMilliseconds(hundredths * 10L);
    }

    public static TimeSpan FromTenthsOfSecond(int tenths)
    {
        return TimeSpan.FromMilliseconds(tenths * 100L);
    }

    public static double MetersFromTenths(int tenthsOfMeter)
    {
        return tenthsOfMeter / 10.0;
    }
}
