namespace ErgApp.Concept2.Bluetooth;

public static class Pm5ErgMachineTypeExtensions
{
    public static Pm5MachineFamily Family(this Pm5ErgMachineType machineType)
    {
        return machineType switch
        {
            Pm5ErgMachineType.StaticD
                or Pm5ErgMachineType.StaticC
                or Pm5ErgMachineType.StaticA
                or Pm5ErgMachineType.StaticB
                or Pm5ErgMachineType.StaticE
                or Pm5ErgMachineType.StaticSimulator
                or Pm5ErgMachineType.StaticDynamic
                or Pm5ErgMachineType.SlidesA
                or Pm5ErgMachineType.SlidesB
                or Pm5ErgMachineType.SlidesC
                or Pm5ErgMachineType.SlidesD
                or Pm5ErgMachineType.SlidesE
                or Pm5ErgMachineType.LinkedDynamic
                or Pm5ErgMachineType.StaticDyno
                or Pm5ErgMachineType.MultiErgRow => Pm5MachineFamily.Rower,
            Pm5ErgMachineType.StaticSki
                or Pm5ErgMachineType.StaticSkiSimulator
                or Pm5ErgMachineType.MultiErgSki => Pm5MachineFamily.SkiErg,
            Pm5ErgMachineType.Bike
                or Pm5ErgMachineType.BikeArms
                or Pm5ErgMachineType.BikeNoArms
                or Pm5ErgMachineType.BikeSimulator
                or Pm5ErgMachineType.MultiErgBike => Pm5MachineFamily.BikeErg,
            _ => Pm5MachineFamily.Unknown,
        };
    }
}
