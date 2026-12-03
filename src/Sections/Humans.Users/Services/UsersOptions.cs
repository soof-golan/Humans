namespace Humans.Users.Services;

/// <summary>The <c>Users</c> configuration section.</summary>
internal sealed class UsersOptions
{
    public const string SectionName = "Users";

    /// <summary>
    /// False lets a member join on a burner name alone. A legal name is then asked for only where one is
    /// needed, such as a ticket in the member's own name.
    /// </summary>
    public bool LegalNameRequired { get; set; } = true;
}
