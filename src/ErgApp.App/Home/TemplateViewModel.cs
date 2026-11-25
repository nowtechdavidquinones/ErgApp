using CommunityToolkit.Mvvm.Input;

namespace ErgApp.App.Home;

public sealed partial class TemplateViewModel(WorkoutTemplate template, Func<WorkoutTemplate, Task> use)
{
    public string Name => template.Name;

    public string Description => template.Description;

    [RelayCommand]
    private Task UseAsync() => use(template);
}
