#if IOS || MACCATALYST
using StudyLife.App.Core.Relay;

namespace StudyLife.App.Services;

/// <summary>The relay platform this build registers as: the Mac app (Mac Catalyst) is <c>macos</c>, the iPhone and iPad app <c>ios</c>.</summary>
public static class RelayPlatformInfo
{
    public static RelayPlatform Current =>
#if MACCATALYST
        RelayPlatform.MacOs;
#else
        RelayPlatform.Ios;
#endif
}

/// <summary>The name this device gives itself on the server's device list. On the Mac the computer name is
/// the user's personal name for it, so the hardware model is sent instead.</summary>
public static class DeviceLabel
{
    public static string Current =>
#if MACCATALYST
        DeviceInfo.Current.Model;
#else
        DeviceInfo.Current.Name;
#endif
}
#endif
