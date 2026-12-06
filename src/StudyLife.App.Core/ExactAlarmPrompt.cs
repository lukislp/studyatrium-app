namespace StudyLife.App.Core;

/// <summary>
/// The port of the "Alarms and reminders" permission of a device (Android 12+; iOS and the other platforms
/// have no such thing and use no adapter). Without it the phase end alarm of the timer card is inexact and
/// Android may deliver it minutes late. The adapter owns everything platform specific: the check, the
/// stored "already asked" flag, the explanation and the system settings screen.
/// </summary>
public interface IExactAlarmPermission
{
    /// <summary>Whether this device has the permission at all (Android 12 or newer).</summary>
    bool IsApplicable { get; }

    /// <summary>Whether exact alarms are allowed right now.</summary>
    bool IsGranted { get; }

    /// <summary>Whether the user was already asked once. Never reset by the app.</summary>
    bool WasAsked { get; }

    /// <summary>Records that the user was asked and shows the explanation with the choice "open the setting"
    /// or "Not now". Never blocks; does nothing without a screen to show it on.</summary>
    void Ask();
}

/// <summary>The pure decision whether to ask for the exact alarm permission now.</summary>
public static class ExactAlarmPromptRule
{
    /// <summary>Ask once, when a timer starts, on a device that has the permission, does not hold it yet and
    /// never asked before. Every other situation stays silent.</summary>
    public static bool ShouldAsk(bool platformSupportsExactAlarms, bool alreadyAllowed, bool alreadyAsked, bool timerStarting) =>
        platformSupportsExactAlarms && !alreadyAllowed && !alreadyAsked && timerStarting;
}

/// <summary>Applies <see cref="ExactAlarmPromptRule"/> to a port; a null port (platform without the
/// permission) never asks.</summary>
public static class ExactAlarmPromptFlow
{
    /// <summary>Called when a timer starts and its card is shown. Returns whether the question was shown.</summary>
    public static bool OnTimerStarting(IExactAlarmPermission? permission)
    {
        if (permission is null) return false;
        if (!ExactAlarmPromptRule.ShouldAsk(permission.IsApplicable, permission.IsGranted, permission.WasAsked, timerStarting: true))
            return false;
        permission.Ask();
        return true;
    }
}