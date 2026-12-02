// Stand-in for the one MAUI Controls type the view models touch (the app theme).
namespace Microsoft.Maui.Controls
{
    public class Application
    {
        public static Application? Current { get; set; }
        public AppTheme UserAppTheme { get; set; }
    }
}
