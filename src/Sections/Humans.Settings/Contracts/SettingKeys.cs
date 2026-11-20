namespace Humans.Settings.Contracts;

public static class SettingKeys
{
    public const string IsEmailSendingPaused = "IsEmailSendingPaused";
    public const string DriveActivityMonitorLastRunAt = "DriveActivityMonitor:LastRunAt";

    /// <summary>IANA id every event is read in; global, not per event. Absent means Europe/Madrid.</summary>
    public const string EventTimeZoneId = "Event:TimeZoneId";

    /// <summary>Absolute https address of the deployment's wiki; absent or empty hides the nav entry.</summary>
    public const string WikiUrl = "Links:WikiUrl";

    /// <summary>Absolute https address of the external map shown at <c>/Map</c>; absent or empty hides it.</summary>
    public const string MapEmbedUrl = "Links:MapEmbedUrl";

    /// <summary>Google Drive folder id the Workgroups section creates each group's subfolder under.</summary>
    // Legacy read fallback; Workgroups saves new state in its own settings table.
    public const string WorkgroupsRootDriveFolderId = "Workgroups:RootDriveFolderId";
}
