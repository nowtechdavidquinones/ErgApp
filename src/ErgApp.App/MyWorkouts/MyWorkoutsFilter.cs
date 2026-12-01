namespace ErgApp.App.MyWorkouts;

public enum MyWorkoutsFilter
{
    All,
    Favorites,
    Row,
    Ski,
    Bike,
    Several,
}

/// <summary>How the list is ordered; favourites always come first.</summary>
public enum MyWorkoutsSort
{
    /// <summary>Last saved or done first.</summary>
    Recent,

    /// <summary>Alphabetical.</summary>
    Name,
}
