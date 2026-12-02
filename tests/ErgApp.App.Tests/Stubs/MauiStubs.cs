// Stand-ins for the few MAUI types the view models touch, so they compile and run in tests without the MAUI workload.
// Only what the view models use is here; a view model that needs another MAUI type gets its stand-in added.
namespace MauiStubs;
public enum PermissionStatus { Unknown, Denied, Granted }
public static class Permissions
{
    public sealed class Bluetooth;
    public static Task<PermissionStatus> RequestAsync<T>() => Task.FromResult(PermissionStatus.Granted);
}
public static class FileSystem { public static string AppDataDirectory => Path.GetTempPath(); }
public enum AppTheme { Unspecified, Light, Dark }
public interface IPreferences { T Get<T>(string key, T defaultValue); void Set<T>(string key, T value); void Remove(string key); }
public interface IVibration { void Vibrate(TimeSpan duration); }
public interface IDeviceDisplay { bool KeepScreenOn { get; set; } }
public class FeatureNotSupportedException : Exception { }
public class PermissionException : Exception { }
public interface IAppInfo { string VersionString { get; } string BuildString { get; } }
public interface IFileSystem { string AppDataDirectory { get; } string CacheDirectory { get; } }
public class FileResult { public string FileName { get; set; } = ""; public Task<Stream> OpenReadAsync() => Task.FromResult<Stream>(new MemoryStream()); }
public interface IMediaPicker { bool IsCaptureSupported { get; } Task<FileResult?> CapturePhotoAsync(MediaPickerOptions? options = null); Task<FileResult?> PickPhotoAsync(MediaPickerOptions? options = null); }

public sealed class MediaPickerOptions
{
    public string? Title { get; set; }
    public int? MaximumWidth { get; set; }
    public int? MaximumHeight { get; set; }
    public int CompressionQuality { get; set; } = 100;
    public bool RotateImage { get; set; }
    public bool PreserveMetaData { get; set; } = true;
}

public sealed class Keyboard
{
    public static Keyboard Text { get; } = new();

    public static Keyboard Numeric { get; } = new();
}

public interface ISecureStorage { Task<string?> GetAsync(string key); Task SetAsync(string key, string value); bool Remove(string key); }

public static class SecureStorage { public static ISecureStorage Default { get; } = null!; }

public interface IDeviceInfo { string Manufacturer { get; } string Model { get; } }

public static class DeviceInfo { public static IDeviceInfo Current { get; } = null!; }

public enum NetworkAccess { Unknown, None, Local, ConstrainedInternet, Internet }

public sealed class ConnectivityChangedEventArgs : EventArgs { public NetworkAccess NetworkAccess { get; init; } }

public interface IConnectivity { NetworkAccess NetworkAccess { get; } event EventHandler<ConnectivityChangedEventArgs> ConnectivityChanged; }

public static class Connectivity { public static IConnectivity Current { get; } = null!; }

public interface IClipboard { Task SetTextAsync(string? text); }
public class Shell
{
    public static Shell? Current { get; set; }
    public Task<bool> DisplayAlert(string title, string message, string accept, string cancel) => Task.FromResult(false);
    public Task DisplayAlert(string title, string message, string cancel) => Task.CompletedTask;
    public Task<string?> DisplayActionSheet(string title, string? cancel, string? destruction, params string[] buttons) => Task.FromResult<string?>(null);
    public Task<string?> DisplayPromptAsync(string title, string message, string accept = "OK", string cancel = "Cancel", string? placeholder = null, int maxLength = -1, Keyboard? keyboard = null, string initialValue = "") => Task.FromResult<string?>(null);
}
public sealed class ShareTextRequest { public string? Title { get; set; } public string? Text { get; set; } }
public interface IShare { Task RequestAsync(ShareTextRequest request); Task RequestAsync(ShareFileRequest request); }
public sealed class ShareFile { public ShareFile(string fullPath, string contentType) { FullPath = fullPath; ContentType = contentType; } public string FullPath { get; } public string ContentType { get; } }
public sealed class ShareFileRequest { public string? Title { get; set; } public ShareFile? File { get; set; } }

public static class MainThread
{
    public static void BeginInvokeOnMainThread(Action action) => action();
    public static Task InvokeOnMainThreadAsync(Action action) { action(); return Task.CompletedTask; }
    public static Task<T> InvokeOnMainThreadAsync<T>(Func<Task<T>> function) => function();
}
