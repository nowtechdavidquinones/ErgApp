namespace ErgApp.App.Navigation;

public interface INavigator
{
    Task GoToAsync(string route);
}
