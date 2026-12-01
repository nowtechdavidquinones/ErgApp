using ErgApp.Application.Cloud;

namespace ErgApp.App.Wods;

/// <summary>The WOD the athlete opened, handed from the list to its page.</summary>
public sealed class WodSelection
{
    public CloudWod? Current { get; set; }
}
