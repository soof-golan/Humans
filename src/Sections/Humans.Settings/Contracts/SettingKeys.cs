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

    /// <summary>
    /// Absolute https address of the organisation's own privacy policy; absent or empty shows the built-in one.
    /// </summary>
    public const string PrivacyPolicyUrl = "Links:PrivacyPolicyUrl";

    /// <summary>
    /// Absolute https address on the embedded map's own server that signs the visitor in there and returns; absent
    /// or empty skips the step. <c>/Map</c> sends the tab through it once per browser session.
    /// </summary>
    public const string MapSignInUrl = "Links:MapSignInUrl";

    /// <summary>
    /// The terminology edits made at <c>/Settings#terminology</c>, as the JSON a terminology file holds. A value is
    /// capped at 1000 characters, so this key holds the number of parts and <c>Branding:Terminology:0</c>,
    /// <c>:1</c>, … hold the JSON in order.
    /// </summary>
    public const string Terminology = "Branding:Terminology";

    /// <summary>Google Drive folder id the Workgroups section creates each group's subfolder under.</summary>
    // Legacy read fallback; Workgroups saves new state in its own settings table.
    public const string WorkgroupsRootDriveFolderId = "Workgroups:RootDriveFolderId";
}
